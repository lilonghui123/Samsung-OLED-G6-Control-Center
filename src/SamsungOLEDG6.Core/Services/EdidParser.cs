using SamsungOLEDG6.Core.Models;

namespace SamsungOLEDG6.Core.Services;

/// <summary>
/// 严格按 VESA EDID 1.3 / 1.4 与 CTA-861 规范解析显示器 EDID。
/// 解析器为纯函数、全防御式实现：任何越界或非法数据都只会让对应字段保持“未知”，不会抛出异常。
/// </summary>
public static class EdidParser
{
    private static readonly Dictionary<string, string> VendorNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SAM"] = "Samsung Electronics（三星）",
        ["HKC"] = "HKC（惠科）",
        ["DEL"] = "Dell（戴尔）",
        ["GSM"] = "LG Electronics",
        ["AUS"] = "ASUS（华硕）",
        ["ACR"] = "Acer（宏碁）",
        ["BNQ"] = "BenQ（明基）",
        ["VSC"] = "ViewSonic（优派）",
        ["MSI"] = "MSI（微星）",
        ["GBT"] = "GIGABYTE（技嘉）",
        ["AOC"] = "AOC",
        ["PHL"] = "Philips（飞利浦）",
        ["LEN"] = "Lenovo（联想）",
        ["HPN"] = "HP（惠普）"
    };

    public static EdidInfo Parse(byte[]? edid)
    {
        if (edid is null || edid.Length < 128)
        {
            return EdidInfo.Invalid("未读取到 EDID 数据（长度不足 128 字节）");
        }

        if (edid[0] != 0x00 || edid[1] != 0xFF || edid[2] != 0xFF || edid[3] != 0xFF ||
            edid[4] != 0xFF || edid[5] != 0xFF || edid[6] != 0xFF || edid[7] != 0x00)
        {
            return EdidInfo.Invalid("EDID 头校验失败（不是有效的 EDID 数据块）");
        }

        try
        {
            var mfgId = DecodeManufacturer(edid[8], edid[9]);
            var productCode = edid[10] | (edid[11] << 8);
            var serial = (uint)(edid[12] | (edid[13] << 8) | (edid[14] << 16) | (edid[15] << 24));
            var week = edid[16] == 0xFF ? 0 : edid[16];
            var year = edid[17] == 0xFF ? 0 : 1990 + edid[17];
            var version = edid[18];
            var revision = edid[19];

            var input = edid[20];
            var isDigital = (input & 0x80) != 0;
            var bitDepth = 0;
            var interfaceType = "未声明";
            if (isDigital)
            {
                bitDepth = ((input >> 4) & 0x07) switch
                {
                    0 => 0,
                    1 => 6,
                    2 => 8,
                    3 => 10,
                    4 => 12,
                    5 => 14,
                    6 => 16,
                    _ => 0
                };

                interfaceType = (input & 0x0F) switch
                {
                    1 => "DVI",
                    2 => "HDMI",
                    3 => "HDMI",
                    4 => "MDDI",
                    5 => "DisplayPort",
                    _ => "数字接口（类型未声明）"
                };
            }
            else
            {
                interfaceType = "模拟 VGA";
            }

            var widthCm = edid[21];
            var heightCm = edid[22];
            var gamma = edid[23] == 0xFF ? 0 : (edid[23] + 100) / 100.0;
            var diagonal = widthCm > 0 && heightCm > 0
                ? Math.Sqrt(widthCm * widthCm + heightCm * heightCm) / 2.54
                : 0;

            var chroma = ReadChromaticity(edid);

            string? monitorName = null;
            string? serialText = null;
            int? minV = null, maxV = null, minH = null, maxH = null, maxClock = null;
            uint prefW = 0, prefH = 0, prefHz = 0;

            for (var i = 0; i < 4; i++)
            {
                var off = 54 + i * 18;
                var clock = edid[off] | (edid[off + 1] << 8);
                if (clock == 0)
                {
                    var tag = edid[off + 3];
                    switch (tag)
                    {
                        case 0xFC:
                            monitorName = ReadDescriptorString(edid, off + 5, 13);
                            break;
                        case 0xFF:
                            serialText = ReadDescriptorString(edid, off + 5, 13);
                            break;
                        case 0xFD:
                            minV = edid[off + 5];
                            maxV = edid[off + 6];
                            minH = edid[off + 7];
                            maxH = edid[off + 8];
                            maxClock = edid[off + 9] * 10;
                            break;
                        case 0xFE:
                            // ASCII 字符串描述符，部分机型用于写入型号说明，不覆盖显示器名称
                            break;
                    }
                }
                else if (i == 0)
                {
                    // 首个详细时序描述符（DTD）：字节 4 / 7 的高 4 位分别存放水平 / 垂直有效像素的高位
                    var hActive = edid[off + 2] | ((edid[off + 4] & 0xF0) << 4);
                    var hBlank = edid[off + 3] | ((edid[off + 4] & 0x0F) << 8);
                    var vActive = edid[off + 5] | ((edid[off + 7] & 0xF0) << 4);
                    var vBlank = edid[off + 6] | ((edid[off + 7] & 0x0F) << 8);
                    var total = (hActive + hBlank) * (vActive + vBlank);
                    var hz = total > 0 ? (uint)Math.Round(clock * 10000.0 / total) : 0;
                    prefW = (uint)hActive;
                    prefH = (uint)vActive;
                    prefHz = hz;
                }
            }

            var cta = ParseCtaExtension(edid);

            return new EdidInfo
            {
                IsValid = true,
                ManufacturerId = mfgId,
                ManufacturerName = VendorNames.TryGetValue(mfgId, out var name) ? name : mfgId,
                ProductCode = productCode,
                SerialNumber = serial,
                SerialText = serialText,
                WeekOfManufacture = week,
                YearOfManufacture = year,
                VersionMajor = version,
                VersionMinor = revision,
                WidthCm = widthCm,
                HeightCm = heightCm,
                DiagonalInch = diagonal,
                Gamma = gamma,
                MonitorName = monitorName,
                SerialDescriptor = serialText,
                DigitalInterface = interfaceType,
                DigitalBitDepth = bitDepth,
                MinVerticalRate = minV,
                MaxVerticalRate = maxV,
                MinHorizontalRate = minH,
                MaxHorizontalRate = maxH,
                MaxPixelClockMHz = maxClock,
                PreferredWidth = prefW,
                PreferredHeight = prefH,
                PreferredRefreshRate = prefHz,
                PreferredModeText = prefW > 0 ? $"{prefW} × {prefH} @ {prefHz} Hz" : null,
                HasCtaExtension = cta.Present,
                HdrSupported = cta.HdrSupported,
                HdrSt2084 = cta.St2084,
                HdrHlg = cta.Hlg,
                MaxLuminance = cta.MaxLuminance,
                MaxFrameAverageLuminance = cta.MaxFrameAvgLuminance,
                MinLuminance = cta.MinLuminance,
                ColorSrgb = cta.Srgb,
                ColorAdobeRgb = cta.AdobeRgb,
                ColorBt2020 = cta.Bt2020,
                HasAdaptiveSyncVendorBlock = cta.AdaptiveSync,
                ChromaticityText =
                    $"R({chroma.rx:F3},{chroma.ry:F3}) G({chroma.gx:F3},{chroma.gy:F3}) B({chroma.bx:F3},{chroma.by:F3}) W({chroma.wx:F3},{chroma.wy:F3})",
                Raw = edid
            };
        }
        catch (Exception ex)
        {
            return EdidInfo.Invalid($"EDID 解析异常：{ex.Message}");
        }
    }

    private static (double rx, double ry, double gx, double gy, double bx, double by, double wx, double wy) ReadChromaticity(byte[] e)
    {
        var b25 = e[25];
        var b26 = e[26];
        double rx = ((e[27] << 2) | ((b25 >> 6) & 0x03)) / 1024.0;
        double ry = ((e[28] << 2) | ((b25 >> 4) & 0x03)) / 1024.0;
        double gx = ((e[29] << 2) | ((b25 >> 2) & 0x03)) / 1024.0;
        double gy = ((e[30] << 2) | (b25 & 0x03)) / 1024.0;
        double bx = ((e[31] << 2) | ((b26 >> 6) & 0x03)) / 1024.0;
        double by = ((e[32] << 2) | ((b26 >> 4) & 0x03)) / 1024.0;
        double wx = ((e[33] << 2) | ((b26 >> 2) & 0x03)) / 1024.0;
        double wy = ((e[34] << 2) | (b26 & 0x03)) / 1024.0;
        return (rx, ry, gx, gy, bx, by, wx, wy);
    }

    private static string DecodeManufacturer(byte hi, byte lo)
    {
        var v = (hi << 8) | lo;
        var c1 = (char)(((v >> 10) & 0x1F) + 'A' - 1);
        var c2 = (char)(((v >> 5) & 0x1F) + 'A' - 1);
        var c3 = (char)((v & 0x1F) + 'A' - 1);
        var text = $"{c1}{c2}{c3}";
        return text.All(char.IsLetter) ? text : "未知";
    }

    private static string? ReadDescriptorString(byte[] e, int offset, int length)
    {
        if (offset + length > e.Length) return null;
        var chars = new List<char>();
        for (var i = 0; i < length; i++)
        {
            var b = e[offset + i];
            if (b == 0x0A || b == 0x00) break;
            chars.Add((char)b);
        }

        var s = new string(chars.ToArray()).Trim();
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }

    private readonly record struct CtaResult(
        bool Present,
        bool HdrSupported,
        bool St2084,
        bool Hlg,
        int? MaxLuminance,
        int? MaxFrameAvgLuminance,
        int? MinLuminance,
        bool Srgb,
        bool AdobeRgb,
        bool Bt2020,
        bool AdaptiveSync);

    private static CtaResult ParseCtaExtension(byte[] e)
    {
        var none = new CtaResult(false, false, false, false, null, null, null, false, false, false, false);
        if (e.Length < 256 || e[128] != 0x02) return none;

        var revision = e[129];
        var dtdOffset = e[130];
        var end = dtdOffset == 0 ? 127 : Math.Min((int)dtdOffset, 127);
        var present = true;

        var hdr = false;
        var st2084 = false;
        var hlg = false;
        int? maxLum = null, maxFal = null, minLum = null;
        var srgb = false;
        var adobe = false;
        var bt2020 = false;
        var adaptive = false;

        var pos = 132;
        while (pos < 128 + end)
        {
            var header = e[pos];
            var tag = header >> 5;
            var len = header & 0x1F;
            var dataStart = pos + 1;
            if (dataStart + len > 128 + end) break;

            switch (tag)
            {
                case 3 when len >= 3:
                {
                    var oui = e[dataStart] | (e[dataStart + 1] << 8) | (e[dataStart + 2] << 16);
                    // AMD FreeSync / Adaptive-Sync 厂商块
                    if (oui == 0x00001A) adaptive = true;
                    // NVIDIA G-SYNC 厂商块
                    if (oui == 0x00044B) adaptive = true;
                    break;
                }
                case 6 when len >= 1:
                {
                    // CTA 标签 6 为保留块，HDR 静态元数据位于扩展块（标签 7 + 扩展标签 6），此处忽略
                    break;
                }
                case 7 when len >= 1:
                {
                    var extTag = e[dataStart];
                    if (extTag == 0x05 && len >= 2)
                    {
                        var flags = e[dataStart + 1];
                        srgb = (flags & 0x04) != 0;
                        adobe = (flags & 0x08) != 0;
                        bt2020 = (flags & 0x80) != 0;
                    }
                    else if (extTag == 0x06 && len >= 2)
                    {
                        // HDR 静态元数据扩展块：EOTF 标志 + 静态元数据描述符 + 亮度值
                        var eotf = e[dataStart + 1];
                        hdr = true;
                        st2084 = (eotf & 0x04) != 0;
                        hlg = (eotf & 0x08) != 0;
                        if (len >= 3 && (e[dataStart + 2] & 0x01) != 0 && len >= 6)
                        {
                            var max = e[dataStart + 3];
                            var fal = e[dataStart + 4];
                            var min = e[dataStart + 5];
                            if (max > 0) maxLum = max;
                            if (fal > 0) maxFal = fal;
                            if (min > 0) minLum = min;
                        }
                    }

                    break;
                }
            }

            pos = dataStart + len;
        }

        return new CtaResult(present, hdr, st2084, hlg, maxLum, maxFal, minLum, srgb, adobe, bt2020, adaptive);
    }
}
