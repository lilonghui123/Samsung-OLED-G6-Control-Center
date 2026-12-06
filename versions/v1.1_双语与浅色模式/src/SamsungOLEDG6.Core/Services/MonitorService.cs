using System.Runtime.InteropServices;
using Microsoft.Win32;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;
using SamsungOLEDG6.Core.Models;
using static SamsungOLEDG6.Core.Interop.NativeMethods;

namespace SamsungOLEDG6.Core.Services;

/// <summary>
/// 显示器识别服务：枚举系统全部显示器，读取 EDID、连接接口、当前模式、HDR 与 DDC/CI 状态。
/// 数据来源全部为 Windows 公开接口；任何读不到的字段都保持“不支持读取”。
/// </summary>
public sealed class MonitorService
{
    private const uint DISPLAY_DEVICE_ACTIVE = 0x00000001;
    private const uint DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;

    private readonly IAppLogger _log;
    private readonly DisplayConfigService _ccd;
    private readonly DdcCiService _ddc;
    private readonly Dictionary<string, (DateTime At, string Status, VcpCapabilities Caps)> _ddcCache = new();

    public MonitorService(IAppLogger log)
    {
        _log = log;
        _ccd = new DisplayConfigService(log);
        _ddc = new DdcCiService(log);
    }

    public DisplayConfigService DisplayConfig => _ccd;

    public DdcSession? OpenDdc(MonitorDevice monitor, out string error) => _ddc.TryOpen(monitor.HMonitor, out error);

    public IReadOnlyList<MonitorDevice> EnumerateMonitors(bool forceDdcProbe = false)
    {
        var result = new List<MonitorDevice>();
        var ccdTargets = _ccd.QueryActiveTargets();

        foreach (var gdi in EnumerateGdiMonitors())
        {
            try
            {
                var ccd = ccdTargets.FirstOrDefault(t =>
                    string.Equals(t.GdiDeviceName, gdi.DeviceName, StringComparison.OrdinalIgnoreCase));

                var monitorDevice = FindMonitorDisplayDevice(gdi.DeviceName);
                var instanceName = ExtractInstanceName(monitorDevice?.DeviceID);
                var edidBytes = ReadEdidBytes(instanceName);
                var edid = EdidParser.Parse(edidBytes);

                var mode = GetCurrentMode(gdi.DeviceName);

                var (ddcOk, ddcStatus, caps) = ProbeDdc(gdi.Handle, gdi.DeviceName, forceDdcProbe);

                var kind = ccd is not null
                    ? DisplayConfigService.MapTechnology(ccd.OutputTechnology)
                    : MonitorConnectionKind.Unknown;

                result.Add(new MonitorDevice
                {
                    GdiDeviceName = gdi.DeviceName,
                    DeviceId = monitorDevice?.DeviceID,
                    InstanceName = instanceName,
                    AdapterGdiName = gdi.AdapterName,
                    AdapterString = gdi.AdapterString,
                    AdapterDevicePath = ccd?.AdapterDevicePath,
                    IsPrimary = gdi.Primary,
                    Bounds = gdi.Bounds,
                    HMonitor = gdi.Handle,
                    Edid = edid,
                    ConnectionKind = kind,
                    CurrentWidth = mode.Width,
                    CurrentHeight = mode.Height,
                    CurrentRefreshRate = mode.Refresh,
                    CurrentBitsPerPel = mode.BitsPerPel,
                    AdvancedColorSupported = ccd?.AdvancedColorSupported ?? false,
                    AdvancedColorEnabled = ccd?.AdvancedColorEnabled ?? false,
                    BitsPerColorChannel = ccd?.BitsPerColorChannel ?? 0,
                    DdcAvailable = ddcOk,
                    DdcStatus = ddcStatus,
                    FriendlyName = ccd?.FriendlyName ?? monitorDevice?.DeviceString
                });
            }
            catch (Exception ex)
            {
                _log.Error($"枚举显示器 {gdi.DeviceName} 时发生异常", ex);
            }
        }

        return result;
    }

    public VcpCapabilities GetCapabilities(string gdiDeviceName)
    {
        return _ddcCache.TryGetValue(gdiDeviceName, out var entry)
            ? entry.Caps
            : VcpCapabilities.Parse(null);
    }

