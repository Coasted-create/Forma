#requires -Version 7.0
<# Standalone protocol tests. The copied server gets only an offline mock sibling. #>
$ErrorActionPreference = 'Stop'
$directory = Join-Path ([IO.Path]::GetTempPath()) ('Forma MCP Test ' + [guid]::NewGuid().ToString('N'))
$server = Join-Path $directory 'FormaMcp.ps1'
$client = Join-Path $directory 'FormaChat.ps1'
$mock = @'
param([switch]$Status, [switch]$Controls, [string]$EditJson, [switch]$ValidateOnly, [switch]$Undo,
    [string]$View, [string]$Angle = 'Current', [string]$Feature, [string]$Session, [string]$Revision)
$global:formaTestCalls++
$response = @{ok=$true; calls=$global:formaTestCalls; session=$Session; revision=$Revision}
if ($Status) {
    $response.op = 'status'
    if ($global:formaTestCalls -eq 1) {
        $response.pluginVersion = '3.7.1'
        $response.pluginSchemaVersion = 2
        $response.mcpHint = 'No MCP version reported.'
    }
}
elseif ($Controls) { $response.op = 'controls'; $response.sliders = @('thighs') }
elseif ($EditJson) {
    $response.op = if ($ValidateOnly) { 'validate' } else { 'preview' }
    $response.edit = ConvertFrom-Json -InputObject $EditJson
}
elseif ($Undo) {
    if ($Revision -eq ('0' * 32)) { '{"ok":false,"error":"Changed revision."}'; exit 1 }
    if ($Revision -eq ('1' * 32)) { [Console]::Error.WriteLine('offline test'); exit 1 }
    $response.op = 'undo'
}
elseif ($View) {
    $response.scope = $View
    $response.mime = 'image/jpeg'
    if ($View -eq 'face' -and $Angle -ne 'Current') { $response.matchedLens = ($Angle -eq 'frontleft') }
    $response.jpeg = if ($Angle -eq 'backleft') { '/9j/ANk=' }
        elseif ($Feature -eq 'lefteye' -and $Angle -eq 'frontleft') { '/9j/Atk=' } else { '/9j/Adk=' }
}
else { throw 'Unexpected call' }
$response | ConvertTo-Json -Depth 10 -Compress
exit 0
'@

function Assert-FormaRpc([bool] $ok, [string] $message) {
    if (!$ok) { throw "FAILED $message" }
    Write-Output "PASS $message"
}

function Send-FormaRpc([string] $method, [hashtable] $parameters = @{}, [switch] $Notify) {
    $request = @{jsonrpc='2.0'; method=$method; params=$parameters}
    if (!$Notify) { $request.id = $script:nextId++ }
    $process.StandardInput.WriteLine(($request | ConvertTo-Json -Compress -Depth 15))
    if (!$Notify) {
        $reply = Receive-FormaRpc
        if ($reply.id -ne $request.id) { throw 'Response ID mismatch.' }
        return $reply
    }
}

function Receive-FormaRpc {
    $read = $process.StandardOutput.ReadLineAsync()
    if (!$read.Wait(10000)) { throw 'Server did not reply in time.' }
    if (!$read.Result) { throw 'Server exited without a response.' }
    $reply = ConvertFrom-Json -InputObject $read.Result -AsHashtable
    if ($reply.jsonrpc -cne '2.0') { throw 'Expected a JSON-RPC response.' }
    return $reply
}

function Invoke-FormaTestTool([string] $name, [hashtable] $parameters = @{}) {
    $response = Send-FormaRpc 'tools/call' @{name=$name;arguments=$parameters}
    if ($response.error) { throw "Unexpected RPC error $($response.error.message)" }
    return $response.result
}

function Read-FormaTestText($result) {
    if ($result.isError -ne $false -or $result.content[0].type -ne 'text') { throw 'Expected a successful text block.' }
    return ConvertFrom-Json -InputObject $result.content[0].text -AsHashtable
}

