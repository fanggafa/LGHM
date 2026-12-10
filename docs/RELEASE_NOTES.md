# 液态玻璃硬件监控 v0.3.1

> **修 0.3.0 的一个要命问题：首次启动自动装完驱动，温度依然空着。**

![panel](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/panel.png?v=2)

## 这个版本修了什么

v0.3.0 让程序自己装驱动，方向是对的，但落地时踩到了传感器库的一个实现细节：
`PawnIo.IsInstalled` **在进程内只计算一次并缓存**。程序为了判断「要不要装」先查了一次，
这一次查询把缓存钉在 `False` 上——装完之后，同一个进程里的采集层仍然认为驱动不存在，
温度和风扇继续显示为空，得重启程序才正常。

现在安装前后的判断都改用项目自己的注册表检查（`Uninstall\PawnIO`），库的那个值只用于显示。
**装完即可读到温度，不需要重启程序，也不需要重启系统。**

顺带修掉两处会误导人的显示：

- 没有驱动时，传感器库仍会列出温度项但返回 0，面板曾把它画成 `0°`。现在零值按「无读数」处理
- `--selftest` 曾在健康状态下写出「`sensors_ok : True`（括号里说驱动缺失）」这种自相矛盾的行

## 升级步骤

直接用新 exe 替换旧的即可，配置与开机自启不受影响。

- 已经装过 PawnIO 的机器：行为不变，不会重复安装
- 从未装过的机器：首次启动自动安装，装完立刻有温度
- 从 0.3.0 升上来的机器：驱动已就位，直接可用

验证方式，`--selftest` 输出里应看到：

    pawnio       : True
    driver_bundle: True
    driver       : Ready (NotAttempted)
    cpu_temp     : 33°

`driver` 一行是「当前状态（最近一次安装动作）」。`--selftest` 只诊断、不安装驱动，
所以括号里是 `NotAttempted`；正常启动路径里若刚装过会显示 `Installed`。

## 关于那个驱动安装包

- 用的是发布者的**官方签名安装包**，字节未做任何改动，SHA256 在构建时校验
  （优先 2.2.0，取不到时回退 2.1.0，两者的哈希都写死在 `build.ps1` 里）
- 只在需要时解包到 `%TEMP%\LiquidGlassMon\`，驱动本体装进系统 DriverStore，
  在「应用和功能」里是正常的 `PawnIO` 条目，可随时卸载
- 需要批量部署或不想自动安装：`LiquidGlassMon.exe --install-driver 报告.txt`，
  退出码 `0` 成功 / `3010` 已装但需重启 / `1` 失败；报告里 `package` 表示注册表已注册，
  `lhm_sees` 是传感器库的进程内缓存视图（刚装完为 `False` 属正常）
- 许可说明见 [LICENSE](https://github.com/fanggafa/liquid-glass/blob/main/LICENSE)：PawnIO 为
  GPL-2.0 + IOCTL 例外，本项目不修改、不链接它，只通过文档化的设备 IOCTL 接口使用

## 其余不变

界面、功能与 0.3.0 一致：CPU / GPU / 内存 / 磁盘 / 网络 / Ping / 温度 / 风扇 / 迷你折线 /
进程管理 / 硬件详情 / 设置弹层。体积仍是 **20.6 MB**（含 3.07 MB 驱动安装包）。

**校验**：`SHA256SUMS.txt` 随附件提供。

**变更记录**：见 [CHANGELOG.md](https://github.com/fanggafa/liquid-glass/blob/main/docs/CHANGELOG.md)
