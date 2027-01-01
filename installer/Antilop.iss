#define Product "Antilop Cleaner"
#define AppExe "Antilop Cleaner.exe"
#define FullVersion GetVersionNumbersString("..\dist\AntilopCleaner.exe")
#define Version Copy(FullVersion, 1, Len(FullVersion) - 2)
[Setup]
#ifdef SignRelease
SignTool=AntilopSign
SignedUninstaller=yes
#endif
AppId=AntilopGames.AntilopCleaner
AppName={#Product}
AppVersion={#Version}
UninstallDisplayName={#Product}
AppPublisher=Antilop Games
DefaultDirName={localappdata}\Programs\{#Product}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableFinishedPage=no
WizardStyle=modern
SetupIconFile=..\src\AntilopCleaner.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\dist
OutputBaseFilename=Antilop Cleaner Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
tr.DesktopLink=Masaüstü kısayolu oluştur
en.DesktopLink=Create a desktop shortcut
tr.StartApp=Antilop Cleaner’ı aç
en.StartApp=Launch Antilop Cleaner

[Messages]
tr.ConfirmUninstall=Antilop Cleaner, kısayolları, ayarları ve temizlik geçmişi kalıcı olarak silinecek.%n%nUygulamayı kaldırmak istiyor musun?
en.ConfirmUninstall=Antilop Cleaner, its shortcuts, preferences and cleanup history will be permanently removed.%n%nUninstall the app?

[Files]
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\AntilopCleaner.exe"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#Product}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{userdesktop}\{#Product}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Check: WizardSilent and DesktopRequested

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:StartApp}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{userdesktop}\{#Product}.lnk"
Type: files; Name: "{localappdata}\AntilopCleaner\language.txt"
Type: files; Name: "{localappdata}\AntilopCleaner\theme.txt"
Type: files; Name: "{localappdata}\AntilopCleaner\history.txt"
Type: files; Name: "{localappdata}\AntilopCleaner\history.txt.yeni"
Type: dirifempty; Name: "{localappdata}\AntilopCleaner"

[Code]
var
  DesktopOption: TNewCheckBox;

function DesktopRequested: Boolean;
begin
  Result := ExpandConstant('{param:DESKTOP|1}') = '1';
end;

procedure InitializeWizard;
begin
  DesktopOption := TNewCheckBox.Create(WizardForm);
  DesktopOption.Parent := WizardForm.FinishedPage;
  DesktopOption.Caption := CustomMessage('DesktopLink');
  DesktopOption.Checked := True;
end;

procedure CurPageChanged(PageID: Integer);
begin
  if PageID = wpFinished then begin
    WizardForm.RunList.Height := ScaleY(24);
    DesktopOption.SetBounds(WizardForm.RunList.Left, WizardForm.RunList.Top + ScaleY(26),
      WizardForm.RunList.Width, ScaleY(24));
    DesktopOption.BringToFront;
  end;
end;

function NextButtonClick(PageID: Integer): Boolean;
var
  Link: String;
begin
  Result := True;
  if (PageID = wpFinished) and not WizardSilent then begin
    Link := ExpandConstant('{userdesktop}\{#Product}.lnk');
    if DesktopOption.Checked then
      CreateShellLink(Link, '{#Product}', ExpandConstant('{app}\{#AppExe}'), '',
        ExpandConstant('{app}'), '', 0, SW_SHOWNORMAL)
    else if FileExists(Link) then
      DeleteFile(Link);
  end;
end;
