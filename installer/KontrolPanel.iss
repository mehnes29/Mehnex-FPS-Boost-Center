[Setup]
AppId={{8F6A2D1E-4C3B-4E91-9A2D-7B5F3E10A9C4}
AppName=Mehnex FPS Boost Center
AppVersion=3.2.0
AppVerName=Mehnex FPS Boost Center 3.2.0
AppPublisher=mehnes_2917
DefaultDirName={autopf}\Mehnex FPS Boost Center
DefaultGroupName=Mehnex FPS Boost Center
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Mehnex_FPS_Boost_Center_Setup
SetupIconFile=..\config\app.ico
UninstallDisplayIcon={app}\MehnexFPSBoostCenter.exe
UninstallDisplayName=Mehnex FPS Boost Center
VersionInfoVersion=3.2.0.0
VersionInfoCompany=mehnes_2917
VersionInfoDescription=Mehnex FPS Boost Center Kurulum Sihirbazi
VersionInfoProductName=Mehnex FPS Boost Center
VersionInfoCopyright=Copyright (c) 2026 mehnes_2917
Compression=none
SolidCompression=no
WizardStyle=modern
WizardImageFile=..\config\wizard_side.bmp
WizardSmallImageFile=..\config\wizard_small.bmp
CloseApplications=force
ShowLanguageDialog=yes
UsePreviousLanguage=no
UsePreviousAppDir=no

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "portuguese"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "dutch"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "danish"; MessagesFile: "compiler:Languages\Danish.isl"
Name: "finnish"; MessagesFile: "compiler:Languages\Finnish.isl"
Name: "hebrew"; MessagesFile: "compiler:Languages\Hebrew.isl"
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "norwegian"; MessagesFile: "compiler:Languages\Norwegian.isl"
Name: "slovak"; MessagesFile: "compiler:Languages\Slovak.isl"
Name: "slovenian"; MessagesFile: "compiler:Languages\Slovenian.isl"
Name: "swedish"; MessagesFile: "compiler:Languages\Swedish.isl"
Name: "bulgarian"; MessagesFile: "compiler:Languages\Bulgarian.isl"
Name: "catalan"; MessagesFile: "compiler:Languages\Catalan.isl"
Name: "armenian"; MessagesFile: "compiler:Languages\Armenian.isl"
Name: "corsican"; MessagesFile: "compiler:Languages\Corsican.isl"
Name: "tamil"; MessagesFile: "compiler:Languages\Tamil.isl"
Name: "thai"; MessagesFile: "compiler:Languages\Thai.isl"

[Tasks]
Name: "desktopicon"; Description: "Masaüstüne Mehnex FPS Boost Center kısayolu oluştur"; GroupDescription: "Kısayollar:"; Flags: checkedonce
Name: "autostart"; Description: "Windows açılışında otomatik başlat (Yönetici yetkili)"; GroupDescription: "Başlangıç:"; Flags: checkedonce
Name: "pawnio"; Description: "PawnIO Resmi Sensör Sürücüsünü kur (yüklü değilse indirir)"; GroupDescription: "Opsiyonel Bileşenler:"; Flags: checkedonce
Name: "openrgb"; Description: "OpenRGB 1.1 kur (Tüm klavye/mouse RGB — yüklü değilse)"; GroupDescription: "Opsiyonel Bileşenler:"; Flags: unchecked
Name: "eqapo"; Description: "Equalizer APO kur (Canlı 10-Bant Kulaklık EQ — yüklü değilse)"; GroupDescription: "Opsiyonel Bileşenler:"; Flags: unchecked

[InstallDelete]
Type: files; Name: "{app}\KontrolPanel.exe"
Type: files; Name: "{app}\KontrolPanel.exe.config"
[Files]
Source: "..\dist\MehnexFPSBoostCenter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\MehnexFPSBoostCenter.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\app.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\update_repo.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\dist\*.dll"; DestDir: "{app}"; Flags: ignoreversion


[Registry]
Root: HKCU; Subkey: "Software\MehnexFPSBoostCenter"; ValueType: string; ValueName: "Language"; ValueData: "{language}"; Flags: uninsdeletekey

[Icons]
Name: "{group}\Mehnex FPS Boost Center"; Filename: "{app}\MehnexFPSBoostCenter.exe"; IconFilename: "{app}\MehnexFPSBoostCenter.exe"
Name: "{group}\Mehnex FPS Boost Center Kaldır"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Mehnex FPS Boost Center"; Filename: "{app}\MehnexFPSBoostCenter.exe"; IconFilename: "{app}\MehnexFPSBoostCenter.exe"; Tasks: desktopicon

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""$a = New-ScheduledTaskAction -Execute '{app}\MehnexFPSBoostCenter.exe' -WorkingDirectory '{app}'; $t = New-ScheduledTaskTrigger -AtLogOn; $t.Delay = 'PT4S'; $s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -StartWhenAvailable; Register-ScheduledTask -TaskName 'MehnexFPSBoostCenter_AutoStart' -Action $a -Trigger $t -Settings $s -RunLevel Highest -Force"""; Flags: runhidden waituntilterminated; Tasks: autostart
Filename: "winget.exe"; Parameters: "install -e --id jthedering.EqualizerAPO --silent --accept-package-agreements --accept-source-agreements"; StatusMsg: "Equalizer APO kuruluyor..."; Flags: runhidden waituntilterminated skipifdoesntexist; Tasks: eqapo
Filename: "{app}\MehnexFPSBoostCenter.exe"; Description: "Mehnex FPS Boost Center'ı şimdi başlat"; Flags: nowait postinstall skipifsilent shellexec
Filename: "{app}\MehnexFPSBoostCenter.exe"; Flags: nowait skipifnotsilent shellexec

[UninstallRun]
Filename: "taskkill.exe"; Parameters: "/F /IM MehnexFPSBoostCenter.exe"; Flags: runhidden waituntilterminated; RunOnceId: "KillAppBeforeUninstall"
Filename: "schtasks.exe"; Parameters: "/Delete /TN ""MehnexFPSBoostCenter_AutoStart"" /F"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAutoStart"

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
    'Mehnex FPS Boost Center Zaten Kurulu — Bakım Seçenekleri',
    'Mevcut kurulumu onarabilir (Repair) veya tamamen kaldırabilirsin (Uninstall).',
    'Lütfen yapmak istediğin işlemi seçip Sonraki''ye tıkla:',
    True, False);
  MaintPage.Add('Tamir Et / Güncelle (Repair) — Eksik veya bozuk dosyaları onarır ve son sürüme günceller');
  MaintPage.Add('Uygulamayı Kaldır (Uninstall) — Mehnex FPS Boost Center''ı, kısayolları ve başlangıç kaydını tamamen siler');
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
  Exec('schtasks.exe', '/Delete /TN "KontrolPanel_AutoStart" /F', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
  Exec('taskkill.exe', '/F /IM MehnexFPSBoostCenter.exe', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
  DeleteFile(ExpandConstant('{autodesktop}\Kontrol Panel.lnk'));
  DeleteFile(ExpandConstant('{userdesktop}\Kontrol Panel.lnk'));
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
    if MsgBox('Mehnex FPS Boost Center bilgisayarından tamamen kaldırılsın mı?', mbConfirmation, MB_YESNO) = IDYES then
    begin
      Exec('taskkill.exe', '/F /IM KontrolPanel.exe', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
  Exec('schtasks.exe', '/Delete /TN "KontrolPanel_AutoStart" /F', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
  Exec('taskkill.exe', '/F /IM MehnexFPSBoostCenter.exe', '', SW_HIDE, ewWaitUntilTerminated, ResCode);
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
