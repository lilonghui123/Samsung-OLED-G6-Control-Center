using System.Runtime.InteropServices;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;
using static SamsungOLEDG6.Core.Interop.GdiApi;

namespace SamsungOLEDG6.Core.Services;

public sealed record DisplayMode(uint Width, uint Height, uint RefreshRate, uint BitsPerPel)
{
    public string Text => $"{Width} × {Height} @ {RefreshRate} Hz";
}

public sealed record ModeChangeResult(bool Success, string Message);

/// <summary>
/// 分辨率与刷新率管理。只枚举显卡驱动 + 显示器真实支持的显示模式，
/// 切换前强制 CDS_TEST 验证，失败则保持原状态。
/// </summary>
public sealed class DisplayModeService
{
    private readonly IAppLogger _log;

    public DisplayModeService(IAppLogger log) => _log = log;

    public IReadOnlyList<DisplayMode> GetSupportedModes(string gdiDeviceName)
    {
        var set = new Dictionary<string, DisplayMode>(StringComparer.Ordinal);
        var index = 0;
        while (true)
        {
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettingsEx(gdiDeviceName, index, ref dm, 0)) break;
            index++;

            if (dm.dmPelsWidth < 640 || dm.dmPelsHeight < 480) continue;
            if (dm.dmDisplayFrequency < 30) continue;

            var mode = new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency, dm.dmBitsPerPel);
            // 同一分辨率与刷新率保留色深最高的模式
            if (!set.TryGetValue($"{mode.Width}x{mode.Height}@{mode.RefreshRate}", out var existing) ||
                mode.BitsPerPel > existing.BitsPerPel)
            {
                set[$"{mode.Width}x{mode.Height}@{mode.RefreshRate}"] = mode;
            }
        }

        return set.Values
            .OrderByDescending(m => m.Width * m.Height)
            .ThenByDescending(m => m.RefreshRate)
            .ThenByDescending(m => m.BitsPerPel)
            .ToList();
    }

    public IReadOnlyList<uint> GetSupportedRefreshRates(string gdiDeviceName, uint width, uint height)
    {
        return GetSupportedModes(gdiDeviceName)
            .Where(m => m.Width == width && m.Height == height)
            .Select(m => m.RefreshRate)
            .Distinct()
            .OrderBy(x => x)
            .ToList();
    }

    public ModeChangeResult SetMode(string gdiDeviceName, uint width, uint height, uint refreshRate)
    {
        var modes = GetSupportedModes(gdiDeviceName)
            .Where(m => m.Width == width && m.Height == height && m.RefreshRate == refreshRate)
            .OrderByDescending(m => m.BitsPerPel)
            .ToList();

        if (modes.Count == 0)
        {
            return new ModeChangeResult(false,
                $"显示器不支持 {width} × {height} @ {refreshRate} Hz。请在支持的刷新率列表中选择。");
        }

        // 重新用完整 DEVMODE 枚举取得匹配项，确保所有字段（时序、色深）与驱动一致
        var target = new DEVMODE();
        var found = false;
        var index = 0;
        while (true)
        {
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettingsEx(gdiDeviceName, index, ref dm, 0)) break;
            index++;
            if (dm.dmPelsWidth == width && dm.dmPelsHeight == height && dm.dmDisplayFrequency == refreshRate)
            {
                if (!found || dm.dmBitsPerPel > target.dmBitsPerPel)
                {
                    target = dm;
                    found = true;
                }
            }
        }

        if (!found)
        {
            return new ModeChangeResult(false, "未能从驱动中取得该模式的完整参数");
        }

        var testResult = ChangeDisplaySettingsEx(gdiDeviceName, ref target, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (testResult != DISP_CHANGE_SUCCESSFUL)
        {
            var reason = DescribeResult(testResult);
            _log.Warn($"模式测试失败：{width}x{height}@{refreshRate} -> {reason}");
            return new ModeChangeResult(false, $"该模式无法应用：{reason}");
        }

        var applyResult = ChangeDisplaySettingsEx(gdiDeviceName, ref target, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        if (applyResult != DISP_CHANGE_SUCCESSFUL)
        {
            var reason = DescribeResult(applyResult);
            _log.Error($"模式切换失败：{width}x{height}@{refreshRate} -> {reason}");
            return new ModeChangeResult(false, $"切换失败：{reason}");
        }

        _log.Info($"已切换显示模式：{width} × {height} @ {refreshRate} Hz");
        return new ModeChangeResult(true, $"已切换到 {width} × {height} @ {refreshRate} Hz");
    }

    private static string DescribeResult(int code) => code switch
    {
        0 => "成功",
        1 => "设备模式已更改但需要重启",
        -1 => "显示驱动返回 BADMODE（模式不被支持）",
        -2 => "显示驱动返回 BADMODE（模式不被支持）",
        -3 => "驱动的注册表写入失败",
        -4 => "显示模式不可用（BADMODE）",
        -5 => "无法写入显示设置",
        -6 => "显示模式无效（BADMODE）",
        -7 => "显示模式不受支持（BADMODE）",
        -8 => "切换失败，请检查显卡驱动",
        _ => $"错误码 {code}"
    };
}
