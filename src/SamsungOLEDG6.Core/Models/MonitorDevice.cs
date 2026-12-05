using SamsungOLEDG6.Core.Interop;

namespace SamsungOLEDG6.Core.Models;

public enum MonitorConnectionKind
{
    Unknown,
    Hdmi,
    DisplayPort,
    Dvi,
    Internal,
    Virtual,
    Other
}

/// <summary>
/// 一台物理显示器的真实状态快照。字段来源：
/// EDID（型号 / 序列号 / 能力）、Windows CCD（接口 / 刷新率 / HDR）、DDC/CI（VCP 能力）。
/// 读取失败的字段统一标记为“不支持读取”，不做任何推测填充。
/// </summary>
public sealed class MonitorDevice
{
    public required string GdiDeviceName { get; init; }
    public string? DeviceId { get; init; }
    public string? InstanceName { get; init; }
    public string AdapterGdiName { get; init; } = string.Empty;
    public string AdapterString { get; init; } = string.Empty;
    public string? AdapterDevicePath { get; init; }
    public bool IsPrimary { get; init; }
    public NativeMethods.RECT Bounds { get; init; }
    public IntPtr HMonitor { get; init; }
    public EdidInfo Edid { get; init; } = EdidInfo.Invalid("未读取");

    public MonitorConnectionKind ConnectionKind { get; init; } = MonitorConnectionKind.Unknown;
    public string ConnectionText => ConnectionKind switch
    {
        MonitorConnectionKind.Hdmi => "HDMI",
        MonitorConnectionKind.DisplayPort => "DisplayPort",
        MonitorConnectionKind.Dvi => "DVI",
        MonitorConnectionKind.Internal => "内置显示屏",
        MonitorConnectionKind.Virtual => "虚拟显示器",
        MonitorConnectionKind.Other => "其他接口",
        _ => "未知"
    };

    public uint CurrentWidth { get; init; }
    public uint CurrentHeight { get; init; }
    public uint CurrentRefreshRate { get; init; }
    public uint CurrentBitsPerPel { get; init; }

    public string ResolutionText => CurrentWidth > 0 ? $"{CurrentWidth} × {CurrentHeight}" : "不支持读取";
    public string RefreshText => CurrentRefreshRate > 0 ? $"{CurrentRefreshRate} Hz" : "不支持读取";

    public bool AdvancedColorSupported { get; init; }
    public bool AdvancedColorEnabled { get; init; }
    public uint BitsPerColorChannel { get; init; }
    public string HdrText => !AdvancedColorSupported
        ? "不支持"
        : AdvancedColorEnabled ? "已开启（HDR）" : "支持，未开启";

    public bool DdcAvailable { get; init; }
    public string DdcStatus { get; init; } = "未检测";

    public bool IsSamsung => string.Equals(Edid.ManufacturerId, "SAM", StringComparison.OrdinalIgnoreCase);

    /// <summary>型号显示名优先使用 EDID 描述符，其次使用 Windows 友好名称。</summary>
    public string? FriendlyName { get; init; }

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Edid.MonitorName)) return Edid.MonitorName!;
            if (!string.IsNullOrWhiteSpace(FriendlyName)) return FriendlyName!;
            return IsSamsung ? "Samsung 显示器" : "未识别显示器";
        }
    }

    public string SerialText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Edid.SerialText)) return Edid.SerialText!;
            if (Edid.SerialNumber != 0) return Edid.SerialNumber.ToString("X8");
            return "不支持读取";
        }
    }

    public string IdentityKey => $"{GdiDeviceName}|{Edid.ManufacturerId}{Edid.ProductCode:X4}|{SerialText}";

    public override string ToString() => $"{DisplayName} ({GdiDeviceName})";
}
