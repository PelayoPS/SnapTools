# Genera libwebp.dll (solo las funciones de codificación de libwebp.def) a partir de la
# biblioteca estática oficial lib/libwebp.lib (libwebp 1.6.0, firmada por el equipo de WebP).
# Requiere Visual Studio con las herramientas de C++ (las mismas que usa Native AOT).
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$cmd = "`"$vcvars`" >nul && link /nologo /IGNORE:4001 /DLL /MACHINE:X64 /OPT:REF /OPT:ICF /DEF:`"$here\libwebp.def`" /OUT:`"$here\bin\libwebp.dll`" /IMPLIB:`"$env:TEMP\libwebp-imp.lib`" `"$here\lib\libwebp.lib`""
New-Item -ItemType Directory -Force (Join-Path $here 'bin') | Out-Null
cmd /c $cmd
if ($LASTEXITCODE -ne 0) { throw "link falló ($LASTEXITCODE)" }
Get-Item (Join-Path $here 'bin\libwebp.dll')
