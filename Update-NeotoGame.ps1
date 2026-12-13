param(
    [Parameter(Mandatory = $true)]
    [string]$UnityWebBuild,

    [string]$NpcData
)

$ErrorActionPreference = 'Stop'
$siteRoot = [System.IO.Path]::GetFullPath($PSScriptRoot)
$sourceRoot = [System.IO.Path]::GetFullPath($UnityWebBuild)
$stampPath = Join-Path $sourceRoot 'neoto-build.json'
if (-not (Test-Path -LiteralPath $stampPath)) { throw 'Rebuild WebGL with the online/update integration to generate neoto-build.json.' }
$webStamp = Get-Content -LiteralPath $stampPath -Raw | ConvertFrom-Json
if ($webStamp.build -lt 1) { throw 'Invalid WebGL build number.' }
$releasePath = Join-Path $siteRoot 'releases\latest.json'
$release = Get-Content -LiteralPath $releasePath -Raw | ConvertFrom-Json
if ($release.PSObject.Properties['web'] -and $webStamp.build -le $release.web.build) { throw 'Increase App Build before publishing a new WebGL release.' }
if (-not (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'NeotoPublisher\release-signing.key'))) { throw 'Release signing key is unavailable on this account.' }
$sourceBuild = Join-Path $sourceRoot 'Build'
$targetBuild = Join-Path $siteRoot 'Build'

if (-not (Test-Path -LiteralPath $sourceBuild -PathType Container)) {
    throw "Unity build folder was not found: $sourceBuild"
}

$loaders = @(Get-ChildItem -LiteralPath $sourceBuild -File -Filter '*.loader.js')
if ($loaders.Count -ne 1) { throw 'Select a WebGL build with exactly one .loader.js file.' }
$sourceName = $loaders[0].Name.Substring(0, $loaders[0].Name.Length - '.loader.js'.Length)
$requiredSuffixes = @('.loader.js', '.data.unityweb', '.framework.js.unityweb', '.wasm.unityweb')

foreach ($suffix in $requiredSuffixes) {
    $sourceFile = Join-Path $sourceBuild ($sourceName + $suffix)
    if (-not (Test-Path -LiteralPath $sourceFile -PathType Leaf)) {
        throw "Required build file is missing: $sourceFile. Build WebGL with compression fallback enabled."
    }
}

if (-not (Test-Path -LiteralPath $targetBuild -PathType Container)) {
    New-Item -ItemType Directory -Path $targetBuild | Out-Null
}

foreach ($suffix in $requiredSuffixes) {
    # Unity can use the output-folder name as its bundle prefix. Keep the wrapper's canonical URLs.
    Copy-Item -LiteralPath (Join-Path $sourceBuild ($sourceName + $suffix)) -Destination (Join-Path $targetBuild ('Neoto' + $suffix)) -Force
}

if ([string]::IsNullOrWhiteSpace($NpcData)) {
    $automaticNpcData = Join-Path $sourceRoot 'NpcData'
    if (Test-Path -LiteralPath $automaticNpcData -PathType Container) {
        $NpcData = $automaticNpcData
    }
}

if (-not [string]::IsNullOrWhiteSpace($NpcData)) {
    $npcSource = [System.IO.Path]::GetFullPath($NpcData)
    if (-not (Test-Path -LiteralPath $npcSource -PathType Container)) {
        throw "NPC data folder was not found: $npcSource"
    }
    $npcTarget = Join-Path $siteRoot 'NpcData'
    if (-not (Test-Path -LiteralPath $npcTarget -PathType Container)) {
        New-Item -ItemType Directory -Path $npcTarget | Out-Null
    }
    Get-ChildItem -LiteralPath $npcSource -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $npcTarget -Recurse -Force
    }
}

Write-Host 'Neoto game files updated.' -ForegroundColor Green
Write-Host 'The website wrapper, policy pages and ad configuration were preserved.'
if (-not $release.PSObject.Properties['web']) { $release | Add-Member NoteProperty web ([pscustomobject]@{build=[int]$webStamp.build}) }
else { $release.web.build = [int]$webStamp.build }
[IO.File]::WriteAllText($releasePath,($release | ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
& (Join-Path $siteRoot 'Publish-NeotoReleaseManifest.ps1') -ReleaseDirectory (Join-Path $siteRoot 'releases')
Write-Host 'Web build number and signed release manifest updated. Publish the website files together.'
