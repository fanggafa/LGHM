; LGHM —— Inno Setup 6 安装脚本
;
; 不单独维护第二套打包规则：版本号、产物路径、图标全部由 build.ps1 传入，
; 而 build.ps1 又是 CI / Release 唯一的出包入口。
;
;   ISCC.exe /DAppVersion=0.7.0 ^
;            /DSourceExe=...\dist\LGHM.exe ^
;            /DOutDir=...\dist ^
;            /DIconFile=...\src\LGHM\Resources\lghm.ico ^
;            installer\LGHM.iss
;
; 下面四个 #ifndef 只是让脚本能单独双击编译（Inno 自带 IDE），不等于发布路径。

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\LGHM.exe"
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif
#ifndef IconFile
  #define IconFile "..\src\LGHM\Resources\lghm.ico"
#endif

; 产品名就是 LGHM，全称 Liquid Glass Hardware Monitoring 放在注释和描述字段里：
; 「设置 → 应用」的列表宽度有限，四行长的名字会被截断，缩写反而更好认。
#define AppName "LGHM"
#define AppFullName "Liquid Glass Hardware Monitoring"
#define AppExe "LGHM.exe"
#define AppPublisher "fanggafa"
#define AppUrl "https://github.com/fanggafa/liquid-glass"

[Setup]
; 固定 AppId：Inno 靠它认出「同一个程序的旧版本」并原地升级。改掉它，
; 用户机器上就会出现两个条目、两份卸载项。0.6.0 改成 LGHM 这个名字时
; 特意保留了原值，所以从 0.6.0 升上来的用户是原地升级，不是又装一份。
AppId={{7C4E2B1A-9F3D-4A6E-B1C8-5D2E7A0C3F19}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
AppComments={#AppFullName}
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} 安装程序
VersionInfoProductName={#AppName}
VersionInfoProductTextVersion={#AppVersion}

; 默认装进 Program Files，但目录页保留：用户可以把程序放到任意目录
; （D 盘、移动硬盘、绿色目录都行）。
DefaultDirName={autopf}\LGHM
DisableDirPage=no
; 从 0.6.0 升级时沿用原来的安装目录（当时叫 Liquid Glass Hardware Monitoring），
; 否则同一个程序会在 Program Files 下留两份。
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
OutputBaseFilename=LGHM-Setup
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

[InstallDelete]
; 0.6.0 的快捷方式是按全称命名的，改名后那条会变成点不开的死链接。
; 两个 profile 都写：升级时装的是哪个开始菜单取决于当年的安装模式。
Type: files; Name: "{commonprograms}\{#AppFullName}.lnk"
Type: files; Name: "{userprograms}\{#AppFullName}.lnk"
Type: files; Name: "{commondesktop}\{#AppFullName}.lnk"
Type: files; Name: "{userdesktop}\{#AppFullName}.lnk"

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

procedure KillRunning;
var
  Code: Integer;
begin
  // 覆盖安装：旧实例还在跑的时候 exe 是不可删除的，先结束它，
  // 否则用户会在最后一步看到「文件正在使用」而不知道点哪里。
  // 旧名也要杀：从 0.6.0 升级上来的那一刻，跑着的进程还叫 LiquidGlassMon.exe，
  // 漏掉它就会一直占着 {app} 目录。
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '',
       SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im LiquidGlassMon.exe', '',
       SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  KillRunning;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    KillRunning;

    // 设置和日志在 %APPDATA%，卸载程序默认不碰用户数据。静默卸载按「保留」
    // 处理：那通常是批处理或部署脚本，没有人能回答这个问题。
    if not UninstallSilent then
      RemoveSettings := MsgBox('是否同时删除本地设置（%APPDATA%\LGHM）？' + #13#10 +
                               '选择「否」会保留，重新安装后配置依然有效。',
                               mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  end
  else if (CurUninstallStep = usPostUninstall) and RemoveSettings then
  begin
    DelTree(ExpandConstant('{userappdata}\LGHM'), True, True, True);
    // 0.7.0 之前设置存在旧名目录下；用户既然答了「删」，就一起清掉。
    DelTree(ExpandConstant('{userappdata}\LiquidGlassMon'), True, True, True);
  end;
end;
