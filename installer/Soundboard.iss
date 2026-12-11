; Inno Setup 6 Skript für das Soundboard.
; Wird im CI (.github/workflows/build.yml) gebaut:
;   iscc /DAppVersion=0.2.0 /DSourceExe=..\publish\Soundboard.exe installer\Soundboard.iss
;
; VB-CABLE wird bewusst NICHT mitgeliefert: Laut VB-Audio-Lizenz braucht die
; Weitergabe gekaufte Lizenzen (https://vb-audio.com/Services/licensing.htm).
; Stattdessen prüft das Setup, ob VB-CABLE installiert ist, und bietet sonst
; an, die offizielle Downloadseite zu öffnen.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\publish\Soundboard.exe"
#endif

#define AppName "Soundboard"
#define AppExe "Soundboard.exe"
#define VbCableUrl "https://vb-audio.com/Cable/"

[Setup]
AppId={{6F3C2A9E-5B1D-4E7A-9C2F-8D4B1A7E3C55}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=FrezGo
AppPublisherURL=https://github.com/FrezGo/Soundbord
AppSupportURL=https://github.com/FrezGo/Soundbord
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Standard: Installation nur für den aktuellen Benutzer, ohne Admin-Abfrage.
; Im Dialog kann man auch "für alle Benutzer" wählen.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\installer-output
OutputBaseFilename=Soundboard-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
de.OpenVbCable=VB-CABLE-Downloadseite öffnen (wird für Discord benötigt)
en.OpenVbCable=Open the VB-CABLE download page (needed for Discord)
de.VbCableMissing=Hinweis: VB-CABLE ist noch nicht installiert.%n%nDamit deine Sounds in Discord ankommen, brauchst du den kostenlosen Treiber VB-CABLE von VB-Audio. Lade das ZIP herunter, entpacke es und starte VBCABLE_Setup_x64.exe als Administrator. Danach den PC neu starten.
en.VbCableMissing=Note: VB-CABLE is not installed yet.%n%nTo get your sounds into Discord you need the free VB-CABLE driver by VB-Audio. Download the ZIP, extract it and run VBCABLE_Setup_x64.exe as administrator, then restart your PC.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{#VbCableUrl}"; Description: "{cm:OpenVbCable}"; Flags: postinstall shellexec nowait skipifsilent; Check: not IsVbCableInstalled
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: postinstall nowait skipifsilent

; Einstellungen in %AppData%\Soundboard bleiben bei der Deinstallation erhalten.

[Code]
function IsVbCableInstalled: Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{sys}\drivers\vbaudio_cable*.sys'), FindRec);
  if Result then
    FindClose(FindRec);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and not IsVbCableInstalled then
    WizardForm.FinishedLabel.Caption := CustomMessage('VbCableMissing');
end;
