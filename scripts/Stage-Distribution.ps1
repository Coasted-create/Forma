#requires -Version 7.2
# Generate a standalone distribution from the two locally packaged releases.
[CmdletBinding()]
param([string]$Root = "$PSScriptRoot/../..")
$ErrorActionPreference='Stop'
$Root=(Resolve-Path -LiteralPath $Root).Path
$target="$Root/FormaPlugins"
$index="$target/repo.json"
$preview="$Root/Forma/artifacts/dalamud/distribution-preview.json"
& "$PSScriptRoot/Update-Repo.ps1" -LocalRoot $Root -Output $preview
$items=Get-Content -LiteralPath $preview -Raw | ConvertFrom-Json
$existing=if(Test-Path -LiteralPath $index){Get-Content -LiteralPath $index -Raw | ConvertFrom-Json}
foreach($entry in $items){
    $name=$entry.InternalName
    $version=$entry.AssemblyVersion
    $old=$existing | Where-Object InternalName -CEQ $name
    if ($old -and [version]$old.AssemblyVersion -gt [version]$version){throw "Refusing downgrade of $name"}
    $relative="packages/$name/$version/$name.zip"
    $src="$Root/$name/artifacts/dalamud/$name.zip"
    $dst="$target/$relative"
    $digest=(Get-FileHash -LiteralPath $src).Hash
    if (Test-Path -LiteralPath $dst) {
        if ((Get-FileHash -LiteralPath $dst).Hash -ne $digest){throw "Bump the assembly version before changing $name"}
    } else {
        [void][IO.Directory]::CreateDirectory((Split-Path $dst))
        Copy-Item -LiteralPath $src -Destination $dst
    }
    if ($old -and $old.AssemblyVersion -eq $version){$entry.LastUpdate=$old.LastUpdate}
    $entry.RepoUrl='https://github.com/Coasted-create/FormaPlugins'
    $uri="https://raw.githubusercontent.com/Coasted-create/FormaPlugins/main/$relative"
    $entry.DownloadLinkInstall=$uri
    $entry.DownloadLinkUpdate=$uri
    $entry.DownloadLinkTesting=$uri
}
$items | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $index -Encoding utf8NoBOM
