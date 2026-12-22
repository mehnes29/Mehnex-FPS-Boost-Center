[Setup]
AppId={{8F6A2D1E-4C3B-4E91-9A2D-7B5F3E10A9C4}
AppName=Mehnex FPS Boost Center
AppVersion=2.3.0
AppVerName=Kontrol Panel 2.3.0
AppPublisher=mehnes_2917
DefaultDirName={autopf}\Kontrol Panel
DefaultGroupName=Kontrol Panel
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=KontrolPanel_Setup
SetupIconFile=..\config\app.ico
UninstallDisplayIcon={app}\KontrolPanel.exe
UninstallDisplayName=Mehnex FPS Boost Center
VersionInfoVersion=2.3.0.0
VersionInfoCompany=mehnes_2917
VersionInfoDescription=Mehnex FPS Boost Center Kurulum Sihirbazi
VersionInfoProductName=Mehnex FPS Boost Center
VersionInfoCopyright=Copyright (c) 2026 mehnes_2917
Compression=none
SolidCompression=no
WizardStyle=modern
CloseApplications=force

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "MasaÃ¼stÃ¼ne Kontrol Panel kÄ±sayolu oluÅŸtur"; GroupDescription: "KÄ±sayollar:"; Flags: checkedonce
Name: "autostart"; Description: "Windows aÃ§Ä±lÄ±ÅŸÄ±nda otomatik baÅŸlat (YÃ¶netici yetkili)"; GroupDescription: "BaÅŸlangÄ±Ã§:"; Flags: checkedonce
Name: "pawnio"; Description: "PawnIO Resmi SensÃ¶r SÃ¼rÃ¼cÃ¼sÃ¼nÃ¼ kur (yÃ¼klÃ¼ deÄŸilse indirir)"; GroupDescription: "Opsiyonel BileÅŸenler:"; Flags: checkedonce
Name: "openrgb"; Description: "OpenRGB 1.1 kur (TÃ¼m klavye/mouse RGB â€” yÃ¼klÃ¼ deÄŸilse)"; GroupDescription: "Opsiyonel BileÅŸenler:"; Flags: unchecked
Name: "eqapo"; Description: "Equalizer APO kur (CanlÄ± 10-Bant KulaklÄ±k EQ â€” yÃ¼klÃ¼ deÄŸilse)"; GroupDescription: "Opsiyonel BileÅŸenler:"; Flags: unchecked

[Files]
Source: "..\dist\KontrolPanel.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\KontrolPanel.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\update_repo.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\dist\*.dll"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Kontrol Panel"; Filename: "{app}\KontrolPanel.exe"; IconFilename: "{app}\KontrolPanel.exe"
Name: "{group}\Kontrol Panel KaldÄ±r"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Kontrol Panel"; Filename: "{app}\KontrolPanel.exe"; IconFilename: "{app}\KontrolPanel.exe"; Tasks: desktopicon

[Run]
Filename: "schtasks.exe"; Parameters: "/Create /TN ""KontrolPanel_AutoStart"" /TR ""\""{app}\KontrolPanel.exe\"" --minimized"" /SC ONLOGON /RL HIGHEST /F"; Flags: runhidden waituntilterminated; Tasks: autostart
Filename: "winget.exe"; Parameters: "install -e --id jthedering.EqualizerAPO --silent --accept-package-agreements --accept-source-agreements"; StatusMsg: "Equalizer APO kuruluyor..."; Flags: runhidden waituntilterminated skipifdoesntexist; Tasks: eqapo
Filename: "{app}\KontrolPanel.exe"; Description: "Kontrol Panel'i ÅŸimdi baÅŸlat"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
Filename: "taskkill.exe"; Parameters: "/F /IM KontrolPanel.exe"; Flags: runhidden waituntilterminated; RunOnceId: "KillAppBeforeUninstall"
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""KontrolPanel_AutoStart"" /F"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAutoStart"

[Code]
var
  DownloadPage: TDownloadWizardPage;
  MaintPage: TInputOptionWizardPage;
  ExistingUninstallExe: String;

function GetExistingUninstallString: String;
var
  UninstStr: String;
begin
  Result := '';
  if RegQueryStringValue(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8F6A2D1E-4C3B-4E91-9A2D-7B5F3E10A9C4}_is1', 'UninstallString', UninstStr) or
     RegQueryStringValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8F6A2D1E-4C3B-4E91-9A2D-7B5F3E10A9C4}_is1', 'UninstallString', UninstStr) then
  begin
    Result := RemoveQuotes(UninstStr);
  end;
