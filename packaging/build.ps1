<#
.SYNOPSIS
  Construye lo que se distribuye: ZIP portable, instalador, MSIX, SHA256SUMS.txt y, si hay firma, los manifiestos de winget.
.DESCRIPTION
  Sin certificado, el MSIX sale sin firmar: sirve para revisarlo, pero Windows no deja instalarlo.
  Necesita el .NET SDK de global.json y las herramientas de C++ de Visual Studio (las pide Native AOT),
  además de Inno Setup 6 para el instalador.
.PARAMETER Output
  Carpeta de salida. Se vacían y se vuelven a crear sus subcarpetas "publish" y "msix".
.PARAMETER SkipMsix
  Sin el MSIX.
.PARAMETER SkipInstaller
  Sin el instalador: no hace falta Inno Setup.
.PARAMETER Certificate
  Archivo .pfx con el certificado de firma. El editor del MSIX se toma de su sujeto.
.PARAMETER TimestampUrl
  Servidor de sellado de tiempo: sin sello, la firma deja de valer cuando caduca el certificado.
.PARAMETER DownloadUrl
  Dirección de GitHub desde la que se descargará. La app busca ahí sus versiones nuevas; con un certificado se
  generan también los manifiestos de winget.
.EXAMPLE
  pwsh packaging/build.ps1
#>
param(
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts'),
    [switch]$SkipMsix,
    [switch]$SkipInstaller,
    [string]$Certificate,
    [string]$CertificatePassword,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [string]$DownloadUrl
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$MaxExeMB = 15   # presupuesto del ejecutable
$MaxMsixMB = 20
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src/SnapTools.App/SnapTools.App.csproj'
$publish = Join-Path $Output 'publish'
$msixDir = Join-Path $Output 'msix'

# Native AOT busca el enlazador de C++ con vswhere, que no siempre está en el PATH.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"

function Get-Size([string]$path) { [math]::Round((Get-Item $path).Length / 1MB, 1) }

# signtool viene en el mismo paquete de NuGet que usa la compilación.
$signtool = if ($Certificate) {
    $packages = ((dotnet nuget locals global-packages --list) -replace '^[^:]+:\s*', '').Trim()
    Get-ChildItem (Join-Path $packages 'microsoft.windows.sdk.buildtools/*/bin/*/x64/signtool.exe') | Sort-Object FullName | Select-Object -Last 1
}
function Set-Signature([string]$path) {
    if (-not $Certificate) { return }
    $timestamp = $TimestampUrl ? @('/tr', $TimestampUrl, '/td', 'SHA256') : @()
    & $signtool sign /q /fd SHA256 /f $Certificate /p $CertificatePassword @timestamp $path
}

# Se busca antes de compilar: si falta, se sabe al momento. winget lo instala solo para el usuario.
$iscc = if (-not $SkipInstaller) {
    $found = @("$env:LOCALAPPDATA\Programs", ${env:ProgramFiles(x86)}, $env:ProgramFiles) | ForEach-Object { Join-Path $_ 'Inno Setup 6\ISCC.exe' } |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $found) { throw 'Falta Inno Setup 6 (winget install JRSoftware.InnoSetup). Con -SkipInstaller se empaqueta sin el instalador.' }
    $found
}

$version, $packageVersion = (dotnet msbuild $project -getProperty:Version -getProperty:VersionPrefix | ConvertFrom-Json).Properties |
    ForEach-Object { $_.Version, "$($_.VersionPrefix).0" }
Write-Host "SnapTools $version"
# La versión portable guarda las capturas junto al programa: si alguien la ha usado aquí, no se borran.
$captures = Join-Path $publish 'Captures'
if (Get-ChildItem $captures -File -Recurse -ErrorAction Ignore) { throw "Hay capturas en $captures. Muévelas a otra carpeta antes de empaquetar." }
Remove-Item $publish, $msixDir -Recurse -Force -ErrorAction Ignore
Remove-Item (Join-Path $Output 'SnapTools-*'), (Join-Path $Output 'SHA256SUMS.txt') -Force -ErrorAction Ignore
$results = [System.Collections.Generic.List[string]]::new()

# ---------------------------------------------------------------- ZIP portable
# Con la dirección de descarga se sabe el repositorio en el que la app busca versiones nuevas.
$updates = $DownloadUrl -match '^https://github\.com/([\w.-]+/[\w.-]+)/releases/' ? @("-p:UpdateRepository=$($Matches[1])") : @()
dotnet publish $project -c Release -r win-x64 -o $publish @updates -v q --nologo
$exe = Join-Path $publish 'SnapTools.exe'
if ((Get-Size $exe) -gt $MaxExeMB) { throw "SnapTools.exe ocupa $(Get-Size $exe) MB (máximo: $MaxExeMB)" }
Remove-Item (Join-Path $publish '*.pdb')
Set-Signature $exe

