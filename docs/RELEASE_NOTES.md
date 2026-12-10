## 液态玻璃硬件监控 v2.0.0

Windows 系统托盘硬件监控面板，iOS 26 液态玻璃风格。**单文件，双击即用，不需要 Python，也不需要单独装驱动。**

![panel](https://raw.githubusercontent.com/fanggafa/hwmon-glass/main/docs/panel.png)

---

### 本次更新

**整体重写：Python + PyInstaller → C# / .NET 8。**

功能目标没变，但把这套东西该有的形态做对了。同一台机器上实测：

| 指标 | v1.1.3（Python） | v2.0.0（C#） |
| --- | --- | --- |
| 冷启动到面板可见 | 6.47 s | **0.22 s** |
| 单文件体积 | 17.47 MB | **15.91 MB** |
| 私有内存 | 61.7 MB | **36–44 MB** |
| 峰值工作集 | 91.7 MB | **78–86 MB** |
| 空闲 CPU | **0.47 %** | 1.25–2.5 % |

启动慢 29 倍这件事是致命的：托盘程序会随开机启动、会被反复点开，6 秒空白等待没法接受。
原因是旧版大半时间在 import 模块和初始化 pythonnet 的 CLR。

**唯一的退步是空闲 CPU**：GDI+ 每帧重新光栅化整块图层再提交，比 Pillow 版复用缓存更费。
把采样间隔调到 3–5 秒可以明显下降。如果一个 1 % 的空闲 CPU 都不能接受，旧版反而更合适。

**这一版顺手删掉的东西**

- **Python 运行时**：不再有解释器、`pythonnet`、Pillow
- **PawnIO 安装向导**：LibreHardwareMonitor 自带内核驱动，随提权自动装载，
  不再有"首次启动弹窗让你装驱动"这一步
- **`fetch_deps.py` / `build_release.py` / PyInstaller spec**：依赖交给 NuGet 和 MSBuild
- **健康评分**：主观指标，扣分依据解释不清

**新增**

- Ping 实时延迟
- CPU / GPU / 网络迷你折线图
- 进程管理弹层：表头排序、单击选中后二次确认才结束进程
- 显示器型号走 EDID 解析（不再把已拔掉的显示器列出来）

**修掉的坑**

- 清单改成 `requireAdministrator` 后温度仍是 `--` —— apphost 被 `obj/` 缓存复用，
  权限等级没真正写进 exe。现在构建脚本强制 Clean 并校验二进制里的 `level=`
- 面板比自己的窗口高，内容压住任务栏 —— 量测与绘制两遍拿到的进程数不一致
- 玻璃"发奶"、文字发糊 —— GDI+ 在 gamma 空间混色，半透明白覆盖层在深色底上变成灰雾

---

### 功能一览

**监控**

| 项目 | 需要管理员 |
| --- | :---: |
| CPU 占用 / 频率 | |
| CPU 温度 / 功耗 / 风扇 | ✅ |
| GPU 占用 / 显存 / 温度 / 频率 / 功耗 | 部分 |
| 内存 / 磁盘 / 网络 / Ping | |
| 硬盘温度 | |
| 硬件清单（主板 / 内存 / 显卡 / 显示器） | |

程序默认以管理员权限启动，UAC 只弹一次，温度与风扇全部可用。

**设置**（点齿轮图标或托盘右键菜单）

- 玻璃不透明度 40 %–100 %
- 采样间隔 0.5–5.0 秒
- 开机自动启动
- 托盘圆环显示 CPU 负载 / CPU 温度 / GPU 负载
- 配置保存到 `%APPDATA%\LiquidGlassMon\settings.json`

**托盘**

| 操作 | 效果 |
| --- | --- |
| 左键单击 | 显示 / 隐藏面板 |
| 右键 | 显示面板、硬件信息、进程管理、设置、开机自启、置顶显示、退出 |

> Windows 11 默认把新图标折叠进「^」。把它拖到任务栏即可常驻。

---

### 下载

| 文件 | 说明 |
| --- | --- |
| `LiquidGlassMon.exe` | 单文件程序，15.91 MB，双击运行 |
| `SHA256SUMS.txt` | 校验值 |

### 使用

1. 下载 `LiquidGlassMon.exe`
2. **双击运行** —— 首次启动会请求一次管理员授权（读 CPU 温度必需）
3. 面板出现在屏幕右下角，点托盘图标可收起

> 不需要安装 .NET 运行时，不需要 Python，不需要单独装传感器驱动。

### 已知限制

- **空闲 CPU 略高于旧版**：1.25–2.5 %，原因是每帧整层重光栅化；
  采样间隔调到 3–5 秒可明显下降
- **内存温度**需要内存条 SPD 传感器支持，多数消费级内存没有
- **显卡温度 / 功耗**依赖厂商驱动，虚拟机 / 远程桌面下可能读不到

### 校验

```powershell
Get-FileHash LiquidGlassMon.exe -Algorithm SHA256
```

---

**许可**：代码 MIT。内置的 [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 为 MPL-2.0。

**完整变更**：见 [CHANGELOG.md](https://github.com/fanggafa/hwmon-glass/blob/main/docs/CHANGELOG.md)
