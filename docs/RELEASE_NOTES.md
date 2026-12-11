# LGHM v0.7.0

> **项目名统一为 LGHM。** 全称仍是 **Liquid Glass Hardware Monitoring**。

![panel](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/panel.png?v=6)

## 为什么改

「Liquid Glass Hardware Monitoring」写全了有 30 个字符，装到 Program Files 里是一条很长的
目录名，托盘提示和任务管理器里也挤不下。缩写成 **LGHM**（Logo 上的四个字母）之后，
程序名、目录名、进程名、配置目录全部对齐到同一个词，看哪儿都是同一个东西。

全称没有丢：它留在安装包的描述字段、README 首段和本页标题里，用来解释 LGHM 是什么。

| | 0.6.0 | 0.7.0 |
| --- | --- | --- |
| 可执行文件 | `LiquidGlassMon.exe` | **`LGHM.exe`** |
| 安装包 | `LiquidGlassMon-Setup.exe` | **`LGHM-Setup.exe`** |
| 默认安装目录 | `C:\Program Files\Liquid Glass Hardware Monitoring` | **`C:\Program Files\LGHM`** |
| 配置目录 | `%APPDATA%\LiquidGlassMon` | **`%APPDATA%\LGHM`** |
| 工程 / 命名空间 | `src\LiquidGlassMon` | **`src\LGHM`** |

## 升级会不会丢东西

不会。三条路都接上了：

- **设置自动迁移**：首次启动发现旧的 `%APPDATA%\LiquidGlassMon\settings.json` 就复制一份到
  `%APPDATA%\LGHM\`，旧目录原样留着（不删用户的东西）。开机自启项也会改写指向新程序并清掉旧值，
  所以不会出现「自启了但找不到文件」
- **安装包原地升级**：`AppId` 没有改，从 0.6.0 升上来沿用原来的安装目录，不会在「设置 → 应用」
  里多出第二个条目。0.6.0 按全称命名的开始菜单快捷方式会被替换，不会留下点不开的链接
- **自动更新仍然可用**：Release 同时附带 `LiquidGlassMon.exe`（和 `LGHM.exe` 是同一份字节），
  因为 0.6.0 的更新器只认这个文件名。还停在旧版本的机器照样能一键升上来

一个已知的小别扭：从 0.4.0 一路自动更新上来的机器，磁盘上的文件可能仍叫 `LiquidGlassMon.exe`
（更新器只替换内容、不改文件名），功能完全正常。想把名字统一的话，删掉它、装一次安装包就行。

## 界面

面板头部的字标现在是 **LGHM**，旁边那块玻璃瓦片**去掉了字母**。之前瓦片写着 LGHM、
字标也是 LGHM，四个字母连读两遍，像渲染重复了。图标（Explorer、快捷方式、安装向导）仍保留
字母——那里没有文字可读，一块纯渐变方块在 32 px 下认不出是谁。

## 安装

- **安装包** `LGHM-Setup.exe`（约 11 MB）：标准向导，可选安装目录，开始菜单快捷方式，
  设置 → 应用里有卸载项。卸载时单独问一句要不要删掉本地设置
- **便携版** `LGHM.exe`（约 22 MB）：放到任意目录双击即用，不写注册表、不留卸载残留

两种方式拿到的是同一个可执行文件，都自包含 .NET 运行时，首次启动弹一次 UAC，
传感器驱动（PawnIO）内置、首次运行自动装好。
