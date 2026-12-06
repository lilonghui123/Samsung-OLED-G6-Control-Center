# Samsung OLED G6 Control Center

[简体中文](#简体中文) | [English](#english)

---

## 简体中文

面向 **Samsung Odyssey OLED G61SD（LS27DG610，EDID 产品码 0x7779）** 的 Windows 专业显示器控制中心，WPF + .NET 8，界面支持简体中文与 English 实时切换。

所有功能只走 Windows 公开接口：EDID、DisplayConfig（CCD）、DDC/CI（MCCS 2.0）、Windows 颜色管理（WCS/ICC）、性能计数器。**不安装驱动、不注入进程、不修改显示器固件，也不使用任何模拟数据**；显示器未开放的参数只提供 OSD 操作指引。

## 功能

| 模块 | 内容 |
| --- | --- |
| 首页 | 显示器摘要、当前模式、HDR、OLED 评分、亮度实时调节与真实采样曲线 |
| 显示器控制 | 亮度 / 对比度 / 锐度 / RGB 增益 / 色彩预设 / 输入源，写入后回读校验 |
| OLED 保护 | 保护评分、静态像素监测、提醒阈值、任务栏点击穿透遮罩、面板刷新记录 |
| 游戏优化 | 九套预设，只写入真实可用通道，逐项校验 |
| 刷新率管理 | 按 CCD 枚举真实模式，未声明档位标记「不支持」 |
| 色彩管理 | 硬件色彩预设、RGB 白平衡、ICC 应用 / 导入 / 备份 / 恢复 |
| 硬件监控 | EDID 明细、逐条 VCP 实测表、显卡与驱动、诊断摘要 |
| 配置档案 | 新建 / 应用 / 删除 / 导入 / 导出 / 恢复默认，按前台进程自动切换 |
| 软件设置 | 中英界面切换、跟随系统浅色 / 深色、开机启动、托盘、数据备份恢复 |

## 界面

![首页](versions/v1.1_双语与浅色模式/screenshots/01-首页.png)
![显示器控制](versions/v1.1_双语与浅色模式/screenshots/02-显示器控制.png)
![OLED 保护](versions/v1.1_双语与浅色模式/screenshots/03-OLED保护.png)
![游戏优化](versions/v1.1_双语与浅色模式/screenshots/04-游戏优化.png)
![刷新率管理](versions/v1.1_双语与浅色模式/screenshots/05-刷新率管理.png)
![色彩管理](versions/v1.1_双语与浅色模式/screenshots/06-色彩管理.png)
![硬件监控](versions/v1.1_双语与浅色模式/screenshots/07-硬件监控.png)
![配置文件](versions/v1.1_双语与浅色模式/screenshots/08-配置文件.png)
![软件设置](versions/v1.1_双语与浅色模式/screenshots/09-软件设置.png)

## 安装

从 [Releases](../../releases) 下载 `SamsungOLEDG6ControlCenter-v1.1-Setup.exe`，默认安装到
`D:\Samsung OLED G6 Control Center`。v1.0 安装包继续保留在 Releases 中。

程序为单文件自包含 EXE（win-x64），无需安装 .NET 运行时。
数据目录：`%LOCALAPPDATA%\SamsungOLEDG6\`（logs、settings.json、profiles.json、oled-state.json、icc\）。

## 文档

- 中文完整说明：[docs/使用说明.md](docs/使用说明.md)
- English user guide: [docs/USER-GUIDE.en.md](docs/USER-GUIDE.en.md)

## 源码结构

```
src/SamsungOLEDG6.Core/   EDID 解析、DDC/CI、DisplayConfig、ICC、OLED 守护、配置与启动项
src/SamsungOLEDG6.Cli/    实机探针：枚举、能力表、写入回环、重开诊断
src/SamsungOLEDG6.App/    WPF 界面：九个页面、本地化、主题、OSD 指引、托盘与单实例
installer/setup.iss       Inno Setup 安装脚本
docs/使用说明.md           中文完整使用说明
docs/USER-GUIDE.en.md     英文完整使用说明
versions/                 每个版本的 exe、源码、截图与版本说明（旧版本保留）
```

## 构建

```powershell
dotnet build SamsungOLEDG6ControlCenter.sln -c Release
dotnet publish src\SamsungOLEDG6.App\SamsungOLEDG6.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o dist\SamsungOLEDG6-ControlCenter
```

安装包：用 Inno Setup 6 编译 `installer\setup.iss`。

## 版本

- **v1.1**（2026-12-06）：界面中英双语实时切换；外观跟随系统浅色 / 深色；修复硬件监控页行标签、数值与日志在浅色主题下对比度不足的问题。
- **v1.0**（2026-12-06）：首个正式版，九个页面、DDC/CI 控制、OLED 保护、配置档案、安装程序。

## 说明

本项目为非官方工具，与 Samsung 无隶属关系。DDC/CI 行为取决于显示器固件，能力字符串偶尔会被截断，程序会多次读取并保留最完整结果。

---

## English

A Windows control center for the **Samsung Odyssey OLED G61SD (LS27DG610, EDID product code 0x7779)**, built with WPF + .NET 8. The interface switches live between Simplified Chinese and English.

Everything works through public Windows interfaces only: EDID, DisplayConfig (CCD), DDC/CI (MCCS 2.0), Windows Color Management (WCS/ICC) and performance counters. **No drivers are installed, no processes are injected, no monitor firmware is modified, and no simulated data is used.** Parameters the monitor does not expose are covered only by OSD instructions.

## Features

| Module | Content |
| --- | --- |
| Home | Monitor summary, current mode, HDR, OLED score, live brightness control and real-sample chart |
| Display control | Brightness / contrast / sharpness / RGB gain / color preset / input source, with read-back verification |
| OLED protection | Protection score, static-pixel monitoring, reminder thresholds, click-through taskbar mask, panel refresh log |
| Game optimization | Nine presets that write only genuinely available channels, verified item by item |
| Refresh rate | Real modes enumerated via CCD; undeclared modes marked "not supported" |
| Color management | Hardware color preset, RGB white balance, ICC apply / import / backup / restore |
| Hardware monitor | EDID details, per-code measured VCP table, GPU and driver, diagnostics summary |
| Profiles | Create / apply / delete / import / export / restore defaults, auto-switch by foreground app |
| Settings | Chinese/English UI, follow-system light/dark, start with Windows, tray, data backup |

## Screenshots

![Home](versions/v1.1_双语与浅色模式/screenshots/01-首页.png)
![Display control](versions/v1.1_双语与浅色模式/screenshots/02-显示器控制.png)
![OLED protection](versions/v1.1_双语与浅色模式/screenshots/03-OLED保护.png)
![Game optimization](versions/v1.1_双语与浅色模式/screenshots/04-游戏优化.png)
![Refresh rate](versions/v1.1_双语与浅色模式/screenshots/05-刷新率管理.png)
![Color management](versions/v1.1_双语与浅色模式/screenshots/06-色彩管理.png)
![Hardware monitor](versions/v1.1_双语与浅色模式/screenshots/07-硬件监控.png)
![Profiles](versions/v1.1_双语与浅色模式/screenshots/08-配置文件.png)
![Settings](versions/v1.1_双语与浅色模式/screenshots/09-软件设置.png)

## Installation

Download `SamsungOLEDG6ControlCenter-v1.1-Setup.exe` from [Releases](../../releases). The default install directory is
`D:\Samsung OLED G6 Control Center`. The v1.0 installer remains available in Releases.

The app is a self-contained single-file EXE (win-x64) and needs no .NET runtime.
Data directory: `%LOCALAPPDATA%\SamsungOLEDG6\` (logs, settings.json, profiles.json, oled-state.json, icc\).

## Source layout

```
src/SamsungOLEDG6.Core/   EDID parsing, DDC/CI, DisplayConfig, ICC, OLED guard, settings and startup
src/SamsungOLEDG6.Cli/    On-device probe: enumeration, capability table, write loop, reopen diagnostics
src/SamsungOLEDG6.App/    WPF UI: nine pages, localization, themes, OSD guide, tray and single instance
installer/setup.iss       Inno Setup script
docs/使用说明.md           Full Chinese user guide
docs/USER-GUIDE.en.md     Full English user guide
versions/                 Per-version exe, source, screenshots and release notes (older versions kept)
```

## Build

```powershell
dotnet build SamsungOLEDG6ControlCenter.sln -c Release
dotnet publish src\SamsungOLEDG6.App\SamsungOLEDG6.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o dist\SamsungOLEDG6-ControlCenter
```

Installer: compile `installer\setup.iss` with Inno Setup 6.

## Versions

- **v1.1** (2026-12-06): live Chinese/English UI switching; appearance follows the Windows light/dark theme; fixed low contrast of row labels, values and logs in the hardware monitor under the light theme.
- **v1.0** (2026-12-06): first stable release with nine pages, DDC/CI control, OLED protection, profiles and installer.

## Notes

This is an unofficial tool and is not affiliated with Samsung. DDC/CI behavior depends on monitor firmware; capability strings are occasionally truncated, so the app reads multiple times and keeps the most complete result.
