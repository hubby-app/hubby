# Signs a new Hubby.exe and writes update.json next to it.
# Upload both files to the root of hubby.rovex.cc: first Hubby.exe, then update.json.
#   powershell -ExecutionPolicy Bypass -File release.ps1 -Exe C:\path\Hubby.exe
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Key = "$env:USERPROFILE\.hubby\update-key.xml"
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Key)) { throw "Signing key not found: $Key" }
$file = Get-Item -LiteralPath $Exe
$v = [Version]$file.VersionInfo.FileVersion
$version = "$($v.Major).$($v.Minor).$($v.Build)"
$sha = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLower()
$rsa = [Security.Cryptography.RSA]::Create()
$rsa.FromXmlString([IO.File]::ReadAllText($Key))
$data = [Text.Encoding]::UTF8.GetBytes("Hubby update`n$version`n$sha`n$($file.Length)")
$signature = [Convert]::ToBase64String($rsa.SignData($data, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1))
$json = "{`n  `"version`": `"$version`",`n  `"sha256`": `"$sha`",`n  `"size`": $($file.Length),`n  `"signature`": `"$signature`"`n}`n"
[IO.File]::WriteAllText((Join-Path $file.DirectoryName 'update.json'), $json)
"update.json for version $version is ready"
