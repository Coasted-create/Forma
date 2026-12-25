#requires -Version 7.0
<#
  No arguments requests status. Use -Controls to list editable controls.
  Supply the exact session and revision from a recent response with -EditJson,
  -Undo or -View Face|Body. Include -ValidateOnly with -EditJson to check
  the candidate without applying it. A view returns one JSON line containing a JPEG.
  Body views accept all angles. Face accepts the five front/side angles and
  optional -Feature. The default Current leaves the camera in place.
  A failed operation is never retried against a newer preview.
#>
[CmdletBinding(DefaultParameterSetName = 'Status', PositionalBinding = $false)]
param(
    [Parameter(ParameterSetName = 'Status')] [switch] $Status,
    [Parameter(ParameterSetName = 'Controls')] [switch] $Controls,
    [Parameter(ParameterSetName = 'Preview')] [string] $EditJson,
    [Parameter(ParameterSetName = 'Preview')] [switch] $ValidateOnly,
    [Parameter(ParameterSetName = 'Undo')] [switch] $Undo,
    [Parameter(ParameterSetName = 'View')] [ValidateSet('Face', 'Body')] [string] $View,
    [Parameter(ParameterSetName = 'View')]
    [ValidateSet('Current', 'Front', 'Left', 'Right', 'Back', 'FrontLeft', 'FrontRight', 'BackLeft', 'BackRight')]
    [string] $Angle = 'Current',
    [Parameter(ParameterSetName = 'View')]
    [ValidateSet('Eyes', 'LeftEye', 'RightEye', 'Brows', 'Nose', 'Lips', 'Chin')]
    [string] $Feature,
    [Parameter(ParameterSetName = 'Preview')]
    [Parameter(ParameterSetName = 'View')]
    [Parameter(ParameterSetName = 'Undo')] [string] $Session,
    [Parameter(ParameterSetName = 'Preview')]
    [Parameter(ParameterSetName = 'View')]
    [Parameter(ParameterSetName = 'Undo')] [string] $Revision
)

$ErrorActionPreference = 'Stop'
function New-FormaRequest([string] $op, [string] $ticket) {
    $edit = $null
    try {
        $buffer = [IO.MemoryStream]::new()
        $writer = [Text.Json.Utf8JsonWriter]::new($buffer)
        $writer.WriteStartObject()
        $writer.WriteString('op', $op)
        if ($op -in 'preview', 'validate', 'undo', 'view', 'image') {
            $writer.WriteString('session', $Session)
            $writer.WriteString('revision', $Revision)
        }
        if ($op -eq 'view') {
            $writer.WriteString('scope', $scope)
            if ($angledView) { $writer.WriteString('angle', $viewAngle) }
            if ($Feature) { $writer.WriteString('feature', $Feature.ToLowerInvariant()) }
        }
        if ($op -eq 'image') { $writer.WriteString('ticket', $ticket) }
        if ($op -in 'preview', 'validate') {
            $edit = [Text.Json.JsonDocument]::Parse($EditJson)
            if ($edit.RootElement.ValueKind -ne [Text.Json.JsonValueKind]::Object -or
                [string]::IsNullOrWhiteSpace($edit.RootElement.GetProperty('title').GetString())) {
                throw '-EditJson must be an object with a nonempty title.'
            }
            $writer.WritePropertyName('edit')
            $edit.RootElement.WriteTo($writer)
        }
        $writer.WriteEndObject()
        $writer.Flush()
        if ($buffer.Length -gt 16384) { throw 'Request exceeds 16384 UTF-8 bytes.' }
        $buffer.WriteByte(10)
        return ,$buffer.ToArray()
    }
    finally {
        if ($null -ne $edit) { $edit.Dispose() }
        $writer.Dispose()
        $buffer.Dispose()
    }
}

function Invoke-FormaRequest([byte[]] $request) {
    $options = [IO.Pipes.PipeOptions]::Asynchronous -bor [IO.Pipes.PipeOptions]::CurrentUserOnly
    $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'Forma.Codex.v1', [IO.Pipes.PipeDirection]::InOut,
        $options, [Security.Principal.TokenImpersonationLevel]::Identification)
    try {
        [void]$pipe.ConnectAsync(1500, $deadline.Token).GetAwaiter().GetResult()
        [void]$pipe.WriteAsync($request, 0, $request.Length, $deadline.Token).GetAwaiter().GetResult()

        $used = 0
        do {
            $n = $pipe.ReadAsync($bytes, $used, $bytes.Length - $used, $deadline.Token).GetAwaiter().GetResult()
            if (!$n) { throw 'Forma closed the connection before terminating the response.' }
            $lf = [Array]::IndexOf($bytes, [byte]10, $used, $n)
            $used += $n
            if ($lf -lt 0 -and $used -eq $bytes.Length) { throw 'Response exceeds 256 KiB.' }
        } while ($lf -lt 0)
        if ($lf + 1 -ne $used) { throw 'Unexpected data after the response.' }
        return $utf8.GetString($bytes, 0, $lf)
    }
    finally { $pipe.Dispose() }
}

function Get-FormaJpeg([Text.Json.JsonElement] $message) {
    if ($message.GetProperty('mime').GetString() -cne 'image/jpeg') { throw 'Expected a JPEG from Forma.' }
    $encoded = $message.GetProperty('jpeg').GetString()
    if (!$encoded -or $encoded.Length -gt 240000) { throw 'Invalid JPEG size.' }
    $jpeg = [Convert]::FromBase64String($encoded)
    if ($jpeg.Length -lt 4 -or $jpeg.Length -gt 180000 -or
        $jpeg[0] -ne 255 -or $jpeg[1] -ne 216 -or $jpeg[2] -ne 255 -or
        $jpeg[-2] -ne 255 -or $jpeg[-1] -ne 217 -or
        ![string]::Equals($encoded, [Convert]::ToBase64String($jpeg), [StringComparison]::Ordinal)) {
        throw 'Invalid JPEG payload.'
    }
    return $encoded
}

