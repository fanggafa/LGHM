# Changelog

本项目的所有重要变更都会记录在此文件。

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，
版本号遵循 [语义化版本](https://semver.org/lang/zh-CN/)。

**具体的升位判定标准见 [VERSIONING.md](VERSIONING.md)**：只有修 bug 升第三位，
新增功能升第二位，不兼容变更升第一位，纯文档不升版。

## [2.0.0] - 2026-12-11

**用 C# / .NET 8 整体重写，替换 Python + PyInstaller 实现。**

不兼容变更：不再需要 Python 与 PawnIO 驱动安装向导，配置位置从程序目录迁到
`%APPDATA%`，启动即请求管理员权限。

### 变更

- **冷启动 6.47 s → 0.22 s**（约 29 倍）：Python 版的时间几乎都耗在 import 与
  pythonnet 的 CLR 初始化上，C# 版直接是原生编译产物
- **单文件 17.47 MB → 15.91 MB**：不再打包解释器、`pythonnet` 与 Pillow
- **私有内存 61.7 MB → 36–44 MB**，峰值工作集 91.7 MB → 78–86 MB
- 分层窗口、玻璃材质、卡片、圆环、图表全部改为 GDI+ 原生绘制，去掉 Pillow 依赖
- 传感器改由 `LibreHardwareMonitorLib` 0.9.4（NuGet 原生 net8.0 构建）直接引用，
  删掉 `pythonnet` 桥与 `Assembly.Load(bytes)` 绕过程序集来源检查的逻辑
- 采样改为 Win32 计数器（`GetSystemTimes` / `GlobalMemoryStatusEx` /
  `NetworkInterface`），去掉 `psutil` 与 PDH 封装

### 新增

- **Ping 实时延迟**（223.5.5.5，每 5 秒异步 ICMP）
- **CPU / GPU / 网络迷你折线图**，保留最近 60 个采样点
- **进程管理弹层**：固定 18 行、表头可排序、单击选中再按「结束」二次确认
- **硬件详情弹层补充**：EDID 解析真实显示器型号、显存改读 `qwMemorySize`
  （`AdapterRAM` 是 `uint32`，8 GB 卡会回绕成 4 GB）、Win11 正确识别（build ≥ 22000）
- `--selftest`（打印权限 / 传感器 / 硬件清单）与 `--render`（把任一页面渲染成 PNG）
  两个调试入口，便于无 UI 自动化的环境下排查

### 移除

- `PawnIO` 检测与安装向导（`driver.py`、`setup_sheet.py`、`fetch_deps.py`）：
  驱动由 LibreHardwareMonitor 自带，随提权自动装载
- 运行期「以管理员重启」（`elevate.py`）：改为清单声明 `requireAdministrator`
- 硬件健康评分：主观指标，无法解释扣分依据

### 修复

- **改了清单却不生效**：`requireAdministrator` 嵌在 apphost 里，`dotnet publish`
  复用 `obj/` 缓存的 apphost，导致"改成管理员启动后温度仍为 `--`"。
  `build.ps1` 现在强制 Clean 并直接校验二进制中的 `level=`
- **面板比窗口高**：量测与绘制两遍拿到的进程数不同（0 vs 5），内容顶出窗口、
  压住任务栏。现在固定预留 5 行
- **玻璃发白、文字发糊**：GDI+ 按 gamma 空间混色，低 alpha 白色覆盖层在深色底上
  变成 `#636466` 的灰雾。改为把受光写进渐变端点色，不再叠半透明白

### 文档

- `README.md` 按 C# 版重写：构建方式、监控数据来源、权限说明、语言选型依据、
  旧版模块迁移对照表、技术要点
- `CONTRIBUTING.md` / `VERSIONING.md` 改为 .NET 工具链与 csproj 版本号
- 更新 `docs/panel.png`、`docs/details.png`、`docs/processes.png`、
  `docs/settings_sheet.png`，删除已不存在的驱动安装向导截图


## [1.1.3] - 2026-11-18

### 修复

- **CI 构建的产物比本地大 5MB** —— CI 的 `pip install -r requirements.txt`
  装到了最新的 Pillow 12.3，它比 11.2 多带若干编译插件，PyInstaller 会全部打进 exe。
  现在把 `Pillow` 锁定为 `==11.2.1`，两边体积对齐到 **17.47MB**

### 文档

- `requirements.txt` 注释说明为什么 Pillow 需要精确锁版本
- `setup.py` 改为按 `requirements.txt` 安装，避免绕过版本锁

## [1.1.2] - 2026-11-18

### 修复

- **单文件从 32.4MB 降到 17.5MB** —— v1.1.1 只修了 spec 里的重复收录，
  体积没降下来。真正原因是 `requirements.txt` 列着 `numpy` / `requests`，
  但代码从未导入它们；CI 安装后 PyInstaller 把整个 numpy 运行时打进了 exe。
  现在移除这两个无用依赖，并在 spec 的 `excludes` 里显式排除。
  比 v1.0.0 的 27.25MB 还小 10MB

### 文档

- 同步更新 `README.md`、`RELEASE_NOTES.md` 中的体积数字

## [1.1.1] - 2026-11-18

### 修复

- **可执行文件体积翻倍** —— `LiquidGlassMon.spec` 里 `lib/` 目录同时作为
  `binaries` 和 `datas` 收录，导致 17 个传感器 DLL 被打包两次。
  单文件从 32.4MB 回到 27.3MB

### 文档

- **文档目录整理**：除 `README.md` 外，其余文档统一迁入 `docs/`，
  README 增加目录导航与文档索引表
- 新增 `docs/VERSIONING.md`：明确语义化版本的升位判定标准与发版流程
- `CONTRIBUTING.md` 增加「文档同步（强制）」一节，规定改动类型与必更文档的对应关系
- PR 模板加入文档同步检查项
- `release.yml` 的 `body_path` 跟进为 `docs/RELEASE_NOTES.md`

## [1.1.0] - 2026-11-18

### 新增

- **设置窗口** —— 玻璃风格的设置面板，点击齿轮图标或托盘菜单打开
  - 面板透明度滑块（40% 至 100%，实时预览）
  - 刷新间隔步进（0.5 至 5.0 秒）
  - 开机自动启动开关（写入 `HKCU\...\Run`）
- **配置持久化** —— `settings.json` 保存在程序同目录，重启后生效
- **单实例保护** —— 防止提权重启产生两个进程、两个托盘图标

### 修复

- **托盘图标点击无响应** —— `left_click` 参数被误写成 `None`，导致左键点击没有任何反应
- **托盘图标启动方式** —— 改用独立线程 `run()`，不再依赖本进程没有的消息泵
- **托盘菜单回调** —— 显示面板、设置、详情、退出全部接通，图标切换会写入配置

### 变更

- 托盘图标方案由 `run_detached()` 改为线程内 `run()`

## [1.0.1] - 2026-11-18

### 修复

- **驱动引导路径崩溃** —— `app.py` 使用 `os` 但未导入，首次运行引导装驱动时会抛 `NameError`

### 工程

- 新增 GitHub Actions 流水线：
  - `ci.yml` —— PR 时跑 pytest（3.10/3.12）、ruff、模块导入与传感器桥接验证
  - `release.yml` —— main 上版本号变化时自动打包并发布 Release
- `main` 分支启用保护：必须走 PR，`test` / `lint` / `sanity` 全绿方可合并
- 新增 9 个单元测试（格式化、评分、硬件命名、命中测试、几何缩放）
- 新增 PR 模板与 `CONTRIBUTING.md`

## [1.0.0] - 2026-11-17

首个可用版本。

### 新增

- **液态玻璃面板** —— 分层窗口 + 逐像素透明，桌面内容实时透过玻璃显示
- **硬件监控**
  - CPU：占用率、频率、线程数、温度（Package）
  - GPU：占用率、显存、核心温度、热点温度
  - 主板：型号、SuperIO 温度
  - 内存：占用率、已用/总量
  - 存储：可用空间、已用比例、NVMe 温度
  - 网络：上下行速率、适配器名称
  - 高占用进程：按内存排序前 5，含 CPU 占比
- **健康评分** —— 综合负载、温度、磁盘余量，各维度超阈值才扣分
- **数据采集**
  - psutil：占用率、进程、磁盘、电池
  - PDH 性能计数器：CPU 频率、GPU 负载/显存、网络速率
  - LibreHardwareMonitor（pythonnet）：各类温度传感器
- **交互**
  - 拖动窗口到任意位置
  - 按钮悬停高亮 + 文字提示
  - 信息条点击展开硬件详情
  - 最小化 / 设置 / 固定 / 关闭
- **权限处理** —— 自动 UAC 提权，拒绝后降级运行
- **工程**
  - `setup.py` 一键安装
  - `fetch_deps.py` 按需下载传感器运行时（不入库）
  - 完整中文文档

### 已知问题

- 托盘图标已实现但未接入主循环
- 天气功能未实现
- 内存温度依赖硬件 SPD 传感器支持，多数消费级内存无此传感器

### 技术说明

- 温度读取需要 PawnIO 驱动 + 管理员权限；普通权限下 CPU / 主板温度显示为 `--`
- 从网络下载的 .NET 程序集需用 `Assembly.Load(bytes)` 加载，路径加载会被安全策略拒绝
