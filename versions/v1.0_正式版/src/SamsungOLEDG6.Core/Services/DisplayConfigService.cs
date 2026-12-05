using System.Runtime.InteropServices;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;
using SamsungOLEDG6.Core.Models;
using static SamsungOLEDG6.Core.Interop.DisplayConfigApi;

namespace SamsungOLEDG6.Core.Services;

public sealed class CcdTarget
{
    public required string GdiDeviceName { get; init; }
    public DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY OutputTechnology { get; init; }
    public double RefreshHz { get; init; }
    public uint TargetId { get; init; }
    public NativeMethods.LUID AdapterId { get; init; }
    public string? FriendlyName { get; init; }
    public string? MonitorDevicePath { get; init; }
    public string? AdapterDevicePath { get; init; }
    public bool AdvancedColorSupported { get; init; }
    public bool AdvancedColorEnabled { get; init; }
    public uint BitsPerColorChannel { get; init; }
    public double? SdrWhiteLevelNits { get; init; }
    public ushort EdidManufacturerId { get; init; }
    public ushort EdidProductCode { get; init; }
}

/// <summary>
/// 基于 Windows Display Configuration API 的拓扑查询与 HDR 切换。
/// 这里的 HDR 操作是调用 Windows 官方接口切换系统 HDR 状态，不是软件模拟。
/// </summary>
public sealed class DisplayConfigService
{
    private readonly IAppLogger _log;

    public DisplayConfigService(IAppLogger log) => _log = log;

    public IReadOnlyList<CcdTarget> QueryActiveTargets()
    {
        var result = new List<CcdTarget>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var status = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS | QDC_VIRTUAL_MODE_AWARE, out var pathCount, out var modeCount);
            if (status != 0)
            {
                _log.Warn($"GetDisplayConfigBufferSizes 失败：{status}");
                return result;
            }

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            status = QueryDisplayConfig(
                QDC_ONLY_ACTIVE_PATHS | QDC_VIRTUAL_MODE_AWARE,
                ref pathCount,
                paths,
                ref modeCount,
                modes,
                IntPtr.Zero);

            if (status == 5) continue; // ERROR_INSUFFICIENT_BUFFER，重试
            if (status != 0)
            {
                _log.Warn($"QueryDisplayConfig 失败：{status}");
                return result;
            }

