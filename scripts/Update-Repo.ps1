#requires -Version 7.2
[CmdletBinding()]
param([string]$LocalRoot, [string]$Output = "$PSScriptRoot/../repo.json")
$ErrorActionPreference='Stop'
$headers=@{'User-Agent'='Forma-Dalamud-Feed';Accept='application/vnd.github+json'}
# Only the GitHub release API uses the workflow token. Package downloads stay public.
if ($env:FEED_TOKEN -and !$LocalRoot) { $headers.Authorization="Bearer $env:FEED_TOKEN" }
$previous=if(Test-Path -LiteralPath $Output){ Get-Content -LiteralPath $Output -Raw | ConvertFrom-Json }
$list=foreach($name in 'Forma','FormaCloset'){
    $repo="Coasted-create/$name"
    $projectUrl="https://github.com/$repo"
    $old=$previous | Where-Object InternalName -CEQ $name
    if ($LocalRoot) {
        $package=(Resolve-Path -LiteralPath "$LocalRoot/$name/artifacts/dalamud/$name.zip").Path
        $version=[version](Get-Content -LiteralPath "$LocalRoot/$name/$name.json" -Raw | ConvertFrom-Json).AssemblyVersion
        $tag="v$($version.ToString(3))"
        $time=([DateTimeOffset](Get-Item -LiteralPath $package).LastWriteTimeUtc).ToUnixTimeSeconds()
    } else {
        # A draft, prerelease or unavailable release cannot advance the feed.
        $release=Invoke-RestMethod -Headers $headers -Uri "https://api.github.com/repos/$repo/releases/latest"
        $tag=$release.tag_name
        if ($release.draft -or $release.prerelease -or $tag -cnotmatch '^v\d+\.\d+\.\d+(\.\d+)?$') { throw "Invalid release for $name" }
        $version=[version]$tag.Substring(1)
        $time=([DateTimeOffset]$release.published_at).ToUnixTimeSeconds()
        $asset=@($release.assets | Where-Object name -CEQ "$name.zip")
        if ($asset.Count -ne 1 -or $asset[0].state -ne 'uploaded' -or $asset[0].size -gt 32MB) { throw "Missing or invalid package for $name" }
        $package=[IO.Path]::GetTempFileName()
    }
    $url="$projectUrl/releases/download/$tag/$name.zip"
    try {
        if (!$LocalRoot) {
            if ($asset[0].browser_download_url -cne $url) { throw "Unexpected URL for $name" }
            Invoke-WebRequest -Uri $url -OutFile $package
            if ("sha256:$((Get-FileHash -LiteralPath $package).Hash)" -ne $asset[0].digest) { throw "Bad digest for $name" }
        }
        $zip=[IO.Compression.ZipFile]::OpenRead($package)
        try {
            $required=@("$name.dll","$name.json","$name.deps.json",'NOTICE','LICENSE')
            if (Compare-Object $required $zip.Entries.FullName -CaseSensitive) {throw "Unexpected archive entries for $name"}
            if ($zip.Entries.Where({$_.Length -gt 32MB}).Count) { throw 'Oversized archive entry' }
            $reader=[IO.StreamReader]::new($zip.GetEntry("$name.json").Open())
            try { $item=$reader.ReadToEnd() | ConvertFrom-Json -AsHashtable } finally { $reader.Dispose() }
            $tmp=[IO.Path]::GetTempFileName()
            try {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("$name.dll"),$tmp,$true)
                $dll=[Reflection.AssemblyName]::GetAssemblyName($tmp)
            } finally { [IO.File]::Delete($tmp) }
        } finally { $zip.Dispose() }
    } finally { if (!$LocalRoot) { [IO.File]::Delete($package) } }
    $v=$dll.Version
    if ($dll.Name -cne $name -or $item.InternalName -cne $name -or $item.AssemblyVersion -cne $v.ToString() -or
        $item.RepoUrl -cne $projectUrl -or $item.DalamudApiLevel -lt 1 -or
        ($version -ne $v -and !($v.Revision -eq 0 -and $version.ToString() -eq $v.ToString(3)))) {
        throw "Release tag, manifest or assembly mismatch for $name"
    }
    if ($old -and $v -lt [version]$old.AssemblyVersion) { throw "Refusing downgrade of $name" }
    $item.IsHide=$false
    $item.IsTestingExclusive=$false
    $item.DownloadCount=0
    $item.LastUpdate=$time
    $item.DownloadLinkInstall=$url
    $item.DownloadLinkUpdate=$url
    $item.DownloadLinkTesting=$url
    $item
}
if ($list.Count -ne 2) { throw 'Expected both plugins' }
$list | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $Output -Encoding utf8NoBOM