    private (bool ok, string status, VcpCapabilities caps) ProbeDdc(IntPtr hMonitor, string deviceName, bool force)
    {
        if (!force && _ddcCache.TryGetValue(deviceName, out var cached) &&
            DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(2))
        {
            return (cached.Caps is { IsValid: true }, cached.Status, cached.Caps);
        }

        using var session = _ddc.TryOpen(hMonitor, out var openError);
        if (session is null)
        {
            var status = $"不可用：{openError}";
            _ddcCache[deviceName] = (DateTime.UtcNow, status, VcpCapabilities.Parse(null));
            return (false, status, VcpCapabilities.Parse(null));
        }

        var loaded = session.LoadCapabilities(out var capError);
        var caps = session.Capabilities;

        // 能力字符串读不到时，再用亮度通道做一次通信验证
        var brightnessTest = session.Read(0x10);
        var statusText = loaded
            ? $"可用（MCCS {caps.MccsVersion ?? "未知"}，{caps.VcpCodes.Count} 个 VCP 参数）"
            : brightnessTest.Supported
                ? "可用（未返回能力列表，仅能读取基础参数）"
                : $"不可用：{capError}";

        var ok = loaded || brightnessTest.Supported;
        _ddcCache[deviceName] = (DateTime.UtcNow, statusText, caps);
        _log.Info($"{deviceName} DDC/CI 状态：{statusText}");
        return (ok, statusText, caps);
    }

    // ------------------------------------------------------------------
    // 底层枚举
    // ------------------------------------------------------------------

    private sealed record GdiMonitor(string DeviceName, string AdapterName, string AdapterString, RECT Bounds, IntPtr Handle, bool Primary);

    private List<GdiMonitor> EnumerateGdiMonitors()
    {
        var list = new List<GdiMonitor>();

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(hMon, ref info))
            {
                var adapter = FindAdapterForMonitor(info.szDevice);
                list.Add(new GdiMonitor(
                    info.szDevice,
                    adapter?.DeviceName ?? string.Empty,
                    adapter?.DeviceString ?? string.Empty,
                    info.rcMonitor,
                    hMon,
                    (info.dwFlags & MONITORINFOF_PRIMARY) != 0));
            }

            return true;
        }, IntPtr.Zero);

        return list;
    }

    private static DISPLAY_DEVICE? FindAdapterForMonitor(string gdiDeviceName)
    {
        for (uint i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
            if (!string.Equals(dd.DeviceName, gdiDeviceName, StringComparison.OrdinalIgnoreCase)) continue;

            for (uint j = 0; ; j++)
            {
                var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(dd.DeviceName, j, ref mon, 0)) break;
                if ((mon.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0)
                {
                    return dd;
                }
            }

            return dd;
        }

        return null;
    }

    private static DISPLAY_DEVICE? FindMonitorDisplayDevice(string gdiDeviceName)
    {
        for (uint j = 0; ; j++)
        {
            var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(gdiDeviceName, j, ref mon, EDD_GET_DEVICE_INTERFACE_NAME)) break;
            if ((mon.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0 && !string.IsNullOrWhiteSpace(mon.DeviceID))
            {
                return mon;
            }
        }

        return null;
    }

    private static string? ExtractInstanceName(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;
        var cleaned = deviceId.Trim();
        if (cleaned.StartsWith(@"\\?\")) cleaned = cleaned[4..];
        var parts = cleaned.Split('#');
        if (parts.Length < 3) return null;
        return $"{parts[0]}\\{parts[1]}\\{parts[2]}";
    }

    private byte[]? ReadEdidBytes(string? instanceName)
    {
        if (string.IsNullOrWhiteSpace(instanceName)) return null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\{instanceName}\Device Parameters");
            if (key?.GetValue("EDID") is byte[] bytes && bytes.Length >= 128)
            {
                return bytes;
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"读取 EDID 失败（{instanceName}）：{ex.Message}");
        }

        return null;
    }

    public sealed record CurrentMode(uint Width, uint Height, uint Refresh, uint BitsPerPel);

    public CurrentMode GetCurrentMode(string gdiDeviceName)
    {
        var dm = new GdiApi.DEVMODE { dmSize = (ushort)Marshal.SizeOf<GdiApi.DEVMODE>() };
        if (GdiApi.EnumDisplaySettingsEx(gdiDeviceName, GdiApi.ENUM_CURRENT_SETTINGS, ref dm, 0))
        {
            return new CurrentMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency, dm.dmBitsPerPel);
        }

        return new CurrentMode(0, 0, 0, 0);
    }
}
