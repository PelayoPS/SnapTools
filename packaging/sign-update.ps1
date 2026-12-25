<#
.SYNOPSIS
  Firma un instalador para que lo acepte el botón «Actualizar» y deja la firma al lado, con la extensión .sig.
.DESCRIPTION
  La clave privada (PEM) se lee de la variable UPDATE_SIGNING_KEY. Tiene que ser la pareja de packaging/update-key.pub.
  El texto firmado debe ser idéntico al de src/SnapTools.Core/Updates/UpdatePackage.cs.
.EXAMPLE
  pwsh packaging/sign-update.ps1 -Installer artifacts/SnapTools-1.2.0-setup-win-x64.exe -Version 1.2.0
#>
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$Version,
    [string]$PublicKey = (Join-Path $PSScriptRoot 'update-key.pub')
)
$ErrorActionPreference = 'Stop'

if (-not $env:UPDATE_SIGNING_KEY) { throw 'Falta la clave privada en UPDATE_SIGNING_KEY' }
if (-not (Test-Path $PublicKey)) { throw "Falta la clave pública $PublicKey" }
$text = "SnapTools update`n$Version`n$((Get-FileHash $Installer).Hash.ToLowerInvariant())`n"
$data = [System.Text.Encoding]::UTF8.GetBytes($text)
$sha256 = [System.Security.Cryptography.HashAlgorithmName]::SHA256

$private = [System.Security.Cryptography.ECDsa]::Create()
$private.ImportFromPem($env:UPDATE_SIGNING_KEY)
$signature = $private.SignData($data, $sha256)
$private.Dispose()

$public = [System.Security.Cryptography.ECDsa]::Create()
$read = 0
$public.ImportSubjectPublicKeyInfo([Convert]::FromBase64String((Get-Content $PublicKey -Raw).Trim()), [ref]$read)
if (-not $public.VerifyData($data, $signature, $sha256)) { throw 'La clave privada no es la pareja de update-key.pub: las copias instaladas rechazarían este instalador' }
$public.Dispose()
Set-Content "$Installer.sig" ([Convert]::ToBase64String($signature))
Write-Host "Firmado: $Installer.sig"
