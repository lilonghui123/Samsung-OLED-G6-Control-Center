# Samsung OLED G6 Control Center — English User Guide

Applies to version **v1.0**. For the Chinese guide see [使用说明.md](使用说明.md).

## 1. What this app is

A Windows desktop control center for the **Samsung Odyssey OLED G61SD** (LS27DG610, EDID product code `0x7779`). It talks to the monitor through documented Windows interfaces only:

- EDID for identification and panel capabilities
- DisplayConfig (CCD) for modes and refresh rates
- DDC/CI (MCCS 2.0) for monitor settings
- Windows Color System / ICC for color profiles
- Performance counters for GPU load

It does **not** install a driver, inject into other processes, modify monitor firmware, or fabricate readings. Values the monitor does not expose are shown as unsupported, with on-screen display (OSD) guidance instead.

## 2. Requirements

- Windows 10 or Windows 11, 64-bit
- A Samsung Odyssey OLED G61SD connected over DisplayPort (recommended) or HDMI
- DDC/CI enabled in the monitor OSD
- No .NET runtime installation is needed — the release is a self-contained single executable

Other monitors can be enumerated, but the verified feature set and parameter ranges in this guide were measured on the G61SD.

## 3. Install and uninstall

1. Download `SamsungOLEDG6ControlCenter-v1.0-Setup.exe` from the repository Releases page.
2. Run the installer. The default directory is `D:\Samsung OLED G6 Control Center`; a desktop shortcut is optional.
3. Launch **Samsung OLED G6 Control Center** from the Start menu or the desktop shortcut.

To uninstall, use **Settings → Apps → Installed apps → Samsung OLED G6 Control Center → Uninstall**. User data under `%LOCALAPPDATA%\SamsungOLEDG6\` is kept unless you delete it manually.

## 4. First run

On startup the app reads the monitor EDID and opens a DDC/CI session. The status bar shows whether the channel is available.

If DDC/CI is unavailable:

- Make sure DDC/CI is enabled in the monitor OSD.
- Prefer a direct DisplayPort connection; some adapters, KVMs and docks do not pass DDC/CI.
- Close other monitor control utilities that may hold the DDC channel.
- Wait a few seconds — the app retries automatically after a failed open.

## 5. Pages

| Page | Purpose |
| --- | --- |
| Home | Monitor identity, current mode, HDR state, OLED protection score, live brightness slider and sampling chart |
| Display control | Brightness, contrast, sharpness, RGB gain, color preset and input source, with read-back verification |
| OLED protection | Protection score, static-pixel monitoring, reminder thresholds, click-through taskbar dimming mask, panel refresh log |
| Game optimization | Nine presets that only write channels proven writable on this model |
| Refresh rate | Real modes enumerated through CCD; unavailable rates are explicitly marked unsupported |
| Color management | Hardware color presets, RGB white balance, ICC apply / import / backup / restore |
| Hardware monitor | EDID fields, measured VCP table, GPU and driver information, diagnostic summary |
| Profiles | Create, apply, delete, import, export and restore profiles; optional foreground-process auto switching |
| Settings | Start with Windows, minimize/close to tray, backup and restore, log and data folders |

## 6. Verified controls

Measured on the G61SD with MCCS 2.0. Every write is followed by a read-back check.

| Control | VCP | Range / values | Notes |
| --- | --- | --- | --- |
| Brightness | `0x10` | 0–50 | Verified write-back |
| Contrast | `0x12` | 0–50 | Verified write-back |
| Sharpness | `0x87` | 0–20 | Verified write-back |
| RGB gain | `0x16` / `0x18` / `0x1A` | 0–100 each | White balance |
| Color preset | `0x14` | `0x05`, `0x08`, `0x0B`, `0x0C` | Hardware presets exposed by the firmware |
| Input source | `0x60` | `0x0F`, `0x11`, `0x12` | DisplayPort / HDMI depending on firmware |

Read-only or unreliable on this model:

- `0x62` (volume): read-only, no write path.
- `0xB6` (usage time): returned inconsistent values (3 / 9), so the UI reports "not supported" rather than showing a wrong number.

Not exposed through DDC/CI — use the monitor OSD: saturation, gamma, black equalizer, picture mode, Eye Saver, aspect ratio, response time.

## 7. Refresh rates

The refresh-rate page enumerates modes declared by the display through CCD. On the tested unit only **60, 120 and 240 Hz** were available at 2560 × 1440. Rates such as 144, 165 and 200 Hz are marked unsupported instead of being offered optimistically.

## 8. OLED protection

The protection page is advisory, not a guarantee against burn-in. It combines:

- A protection score derived from brightness, static content and usage patterns
- Static-pixel monitoring with configurable reminder intervals
- A click-through, adjustable taskbar dimming mask
- Reminders to rest the panel and after long game sessions
- A log of panel-refresh actions

Keep static elements (taskbars, HUDs, spreadsheets) away from the panel for long periods, and use the monitor's own OLED care features as the primary protection.

## 9. Profiles and automatic switching

Profiles store brightness, contrast, sharpness, RGB gain, color preset and input source. You can create, apply, delete, import and export them, and restore built-in defaults.

When auto switching is enabled, the app watches the foreground process and applies a matching profile. Rules are matched by executable name; no process memory is read or modified.

## 10. Data and logs

Everything is stored under `%LOCALAPPDATA%\SamsungOLEDG6\`:

- `logs\` — daily application logs
- `settings.json` — application settings (with a `.bak` copy)
- `profiles.json` — user and built-in profiles
- `oled-state.json` — OLED monitoring statistics
- `icc\` — ICC backup copies

The Settings page can open these folders, copy a diagnostic summary, and back up or restore settings as a single JSON package.

## 11. Safety boundaries

- No third-party driver installation and no firmware flashing.
- No bypass of Windows driver signing or security mechanisms.
- Only documented Windows APIs are used for display configuration, DDC/CI, ICC management and EDID access.
- Vendor-private VCP codes are displayed read-only and never written.

## 12. Troubleshooting

**The monitor is detected but sliders are disabled.** DDC/CI is not available on the current link. Try a direct DisplayPort cable, enable DDC/CI in the OSD, and close other monitor tools.

**Values change but snap back.** Some firmware revisions clamp certain VCP codes. The app reports the read-back value so you can see the real state.

**Refresh-rate options are missing.** Only modes advertised through CCD are listed. Check the cable, GPU driver and monitor OSD settings.

**HDR looks washed out.** Toggle HDR in Windows display settings and confirm the monitor's HDR mode; the app only reads the current state and does not force HDR on.

**ICC profile does not apply.** Apply it through the Color management page, which uses the Windows color-management API. Some applications cache color profiles and must be restarted.

## 13. Disclaimer

This is an unofficial project and is not affiliated with, endorsed by, or supported by Samsung. DDC/CI behavior depends on monitor firmware; capability strings can be truncated, so the application reads them repeatedly and keeps the most complete result. Use the application at your own risk.
