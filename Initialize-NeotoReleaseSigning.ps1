param([string]$PublicKeyOutput = (Join-Path $PSScriptRoot 'releases\public-key.json'))
$ErrorActionPreference = 'Stop'
$keyDirectory = Join-Path $env:LOCALAPPDATA 'NeotoPublisher'
$keyPath = Join-Path $keyDirectory 'release-signing.key'
if (-not (Test-Path -LiteralPath $keyDirectory)) { New-Item -ItemType Directory -Path $keyDirectory | Out-Null }
$rsa = [Security.Cryptography.RSA]::Create(3072)
try {
    if (Test-Path -LiteralPath $keyPath) {
        $clear = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
        $rsa.FromXmlString([Text.Encoding]::UTF8.GetString($clear))
        [Array]::Clear($clear,0,$clear.Length)
    } else {
        $clear = [Text.Encoding]::UTF8.GetBytes($rsa.ToXmlString($true))
        [IO.File]::WriteAllBytes($keyPath,[Security.Cryptography.ProtectedData]::Protect($clear,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))
        [Array]::Clear($clear,0,$clear.Length)
    }
    $public = $rsa.ExportParameters($false)
    $folder = Split-Path -Parent $PublicKeyOutput
    if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    $json = [pscustomobject]@{modulus=[Convert]::ToBase64String($public.Modulus);exponent=[Convert]::ToBase64String($public.Exponent)} | ConvertTo-Json
    [IO.File]::WriteAllText([IO.Path]::GetFullPath($PublicKeyOutput),$json,[Text.UTF8Encoding]::new($false))
    Write-Host 'Publisher signing key is protected for this Windows user outside the project. Public verification key exported.'
} finally { $rsa.Dispose() }
