#requires -Version 7.0
# Optional standalone protocol test. No game, real endpoint or image files are used.
[CmdletBinding()]
param([switch] $Slow)
$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../tools/FormaChat.ps1') -Raw
if (!$source.Contains("'Forma.Codex.v1'")) { throw 'Unexpected client endpoint.' }
$mockImage = [Convert]::ToBase64String([byte[]](255, 216, 255, 255, 217))

function Test-FormaCameraAngle([string] $scope, [string] $angle, [string] $fault = '', [string] $feature = '') {
    $name = 'Forma.Test.' + [guid]::NewGuid().ToString('N')
    $code = $source.Replace("'Forma.Codex.v1'", "'$name'")
    if ($code.Contains('Forma.Codex.v1')) { throw 'Production endpoint still present.' }
    $options = [IO.Pipes.PipeOptions]::Asynchronous -bor [IO.Pipes.PipeOptions]::CurrentUserOnly
    $server = [IO.Pipes.NamedPipeServerStream]::new($name, [IO.Pipes.PipeDirection]::InOut, 1,
        [IO.Pipes.PipeTransmissionMode]::Byte, $options)
    $client = [PowerShell]::Create()
    $guard = [Threading.CancellationTokenSource]::new(15000)
    $errors = [IO.StringWriter]::new()
    $oldError = [Console]::Error
    try {
        [Console]::SetError($errors)
        $arguments = @{ View = $scope; Session = 'TestSession'; Revision = 'TestRevision' }
        if ($angle) { $arguments.Angle = $angle }
        if ($feature) { $arguments.Feature = $feature }
        $wanted = if ($angle -and $angle -ne 'Current') { $angle.ToLowerInvariant() } else { '' }
        $job = $client.AddScript($code).AddParameters($arguments).BeginInvoke()
        $ticket = [guid]::NewGuid().ToString('N')
        $steps = if ($fault -in 'face','bodyFeature') { 0 } elseif ($fault -like 'begin*') { 1 } else { 3 }
        for ($step = 0; $step -lt $steps; $step++) {
            $connect = $server.WaitForConnectionAsync($guard.Token)
            while (!$connect.IsCompleted) {
                if ($job.AsyncWaitHandle.WaitOne(20) -and !$connect.IsCompleted) {
                    throw "Client exited before step $step. $($client.Streams.Error) $($errors.ToString())"
                }
            }
            [void]$connect.GetAwaiter().GetResult()
            $reader = [IO.StreamReader]::new($server, [Text.Encoding]::UTF8, $false, 1024, $true)
            try { $request = $reader.ReadLineAsync().WaitAsync($guard.Token).GetAwaiter().GetResult() | ConvertFrom-Json -AsHashtable }
            finally { $reader.Dispose() }
            if ($request.session -cne 'TestSession' -or $request.revision -cne 'TestRevision') { throw 'Stale request.' }
            $reply = @{ ok = $true; pending = $true; scope = $scope.ToLowerInvariant(); session = 'TestSession'; revision = 'TestRevision' }
            if ($step -eq 0) {
                if ($request.op -cne 'view' -or $request.scope -cne $reply.scope -or
                    [string]$request.feature -cne $feature.ToLowerInvariant() -or
                    $request.Contains('angle') -ne [bool]$wanted -or [string]$request.angle -cne $wanted) { throw 'Incorrect view request.' }
                $reply.ticket = $ticket
            }
            elseif ($request.op -cne 'image' -or $request.ticket -cne $ticket -or $request.Count -ne 4) {
                throw 'Image poll changed.'
            }
            if ($step -eq 2) {
                $reply.pending = $false
                $reply.mime = 'image/jpeg'
                $reply.jpeg = $mockImage
                if ($fault -eq 'delay') { [Threading.Thread]::Sleep(8200) }
            }
            if ($wanted -and $step -ne 1) { $reply.angle = $wanted }
            if ($feature -and $step -ne 1) { $reply.feature = $feature.ToLowerInvariant() }
            if (($step -eq 0 -and $fault -like 'begin*') -or ($step -eq 2 -and $fault -like 'final*')) {
                if ($fault -like '*feature') { $reply.feature = 'brows' }
                elseif ($fault -like '*missing') { $reply.Remove('angle') } else { $reply.angle = 'front' }
            }
            $bytes = [Text.Encoding]::UTF8.GetBytes(($reply | ConvertTo-Json -Compress) + "`n")
            $server.Write($bytes, 0, $bytes.Length)
            $server.Disconnect()
        }
        if (!$job.AsyncWaitHandle.WaitOne(3000)) { throw 'Client did not finish.' }
        $lines = $client.EndInvoke($job)
        if ($errors.ToString().Contains($mockImage)) { throw 'Image data leaked to diagnostics.' }
        if ($fault -and $fault -ne 'delay') {
            if ($lines.Count -ne 0 -or $errors.ToString() -notmatch 'angle|feature') { throw "Expected rejection for $fault." }
        }
        else {
            if ($lines.Count -ne 1) { throw 'Expected a single response.' }
            $result = $lines[0] | ConvertFrom-Json -AsHashtable
            if (!$result.ok -or $result.jpeg -cne $mockImage -or $result.Contains('angle') -ne [bool]$wanted -or
                [string]$result.feature -cne $feature.ToLowerInvariant() -or
                [string]$result.angle -cne $wanted) { throw 'Incorrect image reply.' }
        }
    }
    finally {
        [Console]::SetError($oldError)
        $errors.Dispose()
        $server.Dispose()
        $guard.Dispose()
        $client.Dispose()
    }
    Write-Output "PASS $scope $angle $feature $fault"
}

foreach ($angle in '', 'Current', 'Front', 'Left', 'Right', 'Back', 'FrontLeft', 'FrontRight', 'BackLeft', 'BackRight') {
    Test-FormaCameraAngle Body $angle
}
Test-FormaCameraAngle Face Current
foreach ($angle in 'Front', 'FrontLeft', 'FrontRight', 'Left', 'Right') {
    Test-FormaCameraAngle Face $angle
}
foreach ($feature in 'eyes', 'LeftEye', 'RightEye', 'brows', 'nose', 'lips', 'chin') {
    Test-FormaCameraAngle Face Front -feature $feature
}
Test-FormaCameraAngle Face Current -feature Nose
Test-FormaCameraAngle Body Front bodyFeature Nose
Test-FormaCameraAngle Face Front begin-feature Nose
Test-FormaCameraAngle Face Front final-feature Nose
Test-FormaCameraAngle Face Back face
foreach ($fault in 'begin-wrong', 'begin-missing', 'final-wrong', 'final-missing') {
    Test-FormaCameraAngle Body BackLeft $fault
}
if ($Slow) { Test-FormaCameraAngle Body FrontRight delay }
