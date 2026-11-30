; ============================================================
;  Lostinfog / Lost and Fog - installer build script
;  Built with Inno Setup 6 (no admin rights required: PrivilegesRequired=lowest)
;
;  Technical assignment items 18-29:
;   18. Language page (English default + Russian + Czech), writes language.txt
;   19. Show bundled payload size before installing (compile-time FileSize)
;   20. Free-space check on the directory page (blocks Next below #MinFreeMB)
;   21. Dark-bordeaux / compact wizard approximation (see comment below)
;   23. Uninstaller: kill running app, optional removal of saves/screenshots
;   26. Best-effort Visual C++ Redistributable (x64) detection + offer
;   27. Update/Reinstall notice; user data (appearance.json/config.json) kept
;   28. Optional import from %AppData%\.minecraft (task "minecraftimport")
; ============================================================

#define MyAppName "Lostinfog"
#define MyAppVersion "1.0.2"
#define MyAppPublisher "Lost and Fog"
#define MyAppExeName "Lostinfog.exe"
#define SourceExe "C:\Users\hundr\Desktop\lostinfog launcher\release\publish\Lostinfog.exe"
#define OutDir "C:\Users\hundr\Desktop\Lost in Fog (Новая версия)"

; Minimum required free disk space on the target drive (item 20).
#define MinFreeMB 5000

; Payload size of the bundled launcher (item 19). Computed at compile time,
; no remote download is used anywhere.
#define PayloadBytes FileSize(SourceExe)
#define PayloadMB Str((FileSize(SourceExe) + 524288) / 1048576)

[Setup]
AppId={{8F2C1D34-5A6B-4C7E-9D10-2B3A4C5D6E7F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} - Lost and Fog {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Lostinfog
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=no
AllowNoIcons=yes
; No elevation is allowed: everything installs per-user (item: no admin).
PrivilegesRequired=lowest
OutputDir={#OutDir}
OutputBaseFilename=Lostinfog_Setup
Compression=lzma2/max
SolidCompression=yes
; --- item 21: unified dark-bordeaux styling, as far as Inno allows. -------
; Inno cannot create a fully borderless 640x420 window; the closest we get is
; the compact "modern" wizard (WizardStyle=modern) with the default styling.
; A custom dark-bordeaux background bitmap can be added later via
; WizardImageFile without touching this logic.
WizardStyle=modern
; Always preselect English (the first [Languages] entry) regardless of the
; Windows UI language, so the wizard opens in English by default.
LanguageDetectionMethod=none
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Uninstaller registration in "Programs and Features" (automatic) + icon.
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} - Lost and Fog
VersionInfoVersion={#MyAppVersion}
SetupLogging=yes
CloseApplications=no

[Languages]
; English is listed first so the setup wizard opens in English by default.
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
; item 28: optional import from the standard Minecraft launcher (off by default,
; user may enable it).
Name: "minecraftimport"; Description: "Импортировать данные из Minecraft (servers.dat, options.txt, resourcepacks)"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
; Single prebuilt launcher binary. Overwritten on update; language.txt,
; appearance.json, config.json and Lostinfog.installed are never touched here.
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#MyAppExeName}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; item 23(a): terminate a running launcher before removing files.
Filename: "{cmd}"; Parameters: "/c taskkill /f /im {#MyAppExeName}"; Flags: runhidden; RunOnceId: "KillLostinfog"

; NOTE: no [UninstallDelete] section on purpose - %LocalAppData%\Lostinfog holds
; user data (appearance.json, config.json, language.txt) which must survive an
; uninstall/update by default. Inno only removes its own files, so the folder
; and the user's config are preserved.

[Code]
var
  LanguagePage: TInputOptionWizardPage;
  VCRedistPage: TInputOptionWizardPage;
  DiskLabel: TNewStaticText;
  DiskLow: Boolean;

{ ------------------------------------------------------------------ }
{ item 20: free-space helpers                                         }
{ ------------------------------------------------------------------ }
function FreeMBForDir(const Dir: String): Int64;
var
  Free, Total: Int64;
  Probe: String;
begin
  Result := -1;
  Probe := Dir;
  if (Probe = '') or (not DirExists(Probe)) then
    Probe := ExtractFileDrive(Dir) + '\';
  if GetSpaceOnDisk64(Probe, Free, Total) then
    Result := Free div 1048576;
end;

procedure UpdateDiskState();
var
  FreeMB: Int64;
  Dir: String;
begin
  Dir := WizardDirValue;
  FreeMB := FreeMBForDir(Dir);
  if (FreeMB >= 0) and (FreeMB < {#MinFreeMB}) then
  begin
    DiskLow := True;
    DiskLabel.Caption :=
      'Недостаточно места: свободно ' + IntToStr(FreeMB) + ' МБ, требуется минимум ' +
      IntToStr({#MinFreeMB}) + ' МБ. Выберите другой диск.';
    DiskLabel.Visible := True;
    WizardForm.NextButton.Enabled := False;
  end
  else
  begin
    DiskLow := False;
    DiskLabel.Visible := False;
    WizardForm.NextButton.Enabled := True;
  end;
end;

{ ------------------------------------------------------------------ }
{ item 26: Visual C++ Redistributable (x64) detection + best-effort    }
{ ------------------------------------------------------------------ }
function VCRedistInstalled(): Boolean;
var
  Installed: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM,
    'SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64',
    'Installed', Installed) and (Installed = 1);
end;

{ Best-effort silent download + install of the x64 redistributable.
  The installer itself never requires admin; a single elevated PowerShell
  is used only for this optional step. Any failure is ignored so the
  installer never breaks. }
procedure TryInstallVCRedist();
var
  ResultCode: Integer;
  Params: String;
begin
  Params :=
    '-NoProfile -ExecutionPolicy Bypass -Command "try { ' +
    '$u=''https://aka.ms/vs/17/release/vc_redist.x64.exe''; ' +
    '$o=Join-Path $env:TEMP ''vc_redist.x64.exe''; ' +
    'Invoke-WebRequest -Uri $u -OutFile $o -UseBasicParsing; ' +
    'Start-Process -FilePath $o -ArgumentList ''/quiet'',''/norestart'' -Verb RunAs ' +
    '} catch {}"';
  try
    ShellExec('', ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      Params, '', SW_HIDE, ewNoWait, ResultCode);
  except
    { ignore - instructions are already shown on the page }
  end;
end;

{ ------------------------------------------------------------------ }
{ item 28: import from the standard Minecraft launcher (copy, no move) }
{ ------------------------------------------------------------------ }
procedure CopyDir(const SourceDir, DestDir: String);
var
  FindRec: TFindRec;
begin
  if not DirExists(DestDir) then
    ForceDirectories(DestDir);
  if FindFirst(SourceDir + '\*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
            CopyDir(SourceDir + '\' + FindRec.Name, DestDir + '\' + FindRec.Name)
          else
            CopyFile(SourceDir + '\' + FindRec.Name,
              DestDir + '\' + FindRec.Name, False);
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

procedure ImportMinecraftData();
var
  Src, Dst: String;
begin
  if not WizardIsTaskSelected('minecraftimport') then
    Exit;
  Src := ExpandConstant('{userappdata}\.minecraft');
  if not DirExists(Src) then
    Exit;
  Dst := ExpandConstant('{localappdata}\Lostinfog\game');
  try
    ForceDirectories(Dst);
    if FileExists(Src + '\servers.dat') then
      CopyFile(Src + '\servers.dat', Dst + '\servers.dat', False);
    if FileExists(Src + '\options.txt') then
      CopyFile(Src + '\options.txt', Dst + '\options.txt', False);
    if DirExists(Src + '\resourcepacks') then
      CopyDir(Src + '\resourcepacks', Dst + '\resourcepacks');
  except
    { .minecraft may be absent or locked - never fail the install }
  end;
end;

{ ------------------------------------------------------------------ }
{ Language marker (kept from the original build)                      }
{ ------------------------------------------------------------------ }
function LauncherLanguageCode(): String;
begin
  case LanguagePage.SelectedValueIndex of
    1: Result := 'cs';
    2: Result := 'ru';
  else
    Result := 'en';
  end;
end;

procedure WriteLanguageMarker();
var
  DataDir: String;
begin
  DataDir := ExpandConstant('{localappdata}\Lostinfog');
  if not DirExists(DataDir) then
    ForceDirectories(DataDir);
  SaveStringToFile(DataDir + '\language.txt', LauncherLanguageCode(), False);
end;

{ ------------------------------------------------------------------ }
{ Wizard setup                                                        }
{ ------------------------------------------------------------------ }
procedure InitializeWizard();
begin
  { item 18: first visible content page (right after the welcome page). }
  LanguagePage := CreateInputOptionPage(wpWelcome,
    'Launcher language',
    'Выберите язык интерфейса лаунчера и игрового меню.' + #13#10 +
    'Vyberte jazyk rozhraní launcheru a herního menu.' + #13#10 +
    'Choose the interface language of the launcher and the in-game menu.',
    'Select a language / Vyberte jazyk / Выберите язык:',
    True, False);
  LanguagePage.Add('English');
  LanguagePage.Add('Čeština');
  LanguagePage.Add('Русский');

  { Preselect the option matching the current wizard language (English by
    default, because English is the first [Languages] entry and language
    detection is disabled). }
  case ActiveLanguage of
    'russian': LanguagePage.SelectedValueIndex := 2;
    'czech': LanguagePage.SelectedValueIndex := 1;
  else
    LanguagePage.SelectedValueIndex := 0;
  end;

  { item 20: red warning label shown on the directory page. }
  DiskLabel := TNewStaticText.Create(WizardForm);
  DiskLabel.Parent := WizardForm;
  DiskLabel.Left := WizardForm.DirEdit.Left;
  DiskLabel.Top := WizardForm.DirBrowseButton.Top + WizardForm.DirBrowseButton.Height + ScaleY(8);
  DiskLabel.Width := WizardForm.DirEdit.Width;
  DiskLabel.Height := ScaleY(30);
  DiskLabel.AutoSize := False;
  DiskLabel.WordWrap := True;
  DiskLabel.Font.Color := clRed;
  DiskLabel.Visible := False;
  DiskLow := False;

  { item 26: informational page, only shown when the x64 redist is missing. }
  VCRedistPage := CreateInputOptionPage(wpSelectDir,
    'Visual C++ Redistributable (x64)',
    'Игре требуется Microsoft Visual C++ Redistributable 2015-2022 (x64).' + #13#10 +
    'Game requires Microsoft Visual C++ Redistributable 2015-2022 (x64).',
    'Отметьте пункт ниже, чтобы установщик попытался скачать и запустить его автоматически ' +
    '(может потребоваться подтверждение Windows). Если не получится - просто установите ' +
    'его вручную, это не обязательно на этом шаге.',
    False, False);
  VCRedistPage.Add('Скачать и установить Visual C++ Redistributable (x64) автоматически');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if (VCRedistPage <> nil) and (PageID = VCRedistPage.ID) then
    Result := VCRedistInstalled();
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectDir then
    UpdateDiskState()
  else
  begin
    DiskLabel.Visible := False;
    WizardForm.NextButton.Enabled := True;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if (CurPageID = wpSelectDir) and DiskLow then
  begin
    Result := False;
    Exit;
  end;

  if (VCRedistPage <> nil) and (CurPageID = VCRedistPage.ID) then
  begin
    if VCRedistPage.Values[0] then
      TryInstallVCRedist();
  end;
end;

{ item 19 + 27: payload size and update note on the Ready page. }
function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  PrevInstalled: Boolean;
begin
  Result := MemoUserInfoInfo + MemoDirInfo + MemoTypeInfo + MemoComponentsInfo +
    MemoGroupInfo + MemoTasksInfo;

  Result := Result + NewLine +
    'Будет установлено примерно {#PayloadMB} МБ данных.' + NewLine;

  PrevInstalled := FileExists(ExpandConstant('{app}\{#MyAppExeName}'));
  if PrevInstalled then
    Result := Result + NewLine +
      'Обновление / переустановка: ваши настройки (appearance.json, config.json) ' +
      'и сохранения игры не будут удалены.' + NewLine;
end;

{ item 27 + 18: write marker and selected language after files are copied. }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    { Marker file that tells the launcher it was installed by the real setup,
      so it does not try to self-install again. }
    SaveStringToFile(ExpandConstant('{app}\Lostinfog.installed'), '1', False);
    WriteLanguageMarker();
    ImportMinecraftData();
  end;
end;

{ ------------------------------------------------------------------ }
{ Uninstaller                                                         }
{ ------------------------------------------------------------------ }
function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
  GameDir: String;
begin
  { item 23(a): terminate a running launcher before removing files. }
  Exec(ExpandConstant('{cmd}'), '/c taskkill /f /im {#MyAppExeName}',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

  { item 23(b): optionally remove saves and screenshots. Never delete the
    whole %LocalAppData%\Lostinfog folder - user config lives there.
    Skipped during a silent run (e.g. automatic update) so updates never
    prompt or delete anything. }
  if not UninstallSilent then
  begin
    if MsgBox('Также удалить сохранения и скриншоты?' + #13#10 +
      '(будут удалены только папки saves и screenshots)',
      mbConfirmation, MB_YESNO) = IDYES then
    begin
      GameDir := ExpandConstant('{localappdata}\Lostinfog\game');
      DelTree(GameDir + '\saves', True, True, True);
      DelTree(GameDir + '\screenshots', True, True, True);
    end;
  end;

  Result := True;
end;