# Textos legales, sacados de los mismos paquetes que se han usado: así no se quedan atrás al actualizarlos.
$licenses = New-Item (Join-Path $publish 'licenses') -ItemType Directory -Force
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $publish 'LICENSE.txt')
Copy-Item (Join-Path $root 'third_party/licenses/*') $licenses
$assets = Get-Content (Join-Path $root 'src/SnapTools.App/obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
$bundled = '^(Microsoft\.WindowsAppSDK\.|Microsoft\.Web\.WebView2/|runtime\.win-x64\.Microsoft\.DotNet\.ILCompiler/)'
foreach ($library in $assets.libraries.Keys -match $bundled) {
    $folder = Join-Path @($assets.packageFolders.Keys)[0] $assets.libraries[$library].path
    foreach ($file in Get-ChildItem $folder -File | Where-Object Name -Match '^(license|notice|third-party-notices)\.') {
        Copy-Item $file (Join-Path $licenses "$(($library -split '/')[0])-$($file.Name)")
    }
}
foreach ($required in 'Microsoft.WindowsAppSDK.WinUI-license.txt', 'Microsoft.Web.WebView2-LICENSE.txt',
    'runtime.win-x64.Microsoft.DotNet.ILCompiler-THIRD-PARTY-NOTICES.TXT', 'Win2D-LICENSE.txt', 'dotnet-LICENSE.txt', 'libwebp-COPYING.txt') {
    if (-not (Test-Path (Join-Path $licenses $required))) { throw "Falta la licencia $required" }
}

New-Item (Join-Path $publish 'portable.flag') -ItemType File | Out-Null
$zip = Join-Path $Output "SnapTools-$version-portable-win-x64.zip"
# Todo dentro de una carpeta, para que al extraerlo no queden decenas de archivos sueltos.
$archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
foreach ($file in Get-ChildItem $publish -File -Recurse) {
    $entry = 'SnapTools/' + [System.IO.Path]::GetRelativePath($publish, $file.FullName).Replace('\', '/')
    [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, 'SmallestSize')
}
$archive.Dispose()
$results.Add($zip)

# ---------------------------------------------------------------- Instalador
if (-not $SkipInstaller) {
    # Los mismos archivos que el ZIP, menos portable.flag: la copia instalada guarda sus datos en el perfil del usuario.
    $repository = $updates ? @("/DRepository=$($DownloadUrl -replace '/releases/.*$', '')") : @()
    & $iscc /Qp "/DVersion=$version" "/DFileVersion=$packageVersion" "/DSource=$((Resolve-Path $publish).Path)" "/DOutput=$((Resolve-Path $Output).Path)" @repository (Join-Path $PSScriptRoot 'installer.iss')
    $setup = Join-Path $Output "SnapTools-$version-setup-win-x64.exe"
    Set-Signature $setup
    $results.Add($setup)
}

# ---------------------------------------------------------------- MSIX
if (-not $SkipMsix) {
    $publisher = @()
    if ($Certificate) {
        $subject = [System.Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadPkcs12FromFile($Certificate, $CertificatePassword).Subject
        $publisher = @("-p:MsixPublisher=$($subject.Replace(',', '%2c').Replace(';', '%3b'))")
    }
    dotnet build $project -c Release -r win-x64 -p:Msix=true "-p:AppxPackageDir=$msixDir\" @publisher @updates -v q --nologo
    $msix = Join-Path $Output "SnapTools-$version-win-x64.msix"
    Move-Item (Get-ChildItem $msixDir -Recurse -Filter *.msix).FullName $msix
    Remove-Item $msixDir -Recurse -Force
    Set-Signature $msix
    $results.Add($msix)
    if ((Get-Size $msix) -gt $MaxMsixMB) { Write-Warning "El MSIX ocupa $(Get-Size $msix) MB: el objetivo es $MaxMsixMB" }
}

# ---------------------------------------------------------------- SHA-256
$results | ForEach-Object { "$((Get-FileHash $_).Hash.ToLowerInvariant())  $(Split-Path $_ -Leaf)" } |
    Set-Content (Join-Path $Output 'SHA256SUMS.txt')

# ---------------------------------------------------------------- winget (solo admite paquetes firmados)
if ($msix -and $Certificate -and $DownloadUrl) {
    # Nombre de familia = nombre + 13 caracteres en base 32 con los primeros 64 bits del SHA-256 del editor.
    $hash = [System.Security.Cryptography.SHA256]::HashData([System.Text.Encoding]::Unicode.GetBytes($subject))
    $bits = -join ($hash[0..7] | ForEach-Object { [Convert]::ToString($_, 2).PadLeft(8, '0') }) + '0'
    $publisherId = -join (0..12 | ForEach-Object { '0123456789abcdefghjkmnpqrstvwxyz'[[Convert]::ToInt32($bits.Substring($_ * 5, 5), 2)] })

    $package = [System.IO.Compression.ZipFile]::OpenRead($msix)
    $signature = $package.GetEntry('AppxSignature.p7x').Open()
    $signatureHash = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($signature))
    $signature.Dispose()
    $package.Dispose()

    $values = @{
        Version = $version; PackageVersion = $packageVersion; Date = (Get-Date -Format 'yyyy-MM-dd')
        Url = "$($DownloadUrl.TrimEnd('/'))/$(Split-Path $msix -Leaf)"; Sha256 = (Get-FileHash $msix).Hash
        SignatureSha256 = $signatureHash; FamilyName = "SnapTools_$publisherId"; Repository = ($DownloadUrl -replace '/releases/.*$', '')
    }
    $winget = New-Item (Join-Path $Output "winget") -ItemType Directory -Force
    foreach ($template in Get-ChildItem (Join-Path $PSScriptRoot 'winget') -Filter *.yaml) {
        $text = Get-Content $template -Raw
        foreach ($key in $values.Keys) { $text = $text.Replace("{{$key}}", $values[$key]) }
        Set-Content (Join-Path $winget $template.Name) $text -NoNewline
    }
    Write-Host "winget: $winget"
}

$results | ForEach-Object { [pscustomobject]@{ Archivo = Split-Path $_ -Leaf; MB = Get-Size $_; Firmado = [bool]$Certificate } } | Format-Table -AutoSize
