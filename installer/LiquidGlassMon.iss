; Liquid Glass 硬件监控 —— Inno Setup 6 安装脚本
;
; 不单独维护第二套打包规则：版本号、产物路径、图标全部由 build.ps1 传入，
; 而 build.ps1 又是 CI / Release 唯一的出包入口。
;
;   ISCC.exe /DAppVersion=0.6.0 ^
;            /DSourceExe=...\dist\LiquidGlassMon.exe ^
;            /DOutDir=...\dist ^
;            /DIconFile=...\src\LiquidGlassMon\Resources\lghm.ico ^
;            installer\LiquidGlassMon.iss
;
; 下面四个 #ifndef 只是让脚本能单独双击编译（Inno 自带 IDE），不等于发布路径。

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\LiquidGlassMon.exe"
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif
#ifndef IconFile
  #define IconFile "..\src\LiquidGlassMon\Resources\lghm.ico"
#endif

#define AppName "Liquid Glass Hardware Monitoring"
#define AppExe "LiquidGlassMon.exe"
#define AppPublisher "fanggafa"
#define AppUrl "https://github.com/fanggafa/liquid-glass"

[Setup]
; 固定 AppId：Inno 靠它认出「同一个程序的旧版本」并原地升级。改掉它，
; 用户机器上就会出现两个条目、两份卸载项。
AppId={{7C4E2B1A-9F3D-4A6E-B1C8-5D2E7A0C3F19}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} 安装程序
VersionInfoProductName={#AppName}

; 默认装进 Program Files，但目录页保留：用户可以把程序放到任意目录
; （D 盘、移动硬盘、绿色目录都行）。
DefaultDirName={autopf}\Liquid Glass Hardware Monitoring
DisableDirPage=no
UsePreviousAppDir=yes
DefaultGroupName={#AppName}
AllowNoIcons=yes

; 程序清单要求管理员权限（要读 MSR / SMBus 才有温度和风扇），安装写
; Program Files 同样需要，所以整个安装流程都是提权的。
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

; 22 MB 的单文件，lzma2 能压到一半左右。
Compression=lzma2/max
SolidCompression=yes

OutputDir={#OutDir}
OutputBaseFilename=LiquidGlassMon-Setup
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
; 安装包自身的界面语言：中文。isl 随仓库分发，不依赖编译器自带的语言列表。
ShowLanguageDialog=no

; 正在运行的实例锁着 exe（Windows 允许改名、不允许删除），
; 由下面 [Code] 里的 PrepareToInstall 先结束它，再让 Inno 覆盖。
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion
; 许可证与第三方声明随程序落地，用户装完就能看到自己拿到了什么。
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "立即运行 {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; 更新时留下的 <exe>.old 之类不属于安装清单，一并清掉。
Type: filesandordirs; Name: "{app}"

[Code]
var
  RemoveSettings: Boolean;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  // 覆盖安装：旧实例还在跑的时候 exe 是不可删除的，先结束它，
  // 否则用户会在最后一步看到「文件正在使用」而不知道点哪里。
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '',
       SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '',
         SW_HIDE, ewWaitUntilTerminated, Code);

    // 设置和日志在 %APPDATA%，卸载程序默认不碰用户数据。静默卸载按「保留」
    // 处理：那通常是批处理或部署脚本，没有人能回答这个问题。
    if not UninstallSilent then
      RemoveSettings := MsgBox('是否同时删除本地设置（%APPDATA%\LiquidGlassMon）？' + #13#10 +
                               '选择「否」会保留，重新安装后配置依然有效。',
                               mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  end
  else if (CurUninstallStep = usPostUninstall) and RemoveSettings then
    DelTree(ExpandConstant('{userappdata}\LiquidGlassMon'), True, True, True);
end;
