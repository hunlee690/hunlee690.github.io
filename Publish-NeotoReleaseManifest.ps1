param([string]$ReleaseDirectory = (Join-Path $PSScriptRoot 'releases'))
$ErrorActionPreference = 'Stop'
$keyPath = Join-Path $env:LOCALAPPDATA 'NeotoPublisher\release-signing.key'
if (-not (Test-Path -LiteralPath $keyPath)) { throw 'Run Initialize-NeotoReleaseSigning.ps1 first.' }
$manifest = Get-Content -LiteralPath (Join-Path $ReleaseDirectory 'latest.json') -Raw | ConvertFrom-Json
if (-not $manifest.PSObject.Properties['web']) { $manifest | Add-Member NoteProperty web ([pscustomobject]@{build=1}) }
$payload = [pscustomobject]@{schemaVersion=2;windows=$manifest.windows;android=$manifest.android;web=$manifest.web}
$bytes = [Text.Encoding]::UTF8.GetBytes(($payload | ConvertTo-Json -Depth 10 -Compress))
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $clear = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    $rsa.FromXmlString([Text.Encoding]::UTF8.GetString($clear)); [Array]::Clear($clear,0,$clear.Length)
    $signature = $rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $envelope = [pscustomobject]@{schemaVersion=1;payload=[Convert]::ToBase64String($bytes);signature=[Convert]::ToBase64String($signature)}
    $signedPath = Join-Path $ReleaseDirectory 'signed.json'
    [IO.File]::WriteAllText($signedPath + '.tmp',($envelope | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath ($signedPath + '.tmp') -Destination $signedPath -Force
    $online = [pscustomobject]@{schemaVersion=1;service='neoto';online=$true;webBuild=[int]$manifest.web.build}
    [IO.File]::WriteAllText((Join-Path $ReleaseDirectory 'online.json'),($online | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    Write-Host 'Signed release manifest and online endpoint prepared. Publish them with the release files.'
} finally { $rsa.Dispose() }
