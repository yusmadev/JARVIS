; Installateur de Jarvis 2 — application native Windows.
; Compiler avec Inno Setup 6 : ISCC.exe installer\Jarvis.iss

#define AppName "Jarvis"
#define AppExe "Jarvis.exe"
; La version n'est écrite qu'une fois, dans Jarvis.csproj : elle est relue dans
; l'exe publié. Deux numéros tenus à la main finissaient par diverger, et
; l'installateur annonçait alors une version que le programme n'avait pas.
; Compiler l'installateur exige donc un publish à jour (build.ps1).
#define AppVersion GetFileVersion("..\publish\" + AppExe)

[Setup]
AppId={{8F3C1B42-6F0B-4C57-9A1E-6B7D2C4E9A11}
AppName={#AppName}
AppVersion={#AppVersion}
; Sans VersionInfoVersion, Setup.exe n'a aucun numéro de fichier : les
; propriétés de l'installateur affichaient une version vide.
VersionInfoVersion={#AppVersion}
AppPublisher=Jarvis
DefaultDirName={localappdata}\Jarvis
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=Output
OutputBaseFilename=Jarvis-Setup
SetupIconFile=..\Assets\jarvis.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=no
AppMutex=Jarvis.Desktop.SingleInstance
MinVersion=10.0.19041
DisableWelcomePage=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"; Flags: unchecked
Name: "autostart"; Description: "Lancer Jarvis à l'ouverture de session"; GroupDescription: "Démarrage :"; Flags: unchecked

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
; Les deux polices embarquées sont sous SIL OFL : leur texte doit accompagner
; l'application, comme les autres composants tiers.
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Assets\Fonts\OFL-*.txt"; DestDir: "{app}\licences"; Flags: ignoreversion
; La voix de Kokoro est un fichier à part, pas un morceau de l'exe : sans
; cette ligne, le moteur local retombait sans le dire sur la voix Windows.
Source: "..\publish\voices\*.npy"; DestDir: "{app}\voices"; Flags: ignoreversion

[InstallDelete]
; L'ancienne version Python (PyInstaller) installée dans le même dossier laisse
; son moteur ici : sans ce nettoyage, elle reste mêlée à la nouvelle version.
Type: filesandordirs; Name: "{app}\_internal"

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Désinstaller {#AppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{userstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "Lancer {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "FermerJarvis"

[UninstallDelete]
; Le dossier ne contient que le programme. Un exe de sauvegarde laissé par une
; mise à jour, un désinstalleur d'une version précédente ou le cache WebView2
; resteraient sinon après la désinstallation, et feraient croire à une
; installation encore présente.
Type: filesandordirs; Name: "{app}"

[Code]
const
  WebView2Key = 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  OldAppKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6F1C8D72-5B4E-4A31-9C7E-2D8B0F4A6C11}_is1';

function WebView2InFolder(Folder: String): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if not FindFirst(Folder + '\*', FindRec) then
    Exit;
  try
    repeat
      if ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and
         (FindRec.Name <> '.') and (FindRec.Name <> '..') and
         FileExists(Folder + '\' + FindRec.Name + '\msedgewebview2.exe') then
      begin
        Result := True;
        Exit;
      end;
    until not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function WebView2Installed(): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(HKCU, WebView2Key, 'pv', Version) and (Version <> '');
  if not Result then
    Result := RegQueryStringValue(HKLM, WebView2Key, 'pv', Version) and (Version <> '');
  if not Result then
    Result := RegQueryStringValue(HKLM32, WebView2Key, 'pv', Version) and (Version <> '');
  if Result then
    Exit;
  // Une installation Evergreen posée avec Edge n'écrit aucune de ces clés : le
  // programme, rangé dans un dossier de version, est alors la seule preuve
  // fiable. Sans ce repli, l'avertissement s'affichait alors que WebView2 était
  // bien installé.
  Result := WebView2InFolder(ExpandConstant('{pf32}\Microsoft\EdgeWebView\Application'))
    or WebView2InFolder(ExpandConstant('{pf64}\Microsoft\EdgeWebView\Application'));
end;

function SameFolder(A, B: String): Boolean;
begin
  A := Lowercase(A);
  B := Lowercase(B);
  if (Length(A) > 0) and (A[Length(A)] = '\') then Delete(A, Length(A), 1);
  if (Length(B) > 0) and (B[Length(B)] = '\') then Delete(B, Length(B), 1);
  Result := (A <> '') and (A = B);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  // Une instance ouverte garde Jarvis.exe verrouillé : l'installateur doit la
  // fermer, sinon Windows conserve l'ancien programme.
  Exec(ExpandConstant('{cmd}'), '/C taskkill /IM {#AppExe} /F', '',
    SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(400);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  OldFolder: String;
begin
  if CurStep = ssPostInstall then
  begin
    // L'ancienne version Python s'enregistrait sous un autre identifiant, dans le
    // même dossier : son entrée de désinstallation ne correspond plus à rien et
    // trompe sur la version installée. On la retire si elle vise bien ce dossier.
    if RegQueryStringValue(HKCU, OldAppKey, 'InstallLocation', OldFolder) and
       SameFolder(OldFolder, ExpandConstant('{app}')) then
    begin
      RegDeleteKeyIncludingSubkeys(HKCU, OldAppKey);
    end;

    // SuppressibleMsgBox et non MsgBox : une installation silencieuse ne doit
    // jamais rester bloquée sur une boîte de dialogue invisible.
    if not WebView2Installed() then
      SuppressibleMsgBox('Jarvis est installé. La connexion à Mon Bureau Numérique utilise Microsoft Edge WebView2, '
        + 'qui ne semble pas présent sur cet ordinateur.' + #13#10#13#10
        + 'Installe « Microsoft Edge WebView2 Runtime » (gratuit, chez Microsoft) pour voir '
        + 'l''emploi du temps et le cahier de textes. Le reste de Jarvis fonctionne sans lui.',
        mbInformation, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    // Le démarrage automatique est écrit par l'application, pas par
    // l'installateur : sans cette ligne, la valeur survit à la désinstallation
    // et Windows tenterait de lancer un programme qui n'existe plus.
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Jarvis');
  end;
end;
