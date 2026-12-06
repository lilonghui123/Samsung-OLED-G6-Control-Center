# Samsung OLED G6 Control Center V1.1 User Guide

Supported monitor: Samsung Odyssey OLED G61SD (model LS27DG610, EDID vendor SAM, product code 0x7779)
Supported systems: Windows 10 1809 or later / Windows 11 (64-bit)

This app works only through public Windows interfaces: EDID, DisplayConfig (CCD), DDC/CI (MCCS 2.0), Windows Color Management (WCS/ICC) and performance counters. It installs no drivers, injects no processes, modifies no monitor firmware and never uses simulated data.

---

## 1. Installation and startup

1. Run `SamsungOLEDG6ControlCenter-v1.1-Setup.exe`.
2. The default install directory is `D:\Samsung OLED G6 Control Center`; you can change it.
3. After installation, start the app from the Start menu or the desktop shortcut.

The app is a self-contained single-file EXE and does not require the .NET runtime. On first launch it creates a data directory under `%LOCALAPPDATA%\SamsungOLEDG6\`:

- `logs\app-YYYYMMDD.log`: runtime log
- `settings.json`: app settings
- `profiles.json`: profiles
- `oled-state.json`: OLED static-pixel statistics
- `icc\`: ICC backups

Only one instance can run at a time; launching it again brings the existing window to the front.

---

## 2. Monitor detection

On startup the app enumerates all monitors and prefers the Samsung G61SD whose EDID product code is 0x7779. Use the drop-down at the top to switch monitors and the Refresh button at the top right to re-read.

Everything shown comes from real EDID and system interfaces: model, serial number, manufacture date, panel size, EDID version, connection type, color depth, current resolution and refresh rate, HDR status and DDC/CI capabilities.

---

## 3. Display control (writable DDC/CI parameters)

Only parameters actually declared in the VCP capabilities string and verified as readable/writable are shown:

| Parameter | VCP | Measured range |
| --- | --- | --- |
| Brightness | 0x10 | 0–50 |
| Contrast | 0x12 | 0–50 |
| Sharpness | 0x87 | 0–20 |
| Red gain | 0x16 | 0–100 |
| Green gain | 0x18 | 0–100 |
| Blue gain | 0x1A | 0–100 |
| Color preset | 0x14 | 0x05 / 0x08 / 0x0B / 0x0C |
| Input source | 0x60 | 0x0F / 0x11 / 0x12 |

Slider changes are debounced for about 260 ms and written, then read back immediately for verification. Failures show the specific Win32 error code in the status bar.

The following features are not exposed over DDC/CI on this model; the app only provides OSD instructions and never fakes a slider:

- Saturation, Gamma, Black Equalizer
- Picture mode, Eye Saver, aspect ratio
- Response time / VRR / peak brightness

---

## 4. OLED protection

- **Protection score**: computed from how long static elements stay on screen, brightness level and HDR usage. The score reflects only session behavior observed by this app and is not a promise of panel lifespan.
- **Static pixel monitoring**: when the foreground window title barely changes within the threshold time, the frame counts as static and a reminder appears once the threshold is reached.
- **Taskbar mask**: a click-through mask sized to the monitor work area and the actual taskbar position, to reduce image retention from a persistent taskbar. Unavailable when the taskbar is set to auto-hide.
- **Panel refresh log**: record pixel refreshes manually to estimate the next suggested time.
- All statistics are stored in `oled-state.json` and can be backed up from Settings at any time.

---

## 5. Game optimization

Nine built-in presets: FPS, RPG, RTS, Competitive, Cinema, Everyday office, Reading and HDR gaming.

Each preset contains only genuinely writable channels (brightness, contrast, sharpness, color preset, refresh rate, HDR). Applying a preset writes and reads back each item; failures are listed in the status bar. Unsupported items never appear in a preset.

---

## 6. Refresh rate and resolution

The refresh-rate list is enumerated through the Windows display configuration API for modes supported by both GPU and monitor at the current resolution. On the test machine 60 / 120 / 240 Hz are available; 144 / 165 / 200 Hz are not declared by firmware or link, so they are marked "not supported" and cannot be selected.

If a switch fails, Windows restores the previous mode automatically. Some combinations are unavailable while HDR is on; turn HDR off first.

---

## 7. Color management

- **Hardware color preset**: writes VCP 0x14; the monitor's internal color processing changes accordingly.
- **RGB white balance**: adjusts 0x16 / 0x18 / 0x1A separately and reads back after writing.
- **ICC profiles**: lists every profile Windows has registered for this monitor; apply, import, back up and restore. Applying uses system WCS, not an app filter.
- **Color temperature / Gamma**: not readable over DDC/CI on this model; the app shows the OSD path instead.

---

## 8. Hardware monitor

Shows raw EDID information, current mode, HDR, VRR declarations, DDC/CI capabilities, brightness, color temperature, usage time, GPU and driver version, plus a per-code measured VCP table.

Notes:

- Codes marked "write-only" (0x02 / 0x04 / 0x05 / 0x06 / 0x08) are MCCS factory-reset style commands; the monitor returns no current value.
- Monitor usage time (0xB6) returns invalid small values such as 3/9 on this machine, so it is treated as untrustworthy and displayed as "not supported".
- The capabilities string comes from monitor firmware; entry counts can differ slightly by input or firmware version.
- "Copy diagnostics" generates a plain-text summary for bug reports.

---

## 9. Profiles

Each profile stores a set of genuinely writable parameters (brightness, contrast, sharpness, RGB, color preset, refresh rate, HDR, resolution). Create, apply, delete, export, import and restore defaults are supported.

With "auto-switch by app" enabled, the matching profile is applied when the specified process comes to the foreground. Only the foreground process name is read, never window contents.

---

## 10. Settings

- Interface language: Chinese / English. Switching takes effect immediately and is saved automatically; no restart needed.
- Appearance: Follow system / Light / Dark. With "Follow system", the app switches instantly when Windows changes theme.
- Start with Windows (per-user startup entry, no administrator rights required)
- Minimize to tray, close to tray
- Settings and profile backup / restore (one JSON package)
- OLED reminder thresholds and taskbar mask toggle
- Diagnostics, log directory, data directory

---

## 11. Known limits

1. With HDR on, the monitor takes over brightness and similar parameters; writes still execute but the visible change may be small.
2. The DDC/CI channel is slow; when dragging a slider quickly, the last write wins.
3. Monitor firmware occasionally returns truncated capability strings; the app reads multiple times and keeps the most complete result, which may still be shorter than the full list.
4. The app cannot perform vendor-only maintenance such as pixel refresh or firmware updates; it only explains the OSD path.
5. Uninstalling does not delete logs and settings under `%LOCALAPPDATA%\SamsungOLEDG6\`; remove them manually for a clean uninstall.

---

## 12. Uninstall

Settings → Apps → Installed apps → Samsung OLED G6 Control Center → Uninstall, or run `unins000.exe` in the install directory.
