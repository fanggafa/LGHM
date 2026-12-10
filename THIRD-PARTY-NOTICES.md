# 第三方组件声明

本项目的**源代码**采用 [MIT License](LICENSE)。发布产物（单文件 `LiquidGlassMon.exe`，
以及由它包装而成的安装包 `LiquidGlassMon-Setup.exe`）内嵌了下列第三方组件，
它们以**未经修改的原始形式**分发，各自仍受其自身许可证约束，MIT 授权不覆盖这些组件。

| 组件 | 版本 | 许可证 | 说明 |
| --- | --- | --- | --- |
| [LibreHardwareMonitor / LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | 0.9.6 | MPL-2.0 | 温度 / 风扇 / 功耗读数来源，经 NuGet 引入 |
| [.NET 8 runtime](https://github.com/dotnet/runtime) 与 System.Drawing.Common | 8.0 | MIT | 单文件裁剪发布内嵌的运行时 |
| [HidSharp](http://www.zer7.com/software/hidsharp) | 2.1.0 | 见包内 LICENSE | LibreHardwareMonitor 的传递依赖 |
| [PawnIO](https://github.com/namazso/PawnIO) 驱动与 [安装包](https://github.com/namazso/PawnIO.Setup) | 2.2.0 | GPL-2.0 + IOCTL 链接例外 | 读取 Super I/O 传感器所必需的内核驱动 |
| [Inno Setup](https://jrsoftware.org/isinfo.php) 6 与其中文语言文件 | 6.x | Inno Setup License | 仅用于生成安装包；`LiquidGlassMon-Setup.exe` 内含其安装引导程序 |

## LibreHardwareMonitor（MPL-2.0）

MPL-2.0 是**文件级** copyleft：义务落在 LibreHardwareMonitor 自身的文件上，不外溢到本项目源码——本项目只是把它当库引用。
任何分发**修改版** LibreHardwareMonitor 的人，必须公开这些修改的源代码。本项目未做任何修改。

## PawnIO（GPL-2.0 with IOCTL linking exception）

- 分发形式：官方发布的**未修改**安装包 `PawnIO_setup.exe` 以嵌入资源的形式随 exe 分发；驱动缺失时按字节原样解包到临时目录，
  以官方文档记载的静默参数（`-install -silent`）执行。
- 完整性：安装包的 SHA256 钉在 `build.ps1` 中并在打包时校验，被篡改的下载无法进入发布产物。
- 许可证兼容性：本项目**不修改 PawnIO，也不与其链接**，仅通过设备 IOCTL 接口调用驱动；该用法由 GPL-2.0 的
  IOCTL 链接例外明确许可。
- 卸载：驱动由该官方安装器注册，可在 Windows「应用和功能」中正常卸载。

## Inno Setup（Inno Setup License）

- 用途：仅在**构建时**通过 `ISCC.exe` 生成安装包，不参与程序运行。
- 语言文件：`installer/ChineseSimplified.isl` 取自 Inno Setup 官方源码仓库
  （`Files/Languages/ChineseSimplified.isl`），未修改，用于让安装向导显示中文。
- 分发：Inno Setup 许可证允许自由分发其生成的安装程序，`LiquidGlassMon-Setup.exe` 内含其安装引导代码。

## 重新分发的注意事项

若你要分发本项目的**修改版**：本项目源码部分保留 MIT；LibreHardwareMonitor 的改动需按 MPL-2.0 公开对应文件；
PawnIO 的安装包若被替换或改动，则需按 GPL-2.0 提供相应源代码。
