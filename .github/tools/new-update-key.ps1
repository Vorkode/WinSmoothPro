# Makes the second update key: the private half goes to the folder you give (a USB drive), locked with your
# password, and the public half into Assets so the app accepts releases signed with it.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$BackupFolder
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$privatePath = Join-Path (Resolve-Path -LiteralPath $BackupFolder) 'winsmooth-update-key-2.pem'
$publicPath = Join-Path $PSScriptRoot '..\..\Assets\update-public-2.pem'
if ((Test-Path -LiteralPath $privatePath) -or (Test-Path -LiteralPath $publicPath)) {
    throw 'The second key already exists. Nothing was changed.'
}

$password = Read-Host 'New password for the key (12 characters or more)' -AsSecureString
$again = Read-Host 'Type it again' -AsSecureString
$plain = [System.Net.NetworkCredential]::new('', $password).Password
if ($plain -cne [System.Net.NetworkCredential]::new('', $again).Password) { throw 'The passwords differ.' }
if ($plain.Length -lt 12) { throw 'Use 12 characters or more.' }

$key = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
try {
    $protection = [System.Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
    Set-Content -LiteralPath $privatePath -Value $key.ExportEncryptedPkcs8PrivateKeyPem($plain, $protection) -Encoding ascii
    Set-Content -LiteralPath $publicPath -Value $key.ExportSubjectPublicKeyInfoPem() -Encoding ascii
}
finally {
    $key.Dispose()
}

Write-Host "Private key: $privatePath"
Write-Host 'Public key:  Assets\update-public-2.pem'
Write-Host 'Save the password in your password manager. Without it the key cannot be used.'
