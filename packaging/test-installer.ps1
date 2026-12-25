<#
.SYNOPSIS
  Instala, actualiza y desinstala SnapTools de verdad en este usuario de Windows, y comprueba cada paso.
.DESCRIPTION
  Al terminar no deja nada. Si ya hay un SnapTools abierto o instalado, datos suyos en el perfil o su entrada de inicio
  con Windows, no empieza: así no puede tocar los de nadie.
.EXAMPLE
  pwsh packaging/test-installer.ps1 -Installer artifacts/SnapTools-1.2.0-setup-win-x64.exe
#>
param([Parameter(Mandatory)][string]$Installer)
$ErrorActionPreference = 'Stop'

$Installer = (Resolve-Path $Installer).Path
$app = Join-Path $env:LOCALAPPDATA 'Programs\SnapTools'
$exe = Join-Path $app 'SnapTools.exe'
$roaming = Join-Path $env:APPDATA 'SnapTools'
$local = Join-Path $env:LOCALAPPDATA 'SnapTools'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'SnapTools.lnk'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$work = Join-Path ([System.IO.Path]::GetTempPath()) "snaptools-instalador-$([guid]::NewGuid().ToString('N'))"

function Assert([bool]$condition, [string]$what) {
    if (-not $condition) { throw "Falla: $what" }
    Write-Host "  bien: $what"
}
function Get-Startup { (Get-ItemProperty $run -ErrorAction Ignore).SnapTools }
function Get-Entry { Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction Ignore | Where-Object DisplayName -eq 'SnapTools' }
function Get-Running { @(Get-Process SnapTools -ErrorAction Ignore | Where-Object Path -eq $exe) }
function Wait-For([string]$what, [scriptblock]$condition) {
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not (& $condition)) {
        if ($clock.Elapsed.TotalSeconds -gt 30) { throw "Falla: $what" }
        Start-Sleep -Milliseconds 100
    }
    Write-Host "  bien: $what"
}
function Start-Setup([string[]]$arguments) {
    $process = Start-Process $Installer (@('/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$work\setup.log`"") + $arguments) -PassThru
    if (-not $process.WaitForExit(60000)) { $process.Kill($true); throw 'El instalador no termina' }
    $process.ExitCode
}

if (Get-Process SnapTools -ErrorAction Ignore) { throw 'Hay un SnapTools abierto: ciérralo antes.' }
foreach ($path in $app, $roaming, $local, $shortcut) { if (Test-Path $path) { throw "Ya existe $path. Esta prueba solo se hace donde no se usa SnapTools." } }
if (Get-Startup) { throw 'SnapTools ya está en el inicio de Windows.' }
if (Get-Entry) { throw 'SnapTools ya está instalado.' }

Add-Type -Namespace SnapToolsTest -Name Native -MemberDefinition @'
[DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr process);
[DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr process);
'@
New-Item $work -ItemType Directory | Out-Null
try {
    Write-Host 'Carpeta de una copia portable'
    $portable = New-Item (Join-Path $work 'portable') -ItemType Directory
    New-Item (Join-Path $portable 'portable.flag') -ItemType File | Out-Null
    Assert ((Start-Setup '/VERYSILENT', "/DIR=`"$portable`"") -ne 0) 'no se instala encima'
    Assert (-not (Test-Path (Join-Path $portable 'SnapTools.exe'))) 'no copia nada'

    Write-Host 'Instalar'
    Assert ((Start-Setup '/VERYSILENT', '/LANG=es') -eq 0) 'termina sin errores'
    Assert (Test-Path $exe) 'está el programa'
    Assert (Test-Path $shortcut) 'está el acceso directo'
    Assert (-not (Test-Path (Join-Path $app 'portable.flag'))) 'no es portable'
    Assert ((Get-Entry).DisplayVersion -eq (Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]) 'sale en Aplicaciones con su versión'
    Assert ((Get-Running).Count -eq 0) 'no se abre sola en una instalación silenciosa'

    Write-Host 'Actualizar con SnapTools abierto'
    New-Item $roaming -ItemType Directory | Out-Null
    $settings = Join-Path $roaming 'settings.json'
    Set-Content $settings '{ "language": "en", "welcomeShown": true, "checkForUpdates": false, "historyMaxItems": 123 }'
    $startup = "`"$exe`" --autostart"
    if (-not (Test-Path $run)) { New-Item $run -Force | Out-Null } # en un Windows recién instalado no existe
    Set-ItemProperty $run SnapTools $startup
    Start-Process $exe '--autostart'
    Wait-For 'arranca y usa el perfil del usuario' { Test-Path (Join-Path $local 'logs\snaptools.log') }
    Assert (-not (Test-Path (Join-Path $app 'Data'))) 'no guarda datos junto al programa'
    $before = Get-Content $settings -Raw
    $old = (Get-Running)[0].Id
    Assert ((Start-Setup '/SILENT', '/UPDATE=1') -eq 0) 'termina sin errores'
    Assert (-not (Get-Process -Id $old -ErrorAction Ignore)) 'se cierra el anterior'
    Wait-For 'se vuelve a abrir' { (Get-Running).Count -gt 0 }
    Start-Sleep 3
    Assert ((Get-Running).Count -eq 1) 'sigue abierto'
    Assert ((Get-Content $settings -Raw) -eq $before) 'conserva la configuración'
    Assert ((Get-Startup) -eq $startup) 'conserva «Iniciar con Windows»'

    Write-Host 'Con un SnapTools que no se cierra'
    $stuck = (Get-Running)[0]
    $written = (Get-Item $exe).LastWriteTimeUtc
    [void][SnapToolsTest.Native]::NtSuspendProcess($stuck.Handle)
    try {
        Assert ((Start-Setup '/VERYSILENT', '/UPDATE=1') -ne 0) 'no se actualiza'
        Assert ((Get-Item $exe).LastWriteTimeUtc -eq $written) 'no cambia ningún archivo'
        Start-Process (Join-Path $app 'unins000.exe') '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
        Start-Sleep 1
        Assert ((Test-Path $exe) -and (Get-Entry) -and (Get-Startup) -eq $startup) 'no se desinstala'
        Assert (-not $stuck.HasExited) 'no se cierra a la fuerza'
    }
    finally { [void][SnapToolsTest.Native]::NtResumeProcess($stuck.Handle) }
    Start-Sleep 1 # al volver puede atender la orden de cerrarse: si es así, se abre otro
    Start-Process $exe '--autostart' -Wait:$(-not $stuck.HasExited)
    Wait-For 'se puede seguir usando' { (Get-Running).Count -eq 1 }

    Write-Host 'Desinstalar con SnapTools abierto'
    Start-Process (Join-Path $app 'unins000.exe') '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
    Wait-For 'borra el programa' { -not (Test-Path $app) }
    Assert ((Get-Running).Count -eq 0) 'se cierra'
    Assert (-not (Test-Path $shortcut)) 'quita el acceso directo'
    Assert (-not (Get-Entry)) 'desaparece de Aplicaciones'
    Assert (-not (Get-Startup)) 'quita «Iniciar con Windows»'
    Assert ((Get-Content $settings -Raw) -eq $before) 'conserva la configuración si no se pide borrarla'
}
catch {
    if (Test-Path "$work\setup.log") { Get-Content "$work\setup.log" -Tail 30 | Write-Host }
    throw
}
finally {
    # Todo esto lo ha creado la prueba: antes de empezar no existía.
    Get-Running | Stop-Process -Force -Confirm:$false
    $uninstaller = Join-Path $app 'unins000.exe'
    if (Test-Path $uninstaller) { Start-Process $uninstaller '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait; Start-Sleep 3 }
    Remove-ItemProperty $run SnapTools -ErrorAction Ignore
    Remove-Item $roaming, $local, $app, $work -Recurse -Force -ErrorAction Ignore
}
Write-Host 'El instalador funciona.'
