param([Parameter(Mandatory=$true)][string]$PublicKeyPath,[string]$OutputPath=(Join-Path $PSScriptRoot 'NeotoUpdater.exe'))
$ErrorActionPreference = 'Stop'
$key = Get-Content -LiteralPath $PublicKeyPath -Raw | ConvertFrom-Json
$sourceRoot = Join-Path $PSScriptRoot 'publisher-tools'
$keySource = 'internal static class NeotoUpdaterKey { public const string Modulus="'+$key.modulus+'"; public const string Exponent="'+$key.exponent+'"; }'
$temporaryKey = Join-Path ([IO.Path]::GetTempPath()) ('NeotoPublicKey-'+[guid]::NewGuid().ToString('N')+'.cs')
try {
    [IO.File]::WriteAllText($temporaryKey,$keySource,[Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /target:exe /optimize+ /nowarn:0649 ('/out:'+([IO.Path]::GetFullPath($OutputPath))) /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll (Join-Path $sourceRoot 'NeotoUpdater.cs') (Join-Path $sourceRoot 'NeotoReleaseProtocol.cs') $temporaryKey
    if($LASTEXITCODE -ne 0) { throw 'Updater compilation failed.' }
    Write-Host 'Updater built using the public verification key. Import its bytes as Assets/Neoto/Resources/NeotoUpdater.bytes before building the game.'
} finally { if(Test-Path -LiteralPath $temporaryKey) { Remove-Item -LiteralPath $temporaryKey } }
