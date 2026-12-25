; Instalador de SnapTools (Inno Setup 6). Lo genera packaging/build.ps1, que le pasa Version, FileVersion, Source y Output.
; Se instala solo para el usuario actual, sin administrador. La configuración y el historial están en su perfil,
; así que actualizar encima no los toca.
#define Exe "SnapTools.exe"

[Setup]
; No cambiar nunca: es lo que relaciona una versión con la siguiente.
AppId={{AFD21326-BA17-402B-A971-F091B74D3CA8}
AppName=SnapTools
AppVersion={#Version}
AppVerName=SnapTools {#Version}
AppPublisher=SnapTools contributors
#ifdef Repository
AppPublisherURL={#Repository}
AppSupportURL={#Repository}/issues
AppUpdatesURL={#Repository}/releases
#endif
VersionInfoVersion={#FileVersion}
PrivilegesRequired=lowest
DefaultDirName={autopf}\SnapTools
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; El idioma de Windows; solo pregunta si no es ninguno de los dos.
ShowLanguageDialog=auto
; SnapTools se cierra con su propia orden, que pregunta por los cambios sin guardar: ver CloseSnapTools.
CloseApplications=no
RestartApplications=no
SetupIconFile=..\src\SnapTools.App\Assets\SnapTools.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName=SnapTools
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename=SnapTools-{#Version}-setup-win-x64

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.StillOpen=SnapTools is still open, so nothing has been changed. Close it and try again.
es.StillOpen=SnapTools sigue abierto, así que no se ha cambiado nada. Ciérralo y vuelve a intentarlo.
en.PortableFolder=That folder holds a portable copy of SnapTools. Choose another one.
es.PortableFolder=En esa carpeta hay una copia portable de SnapTools. Elige otra.
en.DeleteData=Do you also want to delete your SnapTools settings and capture history?%n%nThe captures you saved to a folder are kept either way.
es.DeleteData=¿Quieres borrar también la configuración y el historial de capturas de SnapTools?%n%nLas capturas que guardaste en una carpeta se conservan de todas formas.

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Excludes: "\portable.flag,\Data,\Captures,*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\SnapTools"; Filename: "{app}\{#Exe}"

[Run]
; Solo puede haber un SnapTools en marcha: si es la copia portable, recibiría ella las órdenes de la instalada.
Filename: "{app}\{#Exe}"; Parameters: "--close-all"
Filename: "{app}\{#Exe}"; Description: "{cm:LaunchProgram,SnapTools}"; Flags: nowait postinstall skipifsilent
; Tras «Actualizar» vuelve a la bandeja, como estaba, y avisa.
Filename: "{app}\{#Exe}"; Parameters: "--updated"; Flags: nowait; Check: IsUpdate

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';

function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

{ La orden devuelve 1 si algo sigue abierto. Si el programa está dañado y no arranca, se sigue: reinstalar lo arregla. }
function CloseSnapTools: Boolean;
var
  Code: Integer;
begin
  Result := not (Exec(ExpandConstant('{app}\{#Exe}'), '--close-all', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) and (Code = 1));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\portable.flag')) then
    Result := CustomMessage('PortableFolder')
  else if FileExists(ExpandConstant('{app}\{#Exe}')) and not CloseSnapTools then
    Result := CustomMessage('StillOpen');
end;

{ Quita «Iniciar con Windows» solo si abre esta copia y no otra. }
procedure RemoveStartup;
var
  Command: String;
begin
  if RegQueryStringValue(HKCU, RunKey, 'SnapTools', Command) and (Pos(Lowercase(ExpandConstant('{app}\{#Exe}')), Lowercase(Command)) > 0) then
  begin
    RegDeleteValue(HKCU, RunKey, 'SnapTools');
    RegDeleteValue(HKCU, ApprovedKey, 'SnapTools');
  end;
end;

{ Solo lo que crea SnapTools (ver AppPaths.cs): si hay algo más en esas carpetas, se queda. }
procedure DeleteData;
var
  Roaming, Local: String;
begin
  Roaming := ExpandConstant('{userappdata}\SnapTools');
  Local := ExpandConstant('{localappdata}\SnapTools');
  DelTree(Roaming + '\settings*.json*', False, True, False);
  DelTree(Local + '\history', True, True, True);
  DelTree(Local + '\recovery', True, True, True);
  DelTree(Local + '\logs', True, True, True);
  DelTree(Local + '\temp', True, True, True);
  DelTree(Local + '\updates', True, True, True);
  RemoveDir(Roaming);
  RemoveDir(Local);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  case CurUninstallStep of
    usUninstall:
      begin
        if not CloseSnapTools then
        begin
          SuppressibleMsgBox(CustomMessage('StillOpen'), mbError, MB_OK, IDOK);
          Abort;
        end;
        RemoveStartup;
      end;
    usPostUninstall:
      { En silencio no se pregunta y no se borra. }
      if (DirExists(ExpandConstant('{userappdata}\SnapTools')) or DirExists(ExpandConstant('{localappdata}\SnapTools'))) and not UninstallSilent then
        if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then DeleteData;
  end;
end;
