# 液态玻璃硬件监控 v0.2.0

> 修复内核隔离机器上读不到 CPU 温度的问题。**这一版需要先安装 PawnIO 驱动。**

![panel](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/panel.png?v=2)

## 为什么必须装 PawnIO

0.1.0 用的传感器库内置 `WinRing0x64.sys`。这个驱动能直接读写 MSR 与 SMBus，长期被当作提权工具滥用，微软已把它列入**易受攻击的驱动程序阻止列表**。在开启内核隔离 / 内存完整性的机器上，系统会直接拒绝加载：

- 系统日志：`R0… 服务启动失败：系统资源不足（错误 1450）`
- 面板表现：CPU 温度、功耗、风扇、主板温度全部显示「无传感器」，而 GPU 温度正常（GPU 走厂商驱动 API，不需要内核驱动）

v0.2.0 把传感器库升到 **0.9.6**，内核驱动换成 **PawnIO**：同样负责 MSR / SuperIO 访问，但它是签名驱动、不在阻止列表内，HWiNFO 等商业软件也已改用它。

## 升级步骤

1. 从 [pawnio.eu](https://pawnio.eu/) 下载 PawnIO 安装包，**管理员运行一次**
2. 退出旧版面板（托盘右键 → 退出），把 `LiquidGlassMon.exe` 替换为新版
3. 重新打开，`温度` 一行应显示真实读数

验证驱动是否就位，`--selftest` 输出里应有：

    pawnio       : True
    cpu_temp     : 33°

## 本版变更

- 传感器库 0.9.4 → **0.9.6**，WinRing0 → **PawnIO**
- `--selftest` 新增 `pawnio : True/False`
- PawnIO 缺失时不再静默失败，`sensors_ok` 会写明「PawnIO 驱动未安装」
- README 新增「关于 PawnIO 驱动」一节；LICENSE 第三方清单更新并补充 PawnIO 的 GPL-2.0 + IOCTL 例外说明

## 其余功能不变

CPU / GPU / 内存 / 磁盘 / 网络 / Ping / 温度 / 风扇 / 迷你折线 / 进程管理 / 硬件详情 / 设置弹层全部保留，界面与 0.1.0 一致。

**校验**：`SHA256SUMS.txt` 随附件提供。

**变更记录**：见 [CHANGELOG.md](https://github.com/fanggafa/liquid-glass/blob/main/docs/CHANGELOG.md)
