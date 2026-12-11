# LGHM

Windows 系统托盘常驻的硬件监控面板，**iOS 26 液态玻璃**风格，C# / .NET 8 实现。
全称 **Liquid Glass Hardware Monitoring**，项目名与可执行文件均为 **LGHM**。

无边框、逐像素透明、真实玻璃质感；CPU / GPU / 内存 / 磁盘 / 网络 / Ping / 温度 / 风扇一目了然。
默认**亮色玻璃**，设置页可一键切到**暗色玻璃**，弹层同步换色；两套主题共用同一套字号与对比度。

[![Release](https://img.shields.io/github/v/release/fanggafa/LGHM)](https://github.com/fanggafa/LGHM/releases/latest)
[![License](https://img.shields.io/github/license/fanggafa/LGHM)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)](https://github.com/fanggafa/LGHM)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/)

![面板](docs/panel.png?v=10)

| 硬件详情 | 进程管理 | 设置 |
| --- | --- | --- |
| ![硬件详情](docs/details.png?v=10) | ![进程管理](docs/processes.png?v=10) | ![设置](docs/settings_sheet.png?v=10) |

---

## 目录

- [快速开始](#快速开始)
- [功能](#功能)
- [更新](#更新)
- [权限说明](#权限说明重要)
- [配置](#配置)
- [技术要点](#技术要点)
- [已知限制](#已知限制)
- [开发与贡献](#开发与贡献)
- [项目结构](#项目结构)
- [许可](#许可)

---

## 快速开始

### 方式一：安装包（推荐）

从 [Releases](https://github.com/fanggafa/LGHM/releases/latest) 下载 **`LGHM-Setup.exe`**（约 11 MB），
双击运行，走标准安装向导：

1. 许可协议（MIT）
2. **选择安装目录** —— 默认 `C:\Program Files\LGHM`，可以改成任意位置
3. 是否创建桌面快捷方式（开始菜单快捷方式总会创建）
4. 装完可直接勾选「立即运行」

装完后「设置 → 应用」里会出现卸载项，卸载时会问是否一并删除本地设置。
**不含广告、捆绑、开机自启**：开机自启在程序的设置页里手动开。

### 方式二：便携版

下载 **`LGHM.exe`**（约 22 MB），放到任意目录双击运行。
不写注册表、不建快捷方式、不留卸载残留，删掉文件即卸载。适合放 U 盘或绿色部署。

两种方式拿到的是**同一个可执行文件**，安装包只是多了一层外壳（快捷方式 + 卸载项 + 目录选择）。

**无需安装 .NET 运行时，无需任何额外组件。** 单文件自包含，首次启动弹一次 UAC 授权；
传感器驱动（PawnIO）也在这个文件里，首次运行自动装好，不需要单独下载驱动。

**之后的升级也不用再下载**：程序自己检查新版本，设置里点一下「更新」就完成替换并重启，
见 [更新](#更新)。装到 `Program Files` 也一样能升——程序本身就以管理员权限运行。

### 方式三：从源码构建

**环境要求**：Windows 10/11 x64 + [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
git clone https://github.com/fanggafa/LGHM.git
cd LGHM\src\LGHM

dotnet publish -c Release -r win-x64 -o ..\..\dist
# 产物：dist\LGHM.exe
```

仓库根目录的 `build.ps1` 封装了同样的流程，并且把「打包规则」集中在这一个文件里
——CI 和 Release 工作流都调用它，本地构建与发布产物不会走样：

```powershell
.\build.ps1                      # 产物：dist\LGHM.exe + dist\SHA256SUMS.txt
.\build.ps1 -Installer           # 额外压出 dist\LGHM-Setup.exe（需 Inno Setup 6）
.\build.ps1 -SelfTest            # 出包后立刻跑一次 --selftest（需管理员权限）
.\build.ps1 -Output release      # 刷新仓库里随包分发的那个产物
```

脚本做了什么：需要时下载官方 PawnIO 安装包并校验 SHA256 → `dotnet clean`（清单嵌在 apphost
里，不清缓存会沿用旧提权级别）→ `dotnet publish` 单文件 → 体积上限 24 MB（超了说明裁剪失效）→
确认发布目录没有散落的依赖文件 → grep 二进制确认 `requireAdministrator` 真的在里面 → 写 SHA256。

安装包由 `installer\LGHM.iss` 描述，加 `-Installer` 时调用 Inno Setup 的 `ISCC.exe`
编译（版本号、产物路径、图标全部由脚本传入，不手写第二份规则）。没装 Inno Setup 时这一步自动跳过，
不影响便携版出包；装它用 `winget install JRSoftware.InnoSetup`。

`PawnIO_setup.exe` 不进仓库（3 MB 的第三方签名安装包没有理由躺在源码树里），由脚本按需下载，
哈希写死在脚本里；离线构建时拷一份到 `src\LGHM\Resources\`，或加 `-SkipDriver` 出包
（此时程序会提示「驱动未安装」，需要用户自行装驱动）。

---

## 功能

### 界面

- **液态玻璃材质** —— 真正的逐像素透明（`UpdateLayeredWindow`），不是假透明。桌面内容由 DWM 在玻璃下方实时合成，而不是截图再模糊
- **多层级半透明** —— 玻璃主体 → 磨砂卡片 → 内容，三层叠加，顶部受光边缘 + 镜面描边 + 柔和投影
- **纯原生绘制** —— 全部由 GDI+ 绘制，无 WebView、无前端构建、无 GPU 常驻进程
- **DPI 自适应** —— 按显示器缩放比例渲染，125% / 150% 下依然清晰

### 监控

| 项目 | 数据来源 | 需要管理员 |
| --- | --- | :---: |
| CPU 占用 / 频率 | `GetSystemTimes` + `CallNtPowerInformation` | 否 |
| CPU 温度 / 功耗 / 风扇 | LibreHardwareMonitor（PawnIO → MSR / SuperIO） | **是** |
| GPU 占用 / 显存 / 温度 / 频率 / 功耗 / 风扇 | LibreHardwareMonitor（厂商驱动） | 部分 |
| 内存占用 | `GlobalMemoryStatusEx` | 否 |
| 磁盘空间 / 温度 | `DriveInfo` + LHM（NVMe SMART） | 否 |
| 网络速率 ↓↑ | `NetworkInterface` 统计差分 | 否 |
| Ping（223.5.5.5） | 每 5 秒异步 ICMP | 否 |
| 高占用进程 | `Process` 按名称聚合 | 否 |
| 硬件清单（主板 / 内存 / 显卡 / 显示器） | WMI + 注册表 + EDID | 否 |

> **关于内存温度**：需要内存条 SPD 芯片支持，多数消费级内存不暴露该传感器。
> 卡片会显示「无传感器」而不是 `--`，明确表达这是硬件限制。

### 交互

- **拖动** —— 按住面板空白处拖到桌面任意位置，拖动时不做重绘
- **悬停** —— 按钮高亮 + 文字提示（如「查看硬件详情」）
- **点击** —— 信息条展开硬件详情；右上角四个按钮（关闭 / 置顶 / 设置 / 进程）
- **进程管理** —— 单击选中一行，再按「结束」二次确认，避免误触杀掉正在用的程序
- **图表** —— CPU / GPU / 网络保留最近 60 个采样点，卡片内嵌迷你折线

### 托盘

| 操作 | 效果 |
| --- | --- |
| 左键单击 | 显示 / 隐藏面板 |
| 右键 | 菜单：显示面板、硬件信息、进程管理、设置、开机自启、置顶显示、检查更新、退出 |

托盘图标本身是一个圆环进度指示，可在设置里切换显示 CPU 负载 / CPU 温度 / GPU 负载。

> Windows 11 默认把新图标折叠进「^」。把它拖到任务栏即可常驻。

---

## 更新

**不用再退出程序、手动替换 exe。** 程序启动时向 GitHub 查询最新 Release，之后每 6 小时再查一次；
发现新版本会在托盘弹一次提示，设置页的「软件更新」一行也会变成可点的「更新」。

点「更新」后程序自己完成四步：

1. 下载官方 Release 附件 `LGHM.exe`
2. 用发布页公布的 SHA256 校验下载结果，不匹配就中止，绝不覆盖现有文件
3. 把当前 exe 改名为 `LGHM.exe.old`，新版本放到原位置 —— Windows 允许**重命名**
   正在运行的程序，只是不允许删除或覆盖它，所以这一步不需要重启电脑
4. 启动新版本并退出旧进程；新进程会等旧 PID 消失后才接管，不会撞上单实例锁

失败时不留半成品：目录不可写、文件被占用都会把旧版本原样放回，并在设置里写明原因。

命令行等价入口（便于批量部署或排错）：

```powershell
LGHM.exe --check-update report.txt   # 退出码 0 已是最新 / 10 有新版本 / 1 检查失败
LGHM.exe --update-now   report.txt   # 退出码 0 已更新并启动 / 1 未更新
```

两个前提：exe 所在目录可写（普通目录即可，程序本身以管理员运行），以及能访问 `api.github.com`。
检查走 GitHub 公开 API，匿名限每 IP 每小时 60 次，本程序 6 小时一次，离上限很远。
残留的 `LGHM.exe.old` 会在下一次启动时自动清理。

### 从 0.6.0 及更早版本升级

0.7.0 把项目名从 `LiquidGlassMon` 改成 **LGHM**，升级路径特意做成了无缝的：

- **安装包**沿用原来的 `AppId`，所以 0.6.0 会**原地升级**、沿用旧安装目录，不会在「设置 → 应用」
  里出现第二个条目；旧的开始菜单快捷方式会被替换掉，不会留下点不开的死链接
- **便携版**直接替换 exe 即可：首次启动会把 `%APPDATA%\LiquidGlassMon\settings.json`
  **复制**到 `%APPDATA%\LGHM\`（旧目录原样保留，不做删除），并把开机自启项指向新程序
- Release 页面同时提供 `LiquidGlassMon.exe` 作为**过渡别名**（与 `LGHM.exe` 内容完全一致），
  这样还停在 0.6.0 的机器也能自动更新过来。过渡别名会在后续版本移除

从 0.4.0 一路自动更新上来的用户，磁盘上的文件名可能仍是 `LiquidGlassMon.exe`（更新器只替换内容、
不改名），功能不受影响；想统一文件名的话，删掉它、装一次安装包即可。

---

## 权限说明（重要）

CPU 封装温度、主板温度、风扇转速来自 **MSR 寄存器**与 **SuperIO 芯片**，属于内核级访问，
普通权限只能拿到 `0x80070005 拒绝访问`。

因此程序**默认以管理员权限启动**（`app.manifest` 里 `requireAdministrator`），
UAC 只弹一次，之后温度、功耗、风扇全部可用：

| 权限 | 可读数据 |
| --- | --- |
| 管理员（默认） | 全部 |
| 普通用户 | 占用率、频率、显存、磁盘、网络、Ping、GPU 温度 |

没提权时不会崩，面板会把温度行写成「需管理员权限」，而不是只给一个看不懂的 `--`。

### 关于 PawnIO 驱动

读 MSR 与 SuperIO 需要一个内核驱动。本项目使用 **PawnIO**（签名驱动，`PawnIO.sys`），
它不在微软的「易受攻击的驱动程序阻止列表」里，因此在开启内核隔离 / 内存完整性的机器上也能加载。

- **驱动随程序一起分发，首次启动自动安装**：官方 `PawnIO_setup.exe`（未改动，哈希在构建时校验）
  以 `-install -silent` 静默嵌入在单文件里。首次运行时如果发现驱动缺失，程序会在打开传感器层之前
  自己装好，用户不需要额外下载或点击任何东西；装完即生效，极少数情况下需要重启（面板会写「重启后生效」）
- 安装包只在需要时解包到 `%TEMP%\LGHM\`，驱动本身装进系统的 DriverStore，
  在「应用和功能」里表现为正常的 `PawnIO` 条目，可随时卸载
- 不想让它自动安装，或要批量部署，用 `LGHM.exe --install-driver [报告路径]`
  单独执行；退出码 `0` 成功、`3010` 已装但需重启、`1` 失败
- 早于 v0.2.0 的版本内置的是 **WinRing0x64.sys**。它已被微软列入阻止列表，系统会弹
  「已阻止加载存在安全漏洞的驱动程序」，表现为系统日志 `R0… 服务启动失败：系统资源不足（1450）`，
  面板上 CPU 温度 / 风扇 / 主板温度全部显示「无传感器」，而 GPU 温度照常
- 可以用 `--selftest` 的 `pawnio` / `driver_bundle` / `driver` 三行确认驱动与内嵌安装包的状态

---

## 配置

设置页点面板齿轮图标或托盘右键菜单打开：

![设置](docs/settings_sheet.png?v=10)

| 项目 | 范围 | 说明 |
| --- | --- | --- |
| 外观主题 | 亮色 / 暗色 | 默认亮色，点选即时生效，已打开的窗口同步重绘 |
| 玻璃不透明度 | 40 % – 100 % | 越低越透 |
| 采样间隔 | 0.5 – 5.0 秒 | 采样周期，间隔越大空闲 CPU 越低 |
| 开机自动启动 | 开 / 关 | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` |
| 托盘显示 | CPU 负载 / CPU 温度 / GPU 负载 | 托盘圆环显示哪个指标 |
| 软件更新 | 检查 / 更新 | 当前版本、「检查更新」与一键升级，见 [更新](#更新) |

配置保存在 `%APPDATA%\LGHM\settings.json`，可手动编辑，删除即恢复默认。

---

## 技术要点

**为什么用分层窗口而不是截图模糊？**
`UpdateLayeredWindow` 保留 alpha 通道，桌面内容由 DWM 在玻璃下方实时合成。
抓屏 → 高斯模糊的做法会拍到面板自身，背景变成面板的模糊倒影。

**为什么玻璃的高光要写进渐变端点色？**
GDI+ 在 gamma 空间混色：一层 26/255 的白在深色底上会变成约 `#636466` 的灰雾，
整块面板立刻"发奶"。所以顶部受光是用 `LinearGradientBrush` 的端点色实现的，
不是叠一层半透明白 —— 后者还会被抖动成横向色带。

**为什么不用 WebView / Direct2D？**
这个面板一帧只有几百个图元，GDI+ 足够；换成 WebView 会带来常驻进程与上百 MB 内存，
与"轻量托盘常驻"的目标相反。

**为什么发布必须 `PublishTrimmed` + `BuiltInComInteropSupport`？**
裁剪会把 System.Management 的内置 COM 支持裁掉，运行时抛
`NotSupportedException: Built-in COM has been disabled via a feature switch`，
WMI 硬件清单整块失效。清单里同时用 `TrimmerRootAssembly` 钉住 `System.Management`。

**为什么换清单后必须 Clean？**
`requireAdministrator` 是嵌在 apphost（exe 壳）里的，`dotnet publish` 会复用 `obj/` 里
缓存的 apphost。只改清单不 Clean，权限等级会被静默忽略 —— 表现为"改了管理员启动，
温度还是 `--`"。`build.ps1` 因此强制 Clean，并直接 grep 二进制里的 `level=` 做校验。

**为什么显存不能读 `AdapterRAM`？**
WMI 的 `AdapterRAM` 是 `uint32`，8 GB 显卡会回绕成 4 GB。改读
`HardwareInformation.qwMemorySize`（`uint64`），并与 LHM 的实时显存总量交叉校验。

**为什么显示器名要解析 EDID？**
`EnumDisplayDevices` 返回的是历史设备列表，会混进已拔掉的显示器。
现在只枚举当前适配器，再用 EDID 的 `0xFC` 描述符取真实型号（如 `N50PRO IV`）。

---

## 已知限制

- **空闲 CPU 约 1–2.5 %**：每帧都要重新光栅化整块图层，采样间隔调到 3–5 秒可明显下降
- **内存温度**需要内存条 SPD 传感器支持，多数消费级内存没有
- **显卡温度 / 功耗**依赖厂商驱动，虚拟机 / 远程桌面下可能读不到
- 天气功能尚未实现

---

## 开发与贡献

```powershell
dotnet build src\LGHM -c Release          # 编译
dotnet publish src\LGHM -c Release -r win-x64 -o dist
.\dist\LGHM.exe --selftest out.txt        # 打印权限 / 传感器 / 清单，便于排查
.\dist\LGHM.exe --render panel.png panel  # 直接把某一页渲染成 PNG，便于比对 UI
```

`--selftest` 与 `--render` 是为了在没有 UI 自动化的环境下验证改动而留的调试入口，
不参与正常启动流程。`--render` 会先跑三轮采样，否则 CPU 占用、网速这些差分指标会是 0。

贡献流程、提交规范与**文档同步要求**见 [CONTRIBUTING.md](docs/CONTRIBUTING.md)；
版本升位判定标准见 [VERSIONING.md](docs/VERSIONING.md)。

---

## 项目结构

```
├── build.ps1                     一键构建（取驱动 → Clean → publish → 清单与体积校验 → SHA256 → 可选安装包）
├── THIRD-PARTY-NOTICES.md        内嵌第三方组件的许可证与义务
├── installer/
│   ├── LGHM.iss                  Inno Setup 安装脚本（目录页、快捷方式、卸载项）
│   └── ChineseSimplified.isl     安装向导的简体中文文案（Inno Setup 官方语言文件）
├── src/LGHM/
│   ├── LGHM.csproj               net8.0-windows，单文件裁剪发布参数
│   ├── app.manifest              requireAdministrator / per-monitor v2 DPI
│   ├── Program.cs                单实例、消息循环、--selftest / --render / --make-icon / --install-driver / --update-now
│   ├── PawnIoInstaller.cs        内嵌的 PawnIO 安装包解包与静默安装
│   ├── Updater.cs                GitHub 版本检查、下载校验、就地替换与重启交接
│   ├── App.cs                    托盘宿主、面板与弹层编排、采样调度
│   ├── Native.cs                 全部 P/Invoke 与结构体
│   ├── GlassWindow.cs            逐像素 alpha 分层窗口 + 脏区上传
│   ├── Glass.cs                  玻璃材质、卡片、圆环、迷你折线等绘制基元
│   ├── Theme.cs                  配色、字号、间距、单位换算
│   ├── Brand.cs                  LGHM 徽标、字标与应用图标（矢量绘制，图标由 --make-icon 导出）
│   ├── PanelView.cs              主面板布局、命中测试、提示文案
│   ├── Sheets.cs                 硬件详情 / 进程管理 / 设置三个弹层
│   ├── Sampler.cs                采样线程：CPU、内存、磁盘、网络、Ping、进程
│   ├── LhmReader.cs              LibreHardwareMonitor 封装（温度 / 风扇 / 功耗）
│   ├── Inventory.cs              WMI + 注册表 + EDID 硬件清单
│   ├── Snapshot.cs               一次采样的不可变快照
│   ├── TrayIcon.cs               托盘图标与原生右键菜单
│   └── AppSettings.cs            %APPDATA% 配置与开机自启
└── docs/                         文档与截图
```

---

## 许可

本项目代码采用 **[MIT License](LICENSE)**，全文仅保留标准 MIT 正文，便于 GitHub 正确识别。

发布产物内嵌的第三方组件及其许可证义务，见 **[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)**：

| 组件 | 许可证 |
| --- | --- |
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 | MPL-2.0（文件级 copyleft，未修改） |
| [.NET 8 runtime](https://github.com/dotnet/runtime)、System.Drawing.Common | MIT |
| [HidSharp](http://www.zer7.com/software/hidsharp) 2.1.0 | 见包内 LICENSE |
| [PawnIO](https://github.com/namazso/PawnIO) 驱动 / 安装包 | GPL-2.0 + IOCTL 链接例外（仅通过 IOCTL 调用，不链接） |