end;

procedure InitializeWizard;
begin
  ExistingUninstallExe := GetExistingUninstallString();
  MaintPage := CreateInputOptionPage(wpWelcome,
    'Kontrol Panel Zaten Kurulu â€” BakÄ±m SeÃ§enekleri',
    'Mevcut kurulumu onarabilir (Repair) veya tamamen kaldÄ±rabilirsin (Uninstall).',
    'LÃ¼tfen yapmak istediÄŸin iÅŸlemi seÃ§ip Ä°leri''ye tÄ±kla:',
    True, False);
  MaintPage.Add('Tamir Et / GÃ¼ncelle (Repair) â€” Eksik veya bozuk dosyalarÄ± onarÄ±r ve son sÃ¼rÃ¼me gÃ¼nceller');
  MaintPage.Add('UygulamayÄ± KaldÄ±r (Uninstall) â€” Kontrol Panel''i, kÄ±sayollarÄ± ve baÅŸlangÄ±Ã§ kaydÄ±nÄ± tamamen siler');
  MaintPage.SelectedValueIndex := 0;

  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = MaintPage.ID then
    Result := (ExistingUninstallExe = '') or (not FileExists(ExistingUninstallExe));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResCode: Integer;
begin
  Result := '';
  Exec('taskkill.exe', '/F /IM KontrolPanel.exe', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
  Sleep(500);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ResCode: Integer;
  NeedPawn, NeedRgb: Boolean;
begin
  Result := True;

  if (CurPageID = MaintPage.ID) and (MaintPage.SelectedValueIndex = 1) then
  begin
    if MsgBox('Kontrol Panel bilgisayarÄ±ndan tamamen kaldÄ±rÄ±lsÄ±n mÄ±?', mbConfirmation, MB_YESNO) = IDYES then
    begin
      Exec('taskkill.exe', '/F /IM KontrolPanel.exe', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
      Exec(ExistingUninstallExe, '', '', SW_SHOWNORMAL, ewNoWait, ResCode);
      Abort;
    end
    else
    begin
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = wpReady then
  begin
    NeedPawn := WizardIsTaskSelected('pawnio') and (not FileExists(ExpandConstant('{sys}\drivers\PawnIO.sys'))) and (not DirExists(ExpandConstant('{autopf}\PawnIO')));
    NeedRgb  := WizardIsTaskSelected('openrgb') and (not FileExists(ExpandConstant('{autopf}\OpenRGB\OpenRGB.exe')));
    if NeedPawn or NeedRgb then
    begin
      DownloadPage.Clear;
      if NeedPawn then
        DownloadPage.Add('https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe', 'PawnIO_setup.exe', '');
      if NeedRgb then
        DownloadPage.Add('https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip', 'OpenRGB_1.1.zip', '');
      DownloadPage.Show;
      try
        try
          DownloadPage.Download;
        except
        end;
      finally
        DownloadPage.Hide;
      end;
    end;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResCode: Integer;
  PawnExe: String;
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('pawnio') then
    begin
      PawnExe := ExpandConstant('{tmp}\PawnIO_setup.exe');
      if FileExists(PawnExe) then
      begin
        Exec(PawnExe, '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
        Exec('sc.exe', 'config PawnIO start= auto', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
        Exec('sc.exe', 'start PawnIO', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
      end;
    end;
    if WizardIsTaskSelected('openrgb') then
    begin
      if FileExists(ExpandConstant('{tmp}\OpenRGB_1.1.zip')) and not FileExists(ExpandConstant('{autopf}\OpenRGB\OpenRGB.exe')) then
      begin
        ForceDirectories(ExpandConstant('{autopf}\OpenRGB'));
        Exec('tar.exe', '-xf "' + ExpandConstant('{tmp}\OpenRGB_1.1.zip') + '" --strip-components=1 -C "' + ExpandConstant('{autopf}\OpenRGB') + '"', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
      end;
    end;
  end;
end;

