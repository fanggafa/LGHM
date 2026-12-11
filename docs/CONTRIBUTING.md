# 贡献指南

## 分支模型

```
main        受保护，只能通过 PR 合入
  └── feat/xxx    新功能
  └── fix/xxx     修复
  └── docs/xxx    文档
```

`main` 受分支保护规则约束：

- 必须通过 Pull Request 合入，不能直接 push
- CI 的 `lint`、`sanity`、`test` 三项检查必须全部通过（分支保护规则按这三项配置）
- 分支需与 main 保持同步

## 开发流程

**环境要求**：Windows 10/11 x64 + [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```powershell
# 1. 从最新 main 开分支
git checkout main
git pull
git checkout -b feat/my-feature

# 2. 开发并本地验证
dotnet build src\LiquidGlassMon -c Release
.\build.ps1 -SelfTest           # 出单文件，并立刻用 --selftest 验证（需管理员）

# 3. 提交
git add -A
git commit -m "feat: 简述改动"

# 4. 推送并开 PR
git push -u origin feat/my-feature
```

然后在 GitHub 上开 Pull Request，等待 CI 通过。CI 共七个任务：

| 任务 | 内容 |
| --- | --- |
| `lint` | `dotnet format whitespace --verify-no-changes`，空白格式必须干净 |
| `sanity` | 清单是否为 `requireAdministrator`、csproj 版本号是否三段式、仓库里有没有误提交的驱动/构建产物、有没有残留旧仓库名 |
| `test` | Release 构建后真正运行一次 `--selftest`，确认裁剪后的单文件能启动、内嵌安装包确实在产物里 |
| `driver` | 在干净 runner 上真正跑一次 `--install-driver`，验证静默安装可用（会装上内核驱动，因此**不是**必需检查） |
| `build` | `-warnaserror` 构建，并校验 exe 内嵌的清单 |
| `package` | 发布单文件，体积上限 24 MB，输出 SHA256 并上传产物 |
| `installer` | 编译 Inno Setup 安装包，再静默装进**带空格的目录**、校验快捷方式与卸载项、静默卸载并确认目录清空 |

## 本地验证

窗口、分层绘制、传感器都依赖真实 Windows 环境，没有单元测试可以替代。
程序内置两个调试入口：

```powershell
# 打印权限、传感器读数、硬件清单；用来确认"温度是不是读到了"
.\dist\LiquidGlassMon.exe --selftest out.txt

# 把指定页面直接渲染成 PNG，不用开窗口截图
.\dist\LiquidGlassMon.exe --render panel.png panel        # 也可以是 details / processes / settings
```

截图时加 `LGM_ELEVATED=1`：`--render` 一般跑在非提权环境里，面板会把温度行画成
「需管理员权限」并多出一条橙色提示——那是权限状态，不是布局，文档截图不该带它。
这个变量只影响权限显示，传感器读数仍是真实采样结果。

`--render` 输出的是带 alpha 的帧，检查观感时请先合成到深色背景上，
否则透明区域会被看图工具显示成白色，误判成"玻璃发白"。

**打包不要手敲 `dotnet publish`**：`build.ps1` 是打包规则的唯一实现（取驱动 → Clean → publish →
体积上限 → 散落文件检查 → 清单校验 → SHA256），CI 的 `package` 任务和 Release 工作流都直接
调用它。绕开脚本手工发布的产物，最容易漏掉第一次 Clean 后的清单校验。

**提权相关改动的验证方式**：`requireAdministrator` 是嵌在 apphost 里的，
改完 `app.manifest` 必须 `.\build.ps1`（内含 `dotnet clean`），再确认
`--selftest` 里应看到 `admin=True`、`pawnio=True`，且温度不是 `--`。
两个容易误判的点：

- **运行 `--selftest` 前先退出正在跑的面板**。SuperIO 芯片（风扇、主板温度）同一时刻只能被
  一个进程访问，两个进程同时开着会出现 `cpu_fan --`、`board_temp --`，看起来像驱动坏了，
  其实只是争用
- 只 `dotnet publish` 会复用 `obj/` 缓存的旧 apphost，权限等级被静默忽略，务必先 `dotnet clean`

PawnIO 驱动不在阻止列表里，但机器上如果没装（`pawnio : False`、`driver_bundle : True` 则是装的过程
出了问题），温度会全部为空。正常路径下程序会自己装：`build.ps1` 把官方安装包嵌进产物，首次启动
静默执行。要单独复现安装过程用 `LiquidGlassMon.exe --install-driver 报告.txt`。

`PawnIO_setup.exe` **不进仓库**，由 `build.ps1` 按需下载并按写死的 SHA256 校验，缓存在
`src\LiquidGlassMon\Resources\`（已 gitignore）。离线开发时把安装包拷到该目录即可复现；
`-SkipDriver` 可以出不含安装包的包，但此时程序只会提示「驱动未安装」。

**自动更新相关的改动**：`Updater` 的完整链路（下载 → 校验 → 就地替换 → 重启交接）可以先在命令行里
跑通，不必等一个真实版本发布：

```powershell
.\LiquidGlassMon.exe --check-update 报告.txt   # 0 已是最新 / 10 有新版本 / 1 失败
.\LiquidGlassMon.exe --update-now    报告.txt  # 0 已更新并启动 / 1 未更新
```

要验证「有更新」这一支，把本地版本临时降下来即可：`dotnet publish -p:Version=0.3.0 ...`。
注意 `--update-now` 会真的替换掉它自己那份 exe（并留下 `.old`），所以请先拷一份到临时目录再试。
设置页的各种状态可以用渲染开关预览，不需要造假数据：

```powershell
$env:LGM_UPDATE_STATE = "available"; $env:LGM_UPDATE_LATEST = "v0.4.1"
.\LiquidGlassMon.exe --render settings.png settings
$env:LGM_UPDATE_STATE = "downloading"; $env:LGM_UPDATE_PROGRESS = "62"
.\LiquidGlassMon.exe --render settings.png settings
```

替换之所以能在程序运行时完成，是因为 Windows 允许重命名正在运行的 exe（`FILE_SHARE_DELETE`），
只禁止删除或覆盖它。改动这段逻辑时别换成「先删后拷」，那样在运行中就一定会失败。

## 安装包

安装包由 `installer\LiquidGlassMon.iss` 描述，**不要手写第二套打包规则**：版本号、产物路径、
图标都由 `build.ps1` 通过 `/D` 传进去，CI 与 Release 走的是同一条路径。

```powershell
winget install JRSoftware.InnoSetup       # 只需要 ISCC.exe，IDE 用不上
.\build.ps1 -Installer                    # -> dist\LiquidGlassMon-Setup.exe
.\build.ps1 -Installer -Iscc "D:\Tools\Inno Setup 6\ISCC.exe"   # 非默认安装位置
```

验证（**必须用提权的终端**，正式包要求管理员权限，会弹 UAC）：

```powershell
$dir = "$env:TEMP\LG Test Dir"     # 带空格，顺带验证引号处理
Start-Process .\dist\LiquidGlassMon-Setup.exe -Wait -ArgumentList `
  "/VERYSILENT","/SUPPRESSMSGBOXES","/NORESTART","/DIR=`"$dir`""
Test-Path "$dir\unins000.exe"       # True
Start-Process "$dir\unins000.exe" -Wait -ArgumentList "/VERYSILENT","/SUPPRESSMSGBOXES"
Test-Path $dir                      # False
```

几个容易踩的点：

- 运行中的 exe 不能被删除，所以脚本在 `PrepareToInstall` 里先 `taskkill` 掉旧实例；
  去掉这段，覆盖安装会在最后一步报「文件正在使用」
- 安装包按机器级写入（`PrivilegesRequired=admin`），卸载项落在 `HKLM`；用 `PrivilegesRequired=lowest`
  编出来的测试包会写 `HKCU`，验证卸载项时别找错位置
- `/DIR` 与目录页写的是同一个值，路径里有空格时如果不加引号，Inno 会把后半截当成另一个参数

## 应用图标

`src\LiquidGlassMon\Resources\lghm.ico` 是**生成物**，不要用外部工具改：

```powershell
.\dist\LiquidGlassMon.exe --make-icon src\LiquidGlassMon\Resources\lghm.ico
```

它调用的就是面板左上角那个 `Brand.Mark()`，一次画出 16 到 256 共九个尺寸，所以 Explorer、
快捷方式、安装向导和面板里看到的是同一份绘制。改完 `Mark()`（配色、圆角、字母排布）要重新生成并
提交，否则图标会和界面不一致。32 px 以下会自动省略字母，那是刻意的：四个字母在那个尺寸只会糊。

## 提交信息

采用 [Conventional Commits](https://www.conventionalcommits.org/)：

| 前缀 | 用途 |
| --- | --- |
| `feat:` | 新功能 |
| `fix:` | 修复 |
| `docs:` | 文档 |
| `refactor:` | 重构 |
| `perf:` | 性能 |
| `test:` | 测试 |
| `chore:` | 构建 / 工具 |

## 文档同步（强制）

**需求变更完成后，必须把关键点和注意事项写进对应文档，再提交 PR。**
代码改了而文档没跟上，PR 视为未完成。

改了什么，就更新哪里：

| 改动类型 | 必须更新的文档 |
| --- | --- |
| 新增 / 修改功能 | [`README.md`](../README.md) 的功能表与用法；`CHANGELOG.md` 对应条目 |
| 新增设置项 | [`README.md`](../README.md) 的「配置」一节；`RELEASE_NOTES.md` |
| 改了构建 / 打包方式 | [`README.md`](../README.md) 的「从源码构建」；`build.ps1` 注释 |
| 改了口令 / 依赖 / 裁剪参数 | `LiquidGlassMon.csproj` 注释；[`README.md`](../README.md) 的「技术要点」 |
| 改了发版流程 | `CONTRIBUTING.md` 的「发版」；`VERSIONING.md` |
| 新增传感器 / 数据来源 | [`README.md`](../README.md) 的「监控」表格 |
| 踩过的坑、非显然的取舍 | 写进相关模块的注释，或 [`README.md`](../README.md) 的「技术要点」补一条 |
| 新增已知限制 | [`README.md`](../README.md) 的「已知限制」；`RELEASE_NOTES.md` |

判断标准：**换一个人接手，只看文档能否不踩你已经踩过的坑。** 不能就要补。

PR 检查清单里有一项对应这条，提交前请逐项确认。

## 发版

发版由**版本号变更**触发，不需要手动打 tag：

1. 按 [VERSIONING.md](VERSIONING.md) 的规则确定该升哪一位，修改
   `src/LiquidGlassMon/LiquidGlassMon.csproj` 里的 `<Version>`
2. 在 `CHANGELOG.md` 添加本次变更
3. 更新 `RELEASE_NOTES.md` 的标题与内容
4. 提交 PR

**版本号怎么升，以 [VERSIONING.md](VERSIONING.md) 为准**，速查：

| 情况 | 升哪一位 | 例 |
| --- | --- | --- |
| 只有修 bug | 第三位 | `0.1.0 → 0.1.1` |
| 新增功能，旧用法不变 | 第二位，第三位归零 | `0.1.3 → 0.2.0` |
| 不兼容变更 | 第一位，后两位归零 | `0.2.3 → 1.0.0` |
| 纯文档 / 纯 CI | 不升，不发版 | — |

PR 合入 main 后，`Release` 工作流会自动：

- 检测到 csproj 里的版本号有变化（对应 tag 不存在）
- 用 `dotnet publish` 打包单文件 exe
- 计算 SHA256
- 创建 GitHub Release 并上传产物

若版本号未变，工作流直接跳过，不会重复发版。
