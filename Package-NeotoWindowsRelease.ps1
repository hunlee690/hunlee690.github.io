param([Parameter(Mandatory=$true)][string]$BuildDirectory,[Parameter(Mandatory=$true)][string]$OutputZip)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path -LiteralPath $BuildDirectory).Path.TrimEnd('\','/')
$inventory = Get-Content -LiteralPath (Join-Path $root 'neoto-files.json') -Raw | ConvertFrom-Json
if (-not (Test-Path -LiteralPath (Join-Path $root 'Neoto.exe')) -or -not (Test-Path -LiteralPath (Join-Path $root 'Neoto_Data') -PathType Container)) { throw 'Select a prepared Neoto Windows build.' }
if (Test-Path -LiteralPath $OutputZip) { throw 'Use a new package filename; published updates must remain immutable.' }
$output = [IO.Path]::GetFullPath($OutputZip)
$archive = [IO.Compression.ZipFile]::Open($output,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($relative in $inventory.files) {
        if ([IO.Path]::IsPathRooted($relative) -or $relative -match '(^|[/\\])\.\.?([/\\]|$)|:') { throw 'Invalid managed file path.' }
        $source = [IO.Path]::GetFullPath((Join-Path $root $relative))
        if (-not $source.StartsWith($root+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'File escapes the build directory.' }
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$source,$relative.Replace('\','/'),[IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $archive.Dispose() }
Write-Host 'Windows update package created from the managed game-file list.'