[void][IO.Directory]::CreateDirectory($directory)
$process = [Diagnostics.Process]::new()
$started = $false
try {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../tools/FormaMcp.ps1') -Destination $server
    [IO.File]::WriteAllText($client, $mock)
    $start = $process.StartInfo
    $start.FileName = (Get-Process -Id $PID).Path
    $start.CreateNoWindow = $true
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $start.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($arg in '-NoLogo', '-NoProfile', '-NonInteractive', '-File', $server) { $start.ArgumentList.Add($arg) }
    $started = $process.Start()
    $errorRead = $process.StandardError.ReadToEndAsync()
    $nextId = 0
    $process.StandardInput.WriteLine('{not-json')
    Assert-FormaRpc ((Receive-FormaRpc).error.code -eq -32700) 'parse error recovery'
    $process.StandardInput.WriteLine('{"jsonrpc":"2.0","id":"zero","method":"ping"}')
    Assert-FormaRpc ((Receive-FormaRpc).id -ceq 'zero') 'ping with a string id'
    Assert-FormaRpc ((Send-FormaRpc 'tools/list').error.code -eq -32002) 'legacy handshake required'
    $metaKey = 'io.modelcontextprotocol/protocolVersion'
    $meta = @{ $metaKey='2026-07-28' }
    $probe = Send-FormaRpc 'server/discover' @{ _meta=$meta }
    Assert-FormaRpc ($probe.result.resultType -eq 'complete' -and $probe.result.supportedVersions -contains '2026-07-28') 'stateless discovery'
    Assert-FormaRpc ((Send-FormaRpc 'tools/list' @{_meta=$meta}).result.tools.Count -eq 5) 'stateless tool discovery'
    Assert-FormaRpc ((Send-FormaRpc 'tools/list' @{_meta=@{$metaKey='future'}}).error.code -eq -32022) 'unsupported stateless version'
    $init = Send-FormaRpc 'initialize' @{ protocolVersion='2025-11-25'; capabilities=@{}; clientInfo=@{name='Test';version='1'} }
    Assert-FormaRpc ($init.result.protocolVersion -eq '2025-11-25' -and $init.result.capabilities.ContainsKey('tools')) 'legacy initialization'
    Send-FormaRpc 'notifications/initialized' -Notify
    Send-FormaRpc 'tools/call' @{name='forma_status'} -Notify
    $list = (Send-FormaRpc 'tools/list').result.tools
    Assert-FormaRpc (($list.name -join ' ') -ceq 'forma_status forma_controls forma_preview forma_undo forma_view') 'five tools and silent notifications'
    Assert-FormaRpc ($list[2].inputSchema.required -contains 'revision' -and $list[2].inputSchema.properties.bones.items.properties.scalePct.items.minimum -eq -20) 'guarded numeric schema'
    Assert-FormaRpc ((Send-FormaRpc 'unknown').error.code -eq -32601) 'unknown method'
    Assert-FormaRpc ((Send-FormaRpc 'tools/call' @{name='unknown'}).error.code -eq -32602) 'unknown tool'
    $state = Read-FormaTestText (Send-FormaRpc 'tools/call' @{name='forma_status'}).result
    Assert-FormaRpc ($state.op -eq 'status' -and $state.calls -eq 1) 'only explicit tool calls reach the sibling script'
    Assert-FormaRpc ($state.pluginVersion -eq '3.7.1' -and $state.mcpServerVersion -eq $init.result.serverInfo.version -and
        $state.schemaVersion -eq 2 -and $state.schemaCompatible -and !$state.mcpHint) 'independent plugin, server and schema versions'
    $fields = $list[2].inputSchema.properties
    Assert-FormaRpc ($fields.validateOnly.type -eq 'boolean' -and $fields.tail.properties.baseLocked.type -eq 'boolean' -and
        $fields.tail.properties.preset.enum -contains 'shiba' -and $fields.bones.items.properties.turnDeg.items.minimum -eq -90 -and
        $fields.bones.items.properties.turnDeg.items.maximum -eq 90) 'advertise Shiba, attachment guard, validation and ±90 envelope'
    $controls = Read-FormaTestText (Invoke-FormaTestTool 'forma_controls')
    Assert-FormaRpc ($controls.sliders[0] -eq 'thighs' -and $controls.calls -eq 2) 'controls passed through'

    $guard = @{ session='a'*32; revision='b'*32 }
    $edit = @{title='Rücken "á"'; sliders=@{thighs=0.36}; bones=@(@{name='tail';mirror=$true;scalePct=@(-20,0,1.25)})}
    $result = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + $edit))
    Assert-FormaRpc ($result.op -eq 'preview' -and $result.session -ceq $guard.session -and $result.revision -ceq $guard.revision -and
        $result.edit.title -ceq $edit.title -and $result.edit.bones.Count -eq 1 -and $result.edit.bones[0].mirror -and
        $result.edit.bones[0].scalePct[2] -eq 1.25 -and $result.edit.sliders.thighs -eq 0.36 -and !$result.edit.session) 'UTF-8 preview with numeric slider and bone'
    $result = Invoke-FormaTestTool 'forma_view' ($guard + @{scope='body';angle='backleft'})
    Assert-FormaRpc (!$result.isError -and $result.content.Count -eq 1 -and $result.content[0].type -eq 'image' -and
        $result.content[0].mimeType -eq 'image/jpeg' -and $result.content[0].data -ceq '/9j/ANk=') 'body angle returns a single image block'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_view' ($guard + @{scope='face'})).content[0].data -ceq '/9j/Adk=') 'face view with default angle'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_view' ($guard + @{scope='face';angle='back'})).isError) 'face camera guard'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_undo' @{session=$guard.session}).isError) 'missing revision'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_status' @{path='other.ps1'}).isError) 'unknown argument'
    foreach ($invalid in @(@{sliders=@{x=1.1}}, @{sliders=@{x='0.5'}}, @{bones=@(@{name='x';moveMm=@(2,3)})},
        @{bones=@(@{name='x';mirror='true'})}, @{bones=@(@{name='x';scalePct=@(0,0,21)})}, @{unexpected=3})) {
        if (!(Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Invalid'} + $invalid)).isError) { throw 'Accepted invalid arguments.' }
    }
    $result = Read-FormaTestText (Invoke-FormaTestTool 'forma_undo' $guard)
    Assert-FormaRpc ($result.op -eq 'undo' -and $result.calls -eq 6) 'undo and no sibling calls for rejected arguments'
    $stale = Invoke-FormaTestTool 'forma_undo' @{session=$guard.session;revision='0'*32}
    Assert-FormaRpc ($stale.isError -and $stale.content[0].text.Contains('Changed revision')) 'error from client exit 1'
    $offline = Invoke-FormaTestTool 'forma_undo' @{session=$guard.session;revision='1'*32}
    Assert-FormaRpc ($offline.isError -and $offline.content[0].text.Contains('status')) 'missing response handled'
    Assert-FormaRpc ((Read-FormaTestText (Invoke-FormaTestTool 'forma_status')).calls -eq 9) 'no implicit retries after uncertainty'
    $detail = Invoke-FormaTestTool 'forma_view' ($guard + @{scope='face';angle='frontleft';feature='lefteye'})
    Assert-FormaRpc ($detail.content[0].data -ceq '/9j/Atk=') 'angled face and feature selection'
    $matched = $detail.content[1].text | ConvertFrom-Json
    Assert-FormaRpc ($matched.matchedLens -eq $true -and $matched.angle -eq 'frontleft' -and $matched.feature -eq 'lefteye') 'previous lens matched for portrait comparison'
    $fallback = Invoke-FormaTestTool 'forma_view' ($guard + @{scope='face';angle='front'})
    Assert-FormaRpc (($fallback.content[1].text | ConvertFrom-Json).matchedLens -eq $false) 'new portrait lens is reported separately'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_view' ($guard + @{scope='body';feature='nose'})).isError) 'reject face target on body'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_view' ($guard + @{scope='face';feature='file'})).isError) 'reject unknown detail'
    $refine = @{title='Refine';layerId='c'*32}
    $patch = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{sliders=@{nose=0.25};strength=0.7}))
    Assert-FormaRpc ($patch.edit.layerId -ceq $refine.layerId -and $patch.edit.strength -eq 0.7 -and $patch.edit.sliders.nose -eq 0.25) 'patch by layer ID and weight'
    $delta = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{sliders=@{nose=-0.25};relative=$true}))
    Assert-FormaRpc ($delta.edit.relative -and $delta.edit.sliders.nose -eq -0.25 -and $delta.edit.layerId -ceq $refine.layerId) 'relative edit preserves the signed delta and layer'
    foreach ($invalid in @(@{sliders=@{nose=0.251}}, @{sliders=@{nose=0}}, @{sliders=@{nose=0.1};strength=0.5})) {
        Assert-FormaRpc ((Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{relative=$true} + $invalid)).isError) 'reject unsupported relative edit'
    }
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Invalid';relative=$true;sliders=@{nose=0.02}})).isError) 'relative edits require a previous layer'
    $choose = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{choose=$true}))
    Assert-FormaRpc ($choose.edit.choose) 'choose by layer ID'
    $adapt = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{adaptFace=$true}))
    Assert-FormaRpc ($adapt.edit.adaptFace -and $adapt.edit.layerId -ceq $refine.layerId) 'calibrate existing facial layer'
    Assert-FormaRpc ((Invoke-FormaTestTool 'forma_preview' ($guard + $refine + @{adaptFace=$true;strength=.5})).isError) 'reject calibration with unrelated changes'
    $options = @(@{title='One';sliders=@{nose=0.15}}, @{title='Two';sliders=@{nose=0.25}})
    $variants = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Alternatives';variants=$options}))
    Assert-FormaRpc ($variants.edit.variants[1].sliders.nose -eq 0.25) 'independent variants preserved'
    foreach ($invalid in @(@{layerId='not-an-id';strength=0.5}, @{layerId='c'*32;strength=1.1},
        @{choose=$true}, @{variants=@($options[0])}, @{variants=$options;sliders=@{nose=0.1}},
        @{variants=@($options[0],@{title='Two';layerId='d'*32})})) {
        Assert-FormaRpc ((Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Invalid'} + $invalid)).isError) 'reject malformed layer operation'
    }
    $pose = @{preset='shiba';lengthPct=72;curlDeg=300;spline=@(0.25,0.05,0.6,0.1,1,0)}
    $tail = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Tail';tail=$pose}))
    Assert-FormaRpc ($tail.edit.tail.preset -eq 'shiba' -and $tail.edit.tail.lengthPct -eq 72 -and $tail.edit.tail.spline.Count -eq 6) 'pass tail preset with spline'
    $turn = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Tail';bones=@(@{name='n_sippo_c';turnDeg=@(0,-90,0)})}))
    Assert-FormaRpc ($turn.edit.bones[0].turnDeg[1] -eq -90) 'pass extended rotation for plugin validation'
    foreach($badTail in @(@{}, @{startPct=101}, @{preset='anything'}, @{unlock=$true}, @{lengthPct=54}, @{spline=@(1,2)}, @{curlDeg=721})) {
        Assert-FormaRpc ((Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Invalid';tail=$badTail})).isError) 'reject invalid tail values'
    }
    $legacy = Read-FormaTestText (Invoke-FormaTestTool 'forma_status')
    Assert-FormaRpc (!$legacy.schemaCompatible -and !$legacy.pluginVersion -and $legacy.mcpHint -match 'Reload Forma') 'old plugin has a recovery hint and no invented version'
    $shape = @{preset='shiba';lengthPct=73;thicknessPct=108;fluffPct=16;curlDeg=310;radiusPct=90;directionDeg=0;startPct=10;tipDeg=18;baseLocked=$true}
    $checked = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Shiba curl';validateOnly=$true;tail=$shape}))
    Assert-FormaRpc ($checked.op -eq 'validate' -and !$checked.edit.ContainsKey('validateOnly') -and $checked.edit.tail.Count -eq $shape.Count -and
        $checked.edit.tail.baseLocked -and $checked.edit.tail.curlDeg -eq 310) 'validation reaches a separate operation with all tail fields intact'
    foreach ($degrees in -30,45,90,-90) {
        $bone = @{name='n_sippo_e';turnDeg=@(0,0,$degrees);moveMm=@(0,0,0);scalePct=@(0,0,0)}
        $checked = Read-FormaTestText (Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Shiba curl';bones=@($bone)}))
        Assert-FormaRpc ($checked.op -eq 'preview' -and $checked.edit.bones[0].turnDeg[2] -eq $degrees) "reported rotation $degrees reaches the plugin"
    }
    foreach ($case in @(
        @{data=@{tail=@{fluffPct=31}};expected='tail.fluffPct. Allowed range is -30 to 30'}
        @{data=@{tail=@{baseLocked='false'}};expected='tail.baseLocked. Expected a boolean'}
        @{data=@{tail=@{preset='dog'}};expected='tail.preset. Allowed values are reset, shiba'}
        @{data=@{tail=@{foo=3}};expected='tail.foo. Unknown field'}
        @{data=@{tail=@{spline=@(0,0,0,0,1.1,0)}};expected='tail.spline[4]. Allowed range is -1 to 1'}
        @{data=@{bones=@(@{name='n_sippo_e';turnDeg=@(0,0,91)})};expected='bones[0].turnDeg[2]. Allowed range is -90 to 90'}
        @{data=@{variants=@(@{title='A';tail=$shape},@{title='B';tail=@{startPct=-2}})};expected='variants[1].tail.startPct. Allowed range is 0 to 100'}
        @{data=@{validateOnly='true';tail=$shape};expected='validateOnly. Expected a boolean'}
    )) {
        $bad = Invoke-FormaTestTool 'forma_preview' ($guard + @{title='Guard'} + $case.data)
        Assert-FormaRpc ($bad.isError -and $bad.content[0].text.Contains($case.expected)) "field-specific error $($case.expected)"
    }
    $process.StandardInput.Close()
    if (!$process.WaitForExit(5000)) { throw 'Server failed to stop on EOF.' }
    Assert-FormaRpc ($process.ExitCode -eq 0 -and !$process.StandardOutput.ReadToEnd() -and $errorRead.Result.Trim() -eq 'offline test') 'stdout stays clean and EOF stops server'
}
finally {
    if ($started -and !$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $process.Dispose()
    [IO.File]::Delete($server)
    [IO.File]::Delete($client)
    [IO.Directory]::Delete($directory)
}
