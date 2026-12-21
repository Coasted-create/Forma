#requires -Version 7.2
<#
.SYNOPSIS
Build and test an isolated copy of the Forma plugin. Never installs or registers it.
.EXAMPLE
./Build.ps1 -Ui -Package
.EXAMPLE
./Build.ps1 -CustomizePlus $cp -Sqpack $data -Models $models -Screens -Package
#>
[CmdletBinding()]
param(
    [string] $CustomizePlus,
    [string] $Sqpack,
    [string[]] $Models = @(),
    [string] $FaceList,
    [switch] $Ui,
    [switch] $Pipe,
    [switch] $Screens,
    [switch] $Package
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = $PSScriptRoot
$target = Join-Path $project 'artifacts'
$release = 'Forma-3.6.0-dev'

function Get-FormaInputPath([string] $Item, [string] $Kind) {
    $location = Get-Item -LiteralPath $Item
    if ($Kind -eq 'directory' -and !$location.PSIsContainer) { throw "Expected a directory at $Item" }
    if ($Kind -eq 'model' -and ($location.PSIsContainer -or $location.Extension -ne '.mdl')) { throw "Expected an MDL file at $Item" }
    return $location.FullName
}

function New-FormaZip([string] $Destination, [System.Collections.IDictionary] $Entries) {
    # Explicit, sorted file list. Reopen the archive and compare each entry to its input.
    $temporary = "$Destination.$([guid]::NewGuid().ToString('N')).tmp"
    $archive = [System.IO.Compression.ZipFile]::Open($temporary, 'Create')
    try {
        foreach ($name in ($Entries.Keys | Sort-Object -CaseSensitive -Culture en-US)) {
            if ($name.StartsWith('/') -or $name.Contains('..') -or $name.Contains(':') -or $name.Contains('\')) {
                throw "Invalid entry name $name"
            }
            $entry = $archive.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [datetimeoffset]::new(2000, 1, 1, 0, 0, 0, [timespan]::Zero)
            $dataStream = [System.IO.File]::OpenRead($Entries[$name])
            try {
                $destinationStream = $entry.Open()
                try { $dataStream.CopyTo($destinationStream) }
                finally { $destinationStream.Dispose() }
            }
            finally { $dataStream.Dispose() }
        }
    }
    finally { $archive.Dispose() }
    $archive = [System.IO.Compression.ZipFile]::OpenRead($temporary)
    try {
        if ($archive.Entries.Count -ne $Entries.Count) { throw 'Archive entry count mismatch.' }
        foreach ($entry in $archive.Entries) {
            $inputStream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash }
            finally { $inputStream.Dispose() }
            $expected = (Get-FileHash -LiteralPath $Entries[$entry.FullName] -Algorithm SHA256).Hash
            if ($expected -ne $actual) { throw "Archive check failed on $($entry.FullName)" }
        }
    }
    finally { $archive.Dispose() }
    [System.IO.File]::Move($temporary, $Destination, $true)
    Write-Host "$Destination ($($Entries.Count) files checked)"
}

$testOptions = @('--source', $project)
if ($Pipe) { $testOptions += '--pipe' }
if ($CustomizePlus) {
    $CustomizePlus = Get-FormaInputPath $CustomizePlus directory
    if (!(Test-Path -LiteralPath (Join-Path $CustomizePlus 'CustomizePlus.dll') -PathType Leaf)) { throw 'Missing CustomizePlus.dll' }
    $testOptions += @('--contract', $CustomizePlus)
}
if ($Sqpack) { $testOptions += @('--game', (Get-FormaInputPath $Sqpack directory)) }
if ($FaceList) {
    $sourceList = Get-Item -LiteralPath $FaceList
    if ($sourceList.PSIsContainer) { throw 'Expected a list of face models, one local path per line.' }
    $testOptions += @('--face-list', $sourceList.FullName)
}
if ($Models.Count -gt 0) {
    $testOptions += '--models'
    foreach ($path in $Models) { $testOptions += Get-FormaInputPath $path model }
}
if ($Ui -or $Screens) { $testOptions += '--ui' }
if ($Screens) { $testOptions += @('--screens', (Join-Path $target 'ui')) }

Push-Location -LiteralPath $project
try {
    [void][System.IO.Directory]::CreateDirectory($target)
    $log = Join-Path $target 'tests.log'
    $buildLog = Join-Path $target 'build.log'
    dotnet build 'tests/Forma.Tests.csproj' --configuration Release --no-incremental --nologo -p:NuGetAudit=false -warnaserror 2>&1 |
        Tee-Object -FilePath $buildLog
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $runner = Join-Path $project 'tests/bin/Release/net10.0-windows/Forma.Tests.dll'
    dotnet $runner @testOptions 2>&1 | Tee-Object -FilePath $log | Where-Object { $_ -notmatch '^(PASS |POSE |MODEL |FACE )' }
    if ($LASTEXITCODE -ne 0) { throw "Tests failed. Inspect $log" }
    $rpcChecks = 0
    if ($Pipe) {
        $rpcLog = Join-Path $target 'mcp.log'
        pwsh -NoLogo -NoProfile -NonInteractive -File ./tests/FormaMcp.Tests.ps1 2>&1 |
            Tee-Object -FilePath $rpcLog | Where-Object { $_ -notmatch '^PASS ' }
        $rpcChecks = @(Select-String -LiteralPath $rpcLog -Pattern '^PASS ').Count
        if ($LASTEXITCODE -ne 0 -or $rpcChecks -lt 24) { throw "MCP protocol validation failed. Inspect $rpcLog" }
        Write-Host "$rpcChecks additional MCP checks passed."
    }

    $counts = [ordered]@{
        'build' = $release
        'assemblySha256' = (Get-FileHash -LiteralPath 'bin/Release/Forma.dll' -Algorithm SHA256).Hash
        'checks' = 0
        'liveGameTest' = $false
        'customizePlusContracts' = [bool]$CustomizePlus
        'nativeImGui' = [bool]($Ui -or $Screens)
        'gameArchiveModels' = 0
        'localModelFiles' = $Models.Count
        'gameFaceFiles' = 0
        'localFaceFiles' = 0
        'facialMatches' = 0
        'facialRays' = 0
        'coveredFacialRays' = 0
        'testedGradients' = 0
        'validGradients' = 0
        'testedSilhouettes' = 0
        'stableSilhouettes' = 0
        'pipeLoopback' = [bool]$Pipe
        'mcpProtocolChecks' = $rpcChecks
        'staticHits' = 0
        'staticRays' = 0
        'posedMatches' = 0
        'posedRays' = 0
        'occlusions' = 0
    }
    $lines = Get-Content -LiteralPath $log
    foreach ($line in $lines) {
        if ($line -match '^PASS ') { $counts.checks++ }
        if ($line -match '^PASS  highlight: \S+ (?:clear|covered), (\d+)/(\d+) bounded gradients$') {
            $counts.validGradients += [int]$Matches[1]
            $counts.testedGradients += [int]$Matches[2]
        }
        if ($line -match '^PASS  region: \S+ (?:clear|covered), (\d+)/(\d+) stable silhouettes$') {
            $counts.stableSilhouettes += [int]$Matches[1]
            $counts.testedSilhouettes += [int]$Matches[2]
        }
        if ($line -match '^FACE (\S+) (clear|covered) \| (\d+)/(\d+) \| (\d+) head-first') {
            if ($Matches[2] -eq 'covered') { $counts.coveredFacialRays += [int]$Matches[5] }
            elseif ($Matches[1].StartsWith('local-')) { $counts.localFaceFiles++ }
            else { $counts.gameFaceFiles++ }
            $counts.facialMatches += [int]$Matches[3]
            $counts.facialRays += [int]$Matches[4]
        }
        if ($line -match '^MODEL .* \| (\d+)/(\d+) \|') {
            $counts.gameArchiveModels++
            $counts.staticHits += [int]$Matches[1]
            $counts.staticRays += [int]$Matches[2]
        }
        if ($line -match '^POSE .* \| (\d+)/(\d+) \| (\d+) occluded') {
            $counts.posedMatches += [int]$Matches[1]
            $counts.posedRays += [int]$Matches[2]
            $counts.occlusions += [int]$Matches[3]
        }
    }
    $counts.gameArchiveModels -= $Models.Count
    if ($counts.testedGradients -ne $counts.facialRays -or $counts.validGradients -ne $counts.testedGradients) {
        throw 'Incomplete surface highlight report.'
    }
    if ($counts.testedSilhouettes -ne $counts.facialRays -or $counts.stableSilhouettes -ne $counts.testedSilhouettes) {
        throw 'Incomplete feature contour report.'
    }
    if ($counts.checks -lt 100 -or $lines[-1] -ne 'all passed' -or $counts.gameArchiveModels -lt 0) { throw 'Incomplete test report.' }
    $report = Join-Path $target 'validation.json'
    $counts | ConvertTo-Json | Set-Content -LiteralPath $report -Encoding utf8NoBOM
    Write-Host "$($counts.checks) checks passed. Report in $report"
    if ($Screens) {
        $frames = [ordered]@{}
        $names = @('Anfang','Gesperrt')
        foreach ($language in 'de','en') {
            foreach ($width in 460,550,720) {
                foreach ($view in 'Direct','Points','Precision','Sculpt','Sliders','Custom','Layers','Presets','Variations','History','Reference','Studio','Camera','Designer','Guide','Settings') {
                    $names += "$language-$width-$view"
                }
                foreach ($app in 'Codex','ClaudeCode','ClaudeDesktop') {
                    foreach ($page in 1..3) { $names += "$language-$width-Assistant-$app-$page" }
                }
            }
        }
        foreach ($name in $names) {
            $png = [System.IO.File]::ReadAllBytes((Join-Path $target "ui/$name.png"))
            if ($png.Length -lt 4096 -or $png[0] -ne 137) { throw "Invalid frame $name" }
            $frames[$name] = [Convert]::ToBase64String($png)
        }
        $template = Get-Content -LiteralPath 'tools/UiReport.html' -Raw
        $data = $frames | ConvertTo-Json -Compress
        $template.Replace('@@FRAMES@@', $data) | Set-Content -LiteralPath (Join-Path $target 'Forma-Vorschau.html') -Encoding utf8NoBOM
        Write-Host "$($names.Count) UI frames embedded in the offline preview."
    }
    if (!$Package) { return }

    $distribution = Join-Path $target $release
    [void][System.IO.Directory]::CreateDirectory($distribution)
    $bundle = @{}
    foreach ($file in 'Forma.dll','Forma.json','Forma.deps.json','Forma.pdb','LICENSE','NOTICE') {
        $bundle[$file] = Join-Path $project "bin/Release/$file"
    }
    foreach ($file in 'README.md','docs/IN_GAME_TEST.md','docs/ARCHITEKTUR.md','docs/PRUEFPROTOKOLL.md','docs/CHAT.md','tools/FormaChat.ps1','tools/FormaMcp.ps1') {
        $bundle[$file] = Join-Path $project $file
    }
    $bundle['validation.json'] = $report
    foreach ($file in $bundle.Keys) {
        $destination = Join-Path $distribution $file
        [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($destination))
        Copy-Item -LiteralPath $bundle[$file] -Destination $destination -Force
        if ((Get-FileHash -LiteralPath $destination).Hash -ne (Get-FileHash -LiteralPath $bundle[$file]).Hash) { throw "Copy failed for $file" }
    }
    $unexpected = Get-ChildItem -LiteralPath $distribution -Recurse -File -Force | Where-Object {
        !$bundle.ContainsKey([System.IO.Path]::GetRelativePath($distribution, $_.FullName).Replace('\','/'))
    }
    if ($unexpected) { throw "Unexpected file in $distribution. Inspect this private output folder before packaging." }
    $zip = Join-Path $target "$release.zip"
    New-FormaZip $zip $bundle

    $sources = @{}
    foreach ($file in 'Forma.csproj','Forma.json','Build.ps1','README.md','LICENSE','NOTICE','.gitignore','tests/Forma.Tests.csproj','tests/AngleViews.ps1','tests/FormaMcp.Tests.ps1','tests/ReportSmoke.cjs','tools/UiReport.html','tools/FormaChat.ps1','tools/FormaMcp.ps1') {
        $sources[$file] = Join-Path $project $file
    }
    $selected = @(Get-ChildItem -LiteralPath 'src','Lang','docs' -Recurse -File |
        Where-Object { $_.Extension -in '.cs','.csv','.json','.md','.txt','.png' })
    $selected += Get-ChildItem -LiteralPath 'tests' -File -Filter '*.cs'
    foreach ($file in $selected) {
        $relative = [System.IO.Path]::GetRelativePath($project,$file.FullName).Replace('\','/')
        $sources[$relative] = $file.FullName
    }
    $sourceZip = Join-Path $target "$release-source.zip"
    New-FormaZip $sourceZip $sources
    Get-FileHash -LiteralPath $zip,$sourceZip,(Join-Path $distribution 'Forma.dll') -Algorithm SHA256 | ForEach-Object {
        "$($_.Hash.ToLowerInvariant())  $([System.IO.Path]::GetRelativePath($target,$_.Path).Replace('\','/'))"
    } | Set-Content -LiteralPath (Join-Path $target 'SHA256SUMS.txt') -Encoding ascii
}
finally { Pop-Location }
