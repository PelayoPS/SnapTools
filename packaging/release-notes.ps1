<#
.SYNOPSIS
  Escribe el texto de una versión de GitHub: sus cambios y cómo descargarla, con la plantilla release-notes.md.
.DESCRIPTION
  Los cambios salen de la sección de la versión en CHANGELOG.md. Si no la hay, de los commits "feat", "fix" y "perf"
  desde la etiqueta anterior, más los de cualquier tipo que lleven "!". Para una definitiva, desde la definitiva anterior:
  sus notas cuentan también lo que salió en las versiones de prueba.
.PARAMETER Signed
  Los archivos van firmados: sin el aviso de que no lo están, que en la plantilla va entre "<!-- sin firmar -->" y "<!-- fin -->".
.EXAMPLE
  pwsh packaging/release-notes.ps1 -Version 1.2.0 -Repository https://github.com/usuario/repositorio -Output notes.md
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Output,
    [switch]$Signed
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8 # los mensajes de git llevan tildes

$changelog = Get-Content (Join-Path $root 'CHANGELOG.md') -Raw
$changes = [regex]::Match($changelog, "(?ms)^## \[$([regex]::Escape($Version))\][^\n]*\n(.*?)(?=^## \[|\z)").Groups[1].Value.Trim()
if (-not $changes) {
    # Sin contar la etiqueta que se está publicando, que ya apunta a este commit.
    $previous = git -C $root tag --list 'v*' --merged HEAD --no-contains HEAD --sort=-creatordate |
        Where-Object { $Version.Contains('-') -or -not $_.Contains('-') } | Select-Object -First 1
    $range = $previous ? "$previous..HEAD" : 'HEAD'
    $lines = git -C $root log $range --no-merges --format=%s |
        Where-Object { $_ -match '^(?<type>[a-z]+)(\([^)]*\))?(?<breaking>!?): (?<text>.+)$' -and ($Matches.breaking -or $Matches.type -in 'feat', 'fix', 'perf') } |
        ForEach-Object { "- $($Matches.breaking ? '**Cambio incompatible:** ' : '')$($Matches.text.Substring(0, 1).ToUpper())$($Matches.text.Substring(1))" }
    $changes = $lines ? "### Cambios`n`n$($lines -join "`n")" : 'Mejoras internas, sin cambios visibles.'
}
# En una versión, GitHub muestra cada salto de línea como un corte: se unen los que solo parten un párrafo o un punto de una lista.
$changes = $changes -replace '(?<=\S)\r?\n *(?!\s|[-*+]\s|[#>|]|\d+\.\s|```)', ' '
if ($Version.Contains('-')) { $changes = "> Versión de prueba: puede fallar. / Test version: it may fail.`n`n$changes" }

$values = @{
    Setup = "SnapTools-$Version-setup-win-x64.exe"; Zip = "SnapTools-$Version-portable-win-x64.zip"; Repository = $Repository; Files = "$Repository/blob/v$Version"; Changes = $changes
}
$text = Get-Content (Join-Path $PSScriptRoot 'release-notes.md') -Raw
$text = $text -replace ($Signed ? '(?s)<!-- sin firmar -->.*?<!-- fin -->\r?\n(\r?\n)?' : '<!-- (sin firmar|fin) -->\r?\n'), ''
foreach ($key in $values.Keys) { $text = $text.Replace("{{$key}}", $values[$key]) }
Set-Content $Output $text -NoNewline
