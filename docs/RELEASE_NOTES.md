# 液态玻璃硬件监控 v0.5.0

> **面板和硬件信息弹层重做：产品有了自己的标识，硬件清单按卡片重排，能拿到的字段都拿到了。**

![panel](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/panel.png?v=3)

## 面板：左上角换成了标识

原来的左上角是一行「硬件监控」四个字，副标题挤着时钟、已运行时长和「管理员权限」。这三样都不该常驻：

- 时钟：任务栏右下角就有，面板不是表
- 「管理员权限」：程序清单里就要求提权，正常启动必然有，写了等于没说
- 已运行时长：它变化很慢，属于「这台机器是什么」那一类信息

现在左上角是 **LGHM**（Liquid Glass Hardware Monitoring 的首字母）玻璃徽标加
`Liquid Glass Mon` 字标，标注直接画出来、不依赖字体渲染，任意 DPI 都不发虚。提权状态只在
**没提权**时出现——那时温度确实读不到，需要解释；正常运行时它一句话都不占。

## 硬件信息卡片：两行，不再截断主板名

原来的「主板 / 系统」是并排两栏，主板名 `TUF GAMING B660M-PLUS WIFI D4` 只能显示到
`TUF GAMING B66…`。现在改成两行：第一行「系统」+ 右侧「已运行」，第二行整行留给「主板」，
名字完整可读。整张卡片仍然点一下打开硬件信息。

## 硬件信息弹层：单列卡片，信息按卡片组织

![details](https://raw.githubusercontent.com/fanggafa/liquid-glass/main/docs/details.png?v=3)

- 一列到底，**长型号有完整宽度**（`Predator SSD GM7000 2TB` 这类名字不再被切掉一半）
- 每张卡片：图标 + 标签 + 型号 + 规格细目，右上角是**实时读数**（温度、占用、剩余空间）
- 去掉了原来的胶囊标签（和下面重复）、声卡与网卡条目（本工具不监控它们）

这次补齐的字段，都是从系统里真读出来的：

| 位置 | 新增 | 来源 |
| --- | --- | --- |
| 处理器 | `10 核 (6P+4E) · 16 线程 (12P+4E)` | CPU sets 的 `EfficiencyClass`，WMI 完全没有这个信息 |
| 主板 | `芯片组 Intel B660` | LPC/eSPI 桥的 PCI ID 对照 pci.ids（7A86 = B660） |
| 内存 | `4 条 · 双通道 · 2400 MT/s`、型号 `KF3600C18D4/16GX` | `DeviceLocator` 的 Controller 编号、`PartNumber` |
| 系统 | `Build 22631.6199` | 注册表 `UBR`，之前只有 `22631` |
| 显示器 | `1920 × 1080 · 180 Hz · 24.5 英寸` | 适配器当前模式 + EDID 第 21/22 字节的物理尺寸 |
| 存储 | 每块盘 `1907.7 GB · SSD` | `MSFT_PhysicalDisk`；`Win32_DiskDrive` 会把 NVMe 报成 HDD |

**没有写的字段，是系统里真拿不到，不是漏了**：

- 内存时序（`17-17-17-39`）：要走 SMBus 读 SPD，Windows 没有对应 API
- 制程工艺（`Intel 7`）：这是型号数据库里的营销名称，只能靠硬编码表猜，不值得为一个字段维护一张 CPU 表
- 内存实际频率（`1200 MHz`）：等于 `2400 MT/s ÷ 2`，写了也是同一件事的两种说法，所以只保留 `MT/s`

## 顺手修的

- 硬盘介质类型：NVMe 盘以前会被认成 HDD
- 系统版本号补上 UBR，`22631` → `22631.6199`

## 升级方式

0.4.x 起程序自己管升级：**设置 → 软件更新 → 更新**，下载、校验、替换、重启一条龙，
不需要退出程序或手动换 exe。

体积 **约 22 MB**（含 3.07 MB 驱动安装包）。**校验**：`SHA256SUMS.txt` 随附件提供。

**变更记录**：见 [CHANGELOG.md](https://github.com/fanggafa/liquid-glass/blob/main/docs/CHANGELOG.md)
