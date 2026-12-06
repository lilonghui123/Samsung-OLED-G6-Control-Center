namespace SamsungOLEDG6.Core.Models;

/// <summary>
/// 从显示器 EDID 中解析出的真实硬件信息。所有字段均来自显示器上报的原始 EDID 数据，
/// 解析失败的字段保持为 null，绝不填猜测值。
/// </summary>
public sealed class EdidInfo
{
    public bool IsValid { get; init; }
    public string? FailureReason { get; init; }

    public string ManufacturerId { get; init; } = "未知";
    public string ManufacturerName { get; init; } = "未知";
    public int ProductCode { get; init; }
    public uint SerialNumber { get; init; }
    public string? SerialText { get; init; }
    public int WeekOfManufacture { get; init; }
    public int YearOfManufacture { get; init; }
    public string ManufactureDate =>
        YearOfManufacture > 1990
            ? (WeekOfManufacture is > 0 and < 54
                ? $"{YearOfManufacture} 年第 {WeekOfManufacture} 周"
                : $"{YearOfManufacture} 年")
            : "未知";

    public int VersionMajor { get; init; }
    public int VersionMinor { get; init; }
    public string EdidVersionText => IsValid ? $"EDID {VersionMajor}.{VersionMinor}" : "未知";

    public int WidthCm { get; init; }
    public int HeightCm { get; init; }
    public double DiagonalInch { get; init; }
    public double Gamma { get; init; }

    public string? MonitorName { get; init; }
    public string? SerialDescriptor { get; init; }

    /// <summary>EDID 数字输入接口类型（HDMI / DisplayPort / DVI），用于交叉验证实际连接接口。</summary>
    public string DigitalInterface { get; init; } = "未声明";

    /// <summary>EDID 声明的原生色深（6/8/10/12/14/16 bit），0 表示未声明。</summary>
    public int DigitalBitDepth { get; init; }

    public int? MinVerticalRate { get; init; }
    public int? MaxVerticalRate { get; init; }
    public int? MinHorizontalRate { get; init; }
    public int? MaxHorizontalRate { get; init; }
    public int? MaxPixelClockMHz { get; init; }

    public uint PreferredWidth { get; init; }
    public uint PreferredHeight { get; init; }
    public uint PreferredRefreshRate { get; init; }
    public string? PreferredModeText { get; init; }

    public bool HdrSupported { get; init; }
    public bool HdrSt2084 { get; init; }
    public bool HdrHlg { get; init; }
    public int? MaxLuminance { get; init; }
    public int? MaxFrameAverageLuminance { get; init; }
    public int? MinLuminance { get; init; }

    public bool ColorSrgb { get; init; }
    public bool ColorAdobeRgb { get; init; }
    public bool ColorBt2020 { get; init; }

    public bool HasCtaExtension { get; init; }

    /// <summary>EDID 中是否存在 AMD FreeSync / Adaptive-Sync 厂商数据块。</summary>
    public bool HasAdaptiveSyncVendorBlock { get; init; }

    /// <summary>EDID 是否声明了可变刷新范围（最小与最大垂直频率不同）。</summary>
    public bool HasVariableRefreshRange =>
        MinVerticalRate.HasValue && MaxVerticalRate.HasValue && MinVerticalRate != MaxVerticalRate;

    public string RefreshRangeText =>
        MinVerticalRate.HasValue && MaxVerticalRate.HasValue
            ? $"{MinVerticalRate} - {MaxVerticalRate} Hz"
            : "未声明";

    public string DiagonalText => DiagonalInch > 0 ? $"{DiagonalInch:F1} 英寸（{WidthCm}×{HeightCm} cm）" : "未知";

    public string ChromaticityText { get; init; } = "未知";

    public byte[] Raw { get; init; } = Array.Empty<byte>();

    public static EdidInfo Invalid(string reason) => new() { IsValid = false, FailureReason = reason };
}
