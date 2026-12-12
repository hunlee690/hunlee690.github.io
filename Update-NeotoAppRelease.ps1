param(
    [Parameter(Mandatory=$true)][ValidateSet('windows','android')][string]$Platform,
    [Parameter(Mandatory=$true)][string]$Version,
    [Parameter(Mandatory=$true)][ValidateRange(1,2147483647)][int]$Build,
    [Parameter(Mandatory=$true)][uri]$DownloadUrl,
    [Parameter(Mandatory=$true)][string]$PackagePath,
    [ValidateRange(1,2147483647)][int]$MinimumMultiplayerBuild = 1
)
$ErrorActionPreference = 'Stop'
if ($DownloadUrl.Scheme -ne 'https' -or -not $DownloadUrl.IsDefaultPort -or $DownloadUrl.UserInfo -or $DownloadUrl.Fragment -or -not (
    $DownloadUrl.Host -eq 'hunlee690.github.io' -or ($DownloadUrl.Host -eq 'github.com' -and $DownloadUrl.AbsolutePath.StartsWith('/hunlee690/',[StringComparison]::OrdinalIgnoreCase)))) {
    throw 'Use an HTTPS package URL on your GitHub Pages site or your own GitHub release.'
}
$type = if ($Platform -eq 'android') { 'apk' } else { 'zip' }
if (-not $DownloadUrl.AbsolutePath.EndsWith('.'+$type,[StringComparison]::OrdinalIgnoreCase)) { throw "This platform requires a .$type package URL." }
$package = Get-Item -LiteralPath $PackagePath
if ($package.Length -le 0 -or $package.Length -gt 4GB -or $package.Extension -ne ('.'+$type)) { throw 'Invalid update package.' }
if ($MinimumMultiplayerBuild -gt $Build) { throw 'Minimum supported build cannot exceed the released build.' }
if ($Platform -eq 'windows') {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $entry = $archive.GetEntry('neoto-files.json')
        if (-not $entry -or -not $archive.GetEntry('Neoto.exe')) { throw 'Use Package-NeotoWindowsRelease.ps1 with a prepared Neoto build.' }
        $reader = [IO.StreamReader]::new($entry.Open())
        try { $inventory = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($inventory.build -ne $Build) { throw 'Package build number does not match the release build.' }
    } finally { $archive.Dispose() }
}
$releaseDirectory = Join-Path $PSScriptRoot 'releases'
$manifestPath = Join-Path $releaseDirectory 'latest.json'
$old = Get-Content -LiteralPath $manifestPath -Raw
$manifest = $old | ConvertFrom-Json
if ($Build -lt $manifest.$Platform.build -or ($manifest.$Platform.available -and $Build -le $manifest.$Platform.build)) {
    throw 'A new release must increase its published build number.'
}
$manifest.$Platform = [pscustomobject]@{
    version=$Version; build=$Build; minimumMultiplayerBuild=$MinimumMultiplayerBuild; available=$true
    url=$DownloadUrl.AbsoluteUri; sizeBytes=$package.Length
    sha256=(Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    packageType=$type; executable=$(if($Platform -eq 'windows'){'Neoto.exe'}else{''})
}
try {
    [IO.File]::WriteAllText($manifestPath,($manifest | ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
    & (Join-Path $PSScriptRoot 'Publish-NeotoReleaseManifest.ps1') -ReleaseDirectory $releaseDirectory
} catch {
    [IO.File]::WriteAllText($manifestPath,$old,[Text.UTF8Encoding]::new($false)); throw
}
Write-Host 'Mandatory release prepared. Upload the immutable package, then publish latest.json, signed.json and online.json together.'