# One deadline across the exchange, including every image poll.
$viewAngle = $Angle.ToLowerInvariant()
$angledView = $viewAngle -ne 'current'
$timeout = if ($angledView) { 12000 } elseif ($View) { 8000 } else { 7000 }
$deadline = [Threading.CancellationTokenSource]::new($timeout)
$result = 1
try {
    $op = $PSCmdlet.ParameterSetName.ToLowerInvariant()
    # A separate operation makes older plugins reject validation instead of editing.
    if ($ValidateOnly) { $op = 'validate' }
    if (($op -eq 'undo' -and !$Undo) -or ($op -eq 'controls' -and !$Controls)) {
        throw 'Specify an enabled operation.'
    }
    if ($op -eq 'view' -and (!$View -or ($View -eq 'Face' -and $viewAngle.StartsWith('back')))) {
        throw 'Specify a supported camera angle. Face accepts Current, Front, FrontLeft, FrontRight, Left or Right.'
    }
    if ($Feature -and $View -ne 'Face') { throw 'Specify -View Face for a feature close-up.' }
    if ($op -in 'preview', 'validate', 'undo', 'view') {
        if ([string]::IsNullOrWhiteSpace($Session) -or [string]::IsNullOrWhiteSpace($Revision)) {
            throw 'Both -Session and -Revision are required. Copy them from status or -Controls.'
        }
    }

    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    $bytes = [byte[]]::new(256KB + 1)
    if ($View) { $scope = $View.ToLowerInvariant() }
    $request = New-FormaRequest $op
    while ($true) {
        $line = Invoke-FormaRequest $request
        $reply = [Text.Json.JsonDocument]::Parse($line)
        try {
            $message = $reply.RootElement
            $ok = $message.GetProperty('ok').GetBoolean()
            if ($ok -and $ValidateOnly -and ($message.GetProperty('op').GetString() -cne 'validate' -or
                !$message.GetProperty('validated').GetBoolean() -or $message.GetProperty('applied').GetBoolean() -or
                $message.GetProperty('session').GetString() -cne $Session -or $message.GetProperty('revision').GetString() -cne $Revision)) {
                throw 'Mismatched Forma validation reply.'
            }
            if (!$ok -or !$View) {
                Write-Output $line
                if ($ok) { $result = 0 }
                break
            }
            $pending = $message.GetProperty('pending').GetBoolean()
            if ($op -eq 'view' -or !$pending) {
                if (![string]::Equals($Session, $message.GetProperty('session').GetString(), [StringComparison]::Ordinal) -or
                    ![string]::Equals($Revision, $message.GetProperty('revision').GetString(), [StringComparison]::Ordinal) -or
                    $message.GetProperty('scope').GetString() -cne $scope) {
                    throw 'The view does not match the requested session, revision or scope.'
                }
                if ($angledView) {
                    $returned = [Text.Json.JsonElement]::new()
                    if (!$message.TryGetProperty('angle', [ref]$returned) -or
                        ![string]::Equals($viewAngle, $returned.GetString(), [StringComparison]::Ordinal)) {
                        throw 'The view does not match the requested camera angle.'
                    }
                }
                if ($Feature) {
                    $returned = [Text.Json.JsonElement]::new()
                    if (!$message.TryGetProperty('feature', [ref]$returned) -or
                        ![string]::Equals($Feature.ToLowerInvariant(), $returned.GetString(), [StringComparison]::Ordinal)) {
                        throw 'The view does not match the requested feature.'
                    }
                }
            }
            if ($op -eq 'view') {
                $ticket = $message.GetProperty('ticket').GetString()
                $id = [guid]::Empty
                if (!$pending -or ![guid]::TryParse($ticket, [ref]$id) -or $id -eq [guid]::Empty) {
                    throw 'Invalid view ticket.'
                }
                # Build this once. Every poll refers to the same capture.
                $op = 'image'
                $request = New-FormaRequest $op $ticket
            }
            elseif (!$pending) {
                $jpeg = Get-FormaJpeg $message
                $deadline.Token.ThrowIfCancellationRequested()
                $payload = [ordered]@{
                    ok = $true
                    pending = $false
                    session = $Session
                    revision = $Revision
                    scope = $scope
                    mime = 'image/jpeg'
                    jpeg = $jpeg
                }
                if ($angledView) { $payload['angle'] = $viewAngle }
                if ($Feature) { $payload['feature'] = $Feature.ToLowerInvariant() }
                $matched = [Text.Json.JsonElement]::new()
                if ($message.TryGetProperty('matchedLens', [ref]$matched)) {
                    $payload['matchedLens'] = $matched.GetBoolean()
                }
                $payload | ConvertTo-Json -Compress
                $result = 0
                break
            }
        }
        finally { $reply.Dispose() }
        [void][Threading.Tasks.Task]::Delay(100, $deadline.Token).GetAwaiter().GetResult()
    }
}
catch {
    $failure = $_.Exception.GetBaseException()
    if ($failure -is [TimeoutException]) {
        [Console]::Error.WriteLine('Could not connect to Forma within 1.5 seconds. Check that the session preview is enabled.')
    }
    elseif ($failure -is [OperationCanceledException]) {
        [Console]::Error.WriteLine("No complete response from Forma within $($timeout / 1000) seconds. Check status before retrying.")
    }
    else {
        [Console]::Error.WriteLine($failure.Message)
    }
}
finally { $deadline.Dispose() }
exit $result