            foreach (var path in paths.Take((int)pathCount))
            {
                var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_SOURCE_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                        adapterId = path.sourceInfo.adapterId,
                        id = path.sourceInfo.id
                    }
                };

                if (DisplayConfigGetDeviceInfo(ref source) != 0) continue;

                var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };

                var targetOk = DisplayConfigGetDeviceInfo(ref target) == 0;

                var adapter = new DISPLAYCONFIG_ADAPTER_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_ADAPTER_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_ADAPTER_NAME>(),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };

                var adapterOk = DisplayConfigGetDeviceInfo(ref adapter) == 0;

                var color = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_ADVANCED_COLOR_INFO,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };

                var colorOk = DisplayConfigGetDeviceInfo(ref color) == 0;

                double? white = null;
                var sdr = new DISPLAYCONFIG_SDR_WHITE_LEVEL
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_SDR_WHITE_LEVEL,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SDR_WHITE_LEVEL>(),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };

                if (DisplayConfigGetDeviceInfo(ref sdr) == 0 && sdr.SDRWhiteLevel > 0)
                {
                    white = Math.Round(sdr.SDRWhiteLevel / 1000.0 * 80.0, 1);
                }

                result.Add(new CcdTarget
                {
                    GdiDeviceName = source.viewGdiDeviceName ?? string.Empty,
                    OutputTechnology = path.targetInfo.outputTechnology,
                    RefreshHz = Math.Round(path.targetInfo.refreshRate.Value, 3),
                    TargetId = path.targetInfo.id,
                    AdapterId = path.targetInfo.adapterId,
                    FriendlyName = targetOk ? target.monitorFriendlyDeviceName : null,
                    MonitorDevicePath = targetOk ? target.monitorDevicePath : null,
                    AdapterDevicePath = adapterOk ? adapter.adapterDevicePath : null,
                    AdvancedColorSupported = colorOk && color.AdvancedColorSupported,
                    AdvancedColorEnabled = colorOk && color.AdvancedColorEnabled,
                    BitsPerColorChannel = colorOk ? color.bitsPerColorChannel : 0,
                    SdrWhiteLevelNits = white,
                    EdidManufacturerId = targetOk ? target.edidManufactureId : (ushort)0,
                    EdidProductCode = targetOk ? target.edidProductCodeId : (ushort)0
                });
            }

            return result;
        }

        return result;
    }

    public bool SetHdr(string gdiDeviceName, bool enable, out string error)
    {
        error = string.Empty;
        var paths = QueryAllPaths();
        foreach (var path in paths)
        {
            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_SOURCE_NAME,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                    adapterId = path.sourceInfo.adapterId,
                    id = path.sourceInfo.id
                }
            };

            if (DisplayConfigGetDeviceInfo(ref source) != 0) continue;
            if (!string.Equals(source.viewGdiDeviceName, gdiDeviceName, StringComparison.OrdinalIgnoreCase)) continue;

            var info = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.GET_ADVANCED_COLOR_INFO,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(),
                    adapterId = path.targetInfo.adapterId,
                    id = path.targetInfo.id
                }
            };

            if (DisplayConfigGetDeviceInfo(ref info) != 0 || !info.AdvancedColorSupported)
            {
                error = "该显示器或显卡未报告支持 Windows 高级颜色（HDR）";
                return false;
            }

            var set = new DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_TYPE.SET_ADVANCED_COLOR_STATE,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SET_ADVANCED_COLOR_STATE>(),
                    adapterId = path.targetInfo.adapterId,
                    id = path.targetInfo.id
                }
            };
            set.Enable = enable;

            var status = DisplayConfigSetDeviceInfo(ref set);
            if (status != 0)
            {
                error = $"Windows 拒绝切换 HDR 状态（错误码 {status}）";
                _log.Warn(error);
                return false;
            }

            _log.Info($"已{(enable ? "开启" : "关闭")} {gdiDeviceName} 的 Windows HDR");
            return true;
        }

        error = $"未在显示拓扑中找到 {gdiDeviceName}";
        return false;
    }

    private static DISPLAYCONFIG_PATH_INFO[] QueryAllPaths()
    {
        var status = GetDisplayConfigBufferSizes(QDC_ALL_PATHS | QDC_VIRTUAL_MODE_AWARE, out var pathCount, out var modeCount);
        if (status != 0) return Array.Empty<DISPLAYCONFIG_PATH_INFO>();

        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        status = QueryDisplayConfig(QDC_ALL_PATHS | QDC_VIRTUAL_MODE_AWARE, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
        if (status != 0) return Array.Empty<DISPLAYCONFIG_PATH_INFO>();
        return paths.Take((int)pathCount).ToArray();
    }

    public static string DescribeOutputTechnology(MonitorConnectionKind kind) => kind switch
    {
        MonitorConnectionKind.Hdmi => "HDMI",
        MonitorConnectionKind.DisplayPort => "DisplayPort",
        _ => "未知"
    };

    public static MonitorConnectionKind MapTechnology(DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY tech) => tech switch
    {
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.HDMI => MonitorConnectionKind.Hdmi,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYPORT_EXTERNAL => MonitorConnectionKind.DisplayPort,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYPORT_EMBEDDED => MonitorConnectionKind.DisplayPort,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DVI => MonitorConnectionKind.Dvi,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.INTERNAL => MonitorConnectionKind.Internal,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.INDIRECT_WIRED => MonitorConnectionKind.Virtual,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.INDIRECT_VIRTUAL => MonitorConnectionKind.Virtual,
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.MIRACAST => MonitorConnectionKind.Virtual,
        _ => MonitorConnectionKind.Other
    };
}

