# 液态玻璃硬件监控 v0.3.0

> **现在只下载一个文件就够了。** 传感器驱动随程序分发，首次启动自动装好，不再需要先去装 PawnIO。

![panel](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/panel.png?v=2)

## 本版解决的问题

v0.2.0 修好了「内核隔离机器读不到温度」，但代价是用户必须先自己去 [pawnio.eu](https://pawnio.eu/)
下载驱动、管理员运行一次，否则 CPU 温度、功耗、风扇、主板温度全是「无传感器」。
对一个双击即用的托盘工具来说，这个前置步骤不该存在。

v0.3.0 把官方 `PawnIO_setup.exe` 嵌进单文件里：程序启动时如果发现驱动缺失，会在打开传感器层之前
用 `-install -silent` 静默装好，然后照常读温度。**用户侧的动作没有变化，依然是双击一个 exe。**

## 升级步骤

直接替换 `LiquidGlassMon.exe` 即可。

- 已经装过 PawnIO 的机器：程序检测到驱动存在，不会重复安装，行为与 0.2.0 完全一致
- 没装过的机器：首次启动会自动安装，之后正常使用

验证方式，`--selftest` 输出里应看到：

    pawnio       : True
    driver_bundle: True
    driver       : Ready (NotAttempted)
    cpu_temp     : 33°

`driver` 一行是「当前状态（最近一次安装动作）」。`--selftest` 只做诊断、不安装驱动，
所以括号里是 `NotAttempted`；正常启动路径里若刚装过会显示 `Installed` 或 `RebootRequired`。

## 关于那个驱动安装包

- 用的是发布者的**官方签名安装包**，字节未做任何改动，SHA256 在构建时校验
  （优先 2.2.0，取不到时回退 2.1.0，两者的哈希都写死在 `build.ps1` 里）
- 只在需要时解包到 `%TEMP%\LiquidGlassMon\`，驱动本体装进系统 DriverStore，
  在「应用和功能」里是正常的 `PawnIO` 条目，可随时卸载
- 需要批量部署或不想自动安装：`LiquidGlassMon.exe --install-driver 报告.txt`，
  退出码 `0` 成功 / `3010` 已装但需重启 / `1` 失败
- 许可说明见 [LICENSE](https://github.com/fanggafa/liquid-glass/blob/main/LICENSE)：PawnIO 为
  GPL-2.0 + IOCTL 例外，本项目不修改、不链接它，只通过文档化的设备 IOCTL 接口使用

## 界面

驱动状态现在会区分写清楚：安装中显示「安装驱动…」，缺失显示「驱动未安装」，
装完需要重启则显示「重启后生效」——不再一律含糊地写成「无传感器」。

## 其余功能不变

CPU / GPU / 内存 / 磁盘 / 网络 / Ping / 温度 / 风扇 / 迷你折线 / 进程管理 / 硬件详情 / 设置弹层全部保留。

体积：单文件 17.55 MB → **20.6 MB**（多出来的是 3.07 MB 的驱动安装包）。

**校验**：`SHA256SUMS.txt` 随附件提供。

**变更记录**：见 [CHANGELOG.md](https://github.com/fanggafa/liquid-glass/blob/main/docs/CHANGELOG.md)
