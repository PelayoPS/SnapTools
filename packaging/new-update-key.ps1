<#
.SYNOPSIS
  Crea la clave con la que se firman los instaladores que descarga el botón «Actualizar». Se ejecuta una sola vez.
.DESCRIPTION
  La pública queda en packaging/update-key.pub y se sube al repositorio. La privada se escribe donde digas, fuera
  del repositorio, y hay que guardarla en el secreto UPDATE_SIGNING_KEY del entorno "release" de GitHub.
  Guarda una copia de la privada en un sitio seguro: si se pierde, las copias ya instaladas no aceptarán
  instaladores firmados con otra y habrá que actualizarlas a mano una vez.
.EXAMPLE
  pwsh packaging/new-update-key.ps1 -PrivateKey "$HOME\snaptools-update-key.pem"
#>
param([Parameter(Mandatory)][string]$PrivateKey)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot
$public = Join-Path $PSScriptRoot 'update-key.pub'
$private = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PrivateKey)
if (-not [System.IO.Path]::GetRelativePath($root, $private).StartsWith('..') -and $private.StartsWith($root, 'OrdinalIgnoreCase')) {
    throw 'La clave privada tiene que quedar fuera del repositorio.'
}
if (Test-Path $private) { throw "Ya existe $private" }
if (Test-Path $public) { throw "Ya hay una clave en $public. Si la cambias, las copias instaladas dejarán de aceptar instaladores nuevos." }

$key = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
Set-Content $private $key.ExportPkcs8PrivateKeyPem()
Set-Content $public ([Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo()))
$key.Dispose()

Write-Host "Clave privada: $private (no la compartas ni la subas)"
Write-Host "Clave pública: $public (súbela al repositorio)"
Write-Host 'Para guardar la privada en GitHub:'
Write-Host "  Get-Content -Raw '$private' | gh secret set UPDATE_SIGNING_KEY --env release"
