#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Project)
$ErrorActionPreference='Stop'
$dir=(Resolve-Path -LiteralPath $Project).Path
$name=Split-Path $dir -Leaf
if ($name -notin 'Forma','FormaCloset') { throw 'Expected a Forma or FormaCloset project directory.' }
$manifest=Get-Content -Raw -LiteralPath "$dir/$name.json" | ConvertFrom-Json
$binary=[Reflection.AssemblyName]::GetAssemblyName("$dir/bin/Release/$name.dll")
if ($manifest.InternalName -cne $name -or $binary.Name -cne $name -or $binary.Version.ToString() -cne $manifest.AssemblyVersion) {
    throw 'Build the matching release before packaging.'
}
$out=[IO.Directory]::CreateDirectory("$dir/artifacts/dalamud").FullName
$data=[IO.MemoryStream]::new()
$zip=[IO.Compression.ZipArchive]::new($data,'Create',$true)
try {
    foreach ($file in "$name.dll","$name.deps.json","$name.json",'LICENSE','NOTICE') {
        $src=if($file -in "$name.dll","$name.deps.json"){"$dir/bin/Release/$file"}else{"$dir/$file"}
        $entry=$zip.CreateEntry($file,[IO.Compression.CompressionLevel]::Optimal)
        $entry.LastWriteTime=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $stream=$entry.Open()
        try { $stream.Write([IO.File]::ReadAllBytes($src)) } finally { $stream.Dispose() }
    }
} finally { $zip.Dispose() }
[IO.File]::WriteAllBytes("$out/$name.zip",$data.ToArray())
$data.Dispose()
Get-FileHash "$out/$name.zip"
