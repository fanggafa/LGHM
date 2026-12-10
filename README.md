# Liquid Glass 硬件监控

Windows 系统托盘常驻的硬件监控面板，**iOS 26 液态玻璃**风格，C# / .NET 8 实现。

无边框、逐像素透明、真实玻璃质感；CPU / GPU / 内存 / 磁盘 / 网络 / Ping / 温度 / 风扇一目了然。

[![Release](https://img.shields.io/github/v/release/fanggafa/hwmon-glass)](https://github.com/fanggafa/hwmon-glass/releases/latest)
[![License](https://img.shields.io/github/license/fanggafa/hwmon-glass)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)](https://github.com/fanggafa/hwmon-glass)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/)

![面板](docs/panel.png)

---

## 目录

- [快速开始](#快速开始)
- [功能](#功能)
- [权限说明](#权限说明重要)
- [为什么是 C#](#为什么是-c)
- [旧版迁移对照](#旧版迁移对照)
- [配置](#配置)
- [技术要点](#技术要点)
- [已知限制](#已知限制)
- [开发与贡献](#开发与贡献)
- [项目结构](#项目结构)
- [许可](#许可)

---

## 快速开始

### 方式一：下载即用（推荐）

从 [Releases](https://github.com/fanggafa/hwmon-glass/releases/latest) 下载 **`LiquidGlassMon.exe`**（15.9MB），双击运行。

**无需安装 .NET 运行时，无需 Python，无需手动装驱动。** 单文件自包含，首次启动弹一次 UAC 授权。

仓库里的 [`release/LiquidGlassMon.exe`](release/LiquidGlassMon.exe) 就是同一个产物，
不想走 Releases 页面可以直接取。

### 方式二：从源码构建

**环境要求**：Windows 10/11 x64 + [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
git clone https://github.com/fanggafa/hwmon-glass.git
cd hwmon-glass\src\LiquidGlassMon

dotnet publish -c Release -r win-x64 -o ..\..\dist
# 产物：dist\LiquidGlassMon.exe
```

仓库根目录的 `build.ps1` 封装了同样的流程（含清理与体积校验）：

```powershell
.\build.ps1
```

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
| CPU 温度 / 功耗 / 风扇 | LibreHardwareMonitor（MSR / SuperIO） | **是** |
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
| 右键 | 菜单：显示面板、硬件信息、进程管理、设置、开机自启、置顶显示、退出 |

托盘图标本身是一个圆环进度指示，可在设置里切换显示 CPU 负载 / CPU 温度 / GPU 负载。

> Windows 11 默认把新图标折叠进「^」。把它拖到任务栏即可常驻。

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

LibreHardwareMonitor 自带的内核驱动会在首次读取时按需装载，**不需要单独安装 PawnIO**
（旧 Python 版必须装，这是本次重写砍掉的一整块安装流程）。

---

## 为什么是 C#

同样是这个面板，旧版是 Python + PyInstaller + pythonnet + Pillow，新版是 C# + .NET 8 + GDI+。
在两台同一台机器上实测（各跑 3 次取中位数）：

| 指标 | Python 版 | C# 版 | 结论 |
| --- | --- | --- | --- |
| 冷启动到面板可见 | 6.47 s | **0.22 s** | 快约 **29 倍** |
| 单文件体积 | 17.47 MB | **15.9 MB** | 略小，且不再需要解释器 |
| 峰值工作集 | 91.7 MB | 78–86 MB | 更省 |
| 私有内存 | 61.7 MB | 36–44 MB | 约省 1/3 |
| 空闲 CPU（1 s 采样） | 0.47 % | 1.25–2.5 % | **略差**，见下 |

结论很直接：**这类"托盘常驻 + 轻量实时绘制"的 Windows 桌面小程序，C# 是更合适的语言。**

理由是四条，按重要性排：

1. **启动速度**。Python 版 6.5 秒里有 4 秒多在 import 和 pythonnet 的 CLR 初始化。托盘常驻程序
   会随开机启动、会被反复点开，6 秒的空白等待是致命的体验问题。C# 是原生编译产物，没有解释器冷启动。
2. **部署形态**。Python 版无论怎么裁，都要把解释器、`pythonnet`、`System.Drawing`、
   `LibreHardwareMonitorLib` 一起打包，还得处理"解释器版本 / Pillow 版本 / 驱动"三处不一致。
   C# 单文件 15.9 MB 就是一个 exe，双击即跑。
3. **Windows 集成**。托盘、分层窗口、DPI、UAC 清单、开机自启都是 Win32 原生能力。
   Python 要靠 `pywin32` + ctypes 绕一层，这次重写把这些直接变成 P/Invoke 声明，行为可预期。
4. **传感器与硬件信息**。LibreHardwareMonitor 本身就是 .NET 库，WMI 也是 .NET 一等公民。
   Python 版必须用 pythonnet 在进程内起一个 CLR，既慢又容易在裁剪后炸（`Mutex` 构造失败、
   程序集加载被拒等）。

**代价也要说清楚**：C# 版空闲 CPU 实测比 Python 版高（1.25–2.5 % vs 0.47 %）。
原因是 GDI+ 每帧都要重新光栅化整块图层再 `UpdateLayeredWindow` 提交，而 Pillow 版复用了更多缓存。
这一项目前用"面板隐藏时不重绘 / 采样间隔可调到 5 秒"来缓解，但确实还没做到 Python 版的水平。
如果一个 1 % 的空闲 CPU 都不能接受，那 Python 版反而更好。

候选方案里另外两个被排除的：

- **Rust / C++ 直写 Win32 + Direct2D**：启动和体积最优，但硬件传感器生态几乎为零，
  MSR / SuperIO / NVMe SMART 全要自己写，开发与维护成本是 C# 的数倍。
- **Electron / Tauri**：玻璃效果容易做，但一个 WebView 常驻就吃掉 100 MB 以上内存，
  与"轻量托盘常驻"的目标相反。

---

## 旧版迁移对照

Python 版的代码没有一行被直接复用（语言不同），但**设计规范全部继承**：配色、圆角、间距、
信息层级、托盘交互、配置项语义。按模块看：

| 旧版（Python） | 新版（C#） | 处理 |
| --- | --- | --- |
| `hwmon/window.py` 分层窗口封装 | `GlassWindow.cs` | 重写，逐像素 alpha + 脏区上传 |
| `hwmon/render.py` Pillow 绘制基元 | `Glass.cs` + `Theme.cs` | 重写为 GDI+，保留同名语义 |
| `hwmon/panel.py` 面板布局 | `PanelView.cs` | 重写，量测 / 绘制两遍共用一套坐标 |
| `hwmon/sampler.py` psutil + PDH | `Sampler.cs` | 替换为 Win32 计数器，去掉 psutil |
| `hwmon/lhm.py` pythonnet 桥 | `LhmReader.cs` | 替换为 NuGet 原生库，删掉 CLR 桥 |
| `hwmon/hardware.py` WMI 清单 | `Inventory.cs` | 重写，补 EDID 显示器名、显存 `qwMemorySize` |
| `hwmon/driver.py` PawnIO 检测安装 | — | **删除**，驱动由 LHM 自带、随提权装载 |
| `hwmon/setup_sheet.py` 驱动引导窗 | — | **删除**，不再需要安装向导 |
| `hwmon/elevate.py` 运行期提权重启 | `app.manifest` | 简化，声明式 `requireAdministrator` |
| `hwmon/single.py` 单实例锁 | `Program.cs` | 保留思路（命名 Mutex） |
| `hwmon/settings.py` 配置持久化 | `AppSettings.cs` | 重写，改存 `%APPDATA%`（旧版写程序目录，装在 Program Files 会失败） |
| `hwmon/tray.py` 托盘与菜单 | `TrayIcon.cs` | 重写，原生 `Shell_NotifyIcon` + `TrackPopupMenu` |
| `hwmon/details.py` / `settings_sheet.py` | `Sheets.cs` | 合并为一个 Sheet 基类，三个页面共用测高与命中测试 |
| `build_release.py` / `fetch_deps.py` | `build.ps1` + NuGet | 删除，依赖由包管理器解析 |
| `LiquidGlassMon.spec` (PyInstaller) | `LiquidGlassMon.csproj` | 替换为 MSBuild 发布参数 |

**彻底消失的复杂度**：驱动安装向导、`Assembly.Load(bytes)` 绕过程序集来源检查、
`sys.path` 处理、`pythonnet` CLR 生命周期、PyInstaller `hiddenimports` 清单、
以及 `except: pass` 造成的静默失败（旧版面板起不来时没有任何输出，排查全靠猜）。

---

## 配置

设置页点面板齿轮图标或托盘右键菜单打开：

![设置](docs/settings_sheet.png)

| 项目 | 范围 | 说明 |
| --- | --- | --- |
| 玻璃不透明度 | 40 % – 100 % | 越低越透 |
| 采样间隔 | 0.5 – 5.0 秒 | 采样周期，间隔越大空闲 CPU 越低 |
| 开机自动启动 | 开 / 关 | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` |
| 托盘显示 | CPU 负载 / CPU 温度 / GPU 负载 | 托盘圆环显示哪个指标 |

配置保存在 `%APPDATA%\LiquidGlassMon\settings.json`，可手动编辑，删除即恢复默认。

---

## 技术要点

**为什么分层窗口不需要截图？**
`UpdateLayeredWindow` 保留 alpha 通道，桌面内容由 DWM 在玻璃下方实时合成。
早期版本尝试"抓屏 → 高斯模糊"，但抓屏会拍到面板自身，背景变成面板的模糊倒影。

**为什么 GDI+ 的玻璃必须把高光写进渐变端点色？**
GDI+ 在 gamma 空间混色：一层 26/255 的白在深色底上会变成约 `#636466` 的灰雾，
整块面板立刻"发奶"。所以顶部受光是用 `LinearGradientBrush` 的端点色实现的，
不是叠一层半透明白 —— 后者还会被抖动成横向色带。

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

- **空闲 CPU 略高于 Python 版**：1.25–2.5 % vs 0.47 %，原因是每帧整层重光栅化。
  将采样间隔调到 3–5 秒可明显下降
- **内存温度**需要内存条 SPD 传感器支持，多数消费级内存没有
- **显卡温度 / 功耗**依赖厂商驱动，虚拟机 / 远程桌面下可能读不到
- 天气功能尚未实现

---

## 开发与贡献

```powershell
dotnet build src\LiquidGlassMon -c Release          # 编译
dotnet publish src\LiquidGlassMon -c Release -r win-x64 -o dist
.\dist\LiquidGlassMon.exe --selftest out.txt        # 打印权限 / 传感器 / 清单，便于排查
.\dist\LiquidGlassMon.exe --render panel.png panel  # 直接把某一页渲染成 PNG，便于比对 UI
```

`--selftest` 与 `--render` 是为了在没有 UI 自动化的环境下验证改动而留的调试入口，
不参与正常启动流程。

贡献流程、提交规范与**文档同步要求**见 [CONTRIBUTING.md](docs/CONTRIBUTING.md)；
版本升位判定标准见 [VERSIONING.md](docs/VERSIONING.md)。

---

## 项目结构

```
├── build.ps1                     一键构建（Clean → publish → 体积校验）
├── src/LiquidGlassMon/
│   ├── LiquidGlassMon.csproj     net8.0-windows，单文件裁剪发布参数
│   ├── app.manifest              requireAdministrator / per-monitor v2 DPI
│   ├── Program.cs                单实例锁、消息循环、--selftest / --render
│   ├── App.cs                    托盘宿主、面板与弹层编排、采样调度
│   ├── Native.cs                 全部 P/Invoke 与结构体
│   ├── GlassWindow.cs            逐像素 alpha 分层窗口 + 脏区上传
│   ├── Glass.cs                  玻璃材质、卡片、圆环、迷你折线等绘制基元
│   ├── Theme.cs                  配色、字号、间距、单位换算
│   ├── PanelView.cs              主面板布局、命中测试、提示文案
│   ├── Sheets.cs                 硬件详情 / 进程管理 / 设置三个弹层
│   ├── Sampler.cs                采样线程：CPU、内存、磁盘、网络、Ping、进程
│   ├── LhmReader.cs              LibreHardwareMonitor 封装（温度 / 风扇 / 功耗）
│   ├── Inventory.cs              WMI + 注册表 + EDID 硬件清单
│   ├── Snapshot.cs               一次采样的不可变快照
│   ├── TrayIcon.cs               托盘图标与原生右键菜单
│   └── AppSettings.cs            %APPDATA% 配置与开机自启
├── release/                      随仓库分发的构建产物
└── docs/                         文档与截图
```

---

## 许可

本项目代码采用 **MIT License**。

依赖的 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
采用 **MPL-2.0**，经 NuGet 引入并在发布产物中以其原始二进制形式分发。
