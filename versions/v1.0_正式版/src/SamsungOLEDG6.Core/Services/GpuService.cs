using System.Management;

namespace SamsungOLEDG6.Core.Services;

public sealed class GpuInfo
{
    public required string Name { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDate { get; init; }
    public string? PnpDeviceId { get; init; }
    public string? VideoProcessor { get; init; }
    public ulong? AdapterRamBytes { get; init; }
    public string? Status { get; init; }

    public string DriverVersionText => string.IsNullOrWhiteSpace(DriverVersion) ? "不支持读取" : DriverVersion!;
    public string DriverDateText => string.IsNullOrWhiteSpace(DriverDate) ? "不支持读取" : DriverDate!;

    public string MemoryText => AdapterRamBytes is > 0
        ? $"{AdapterRamBytes.Value / 1024.0 / 1024.0 / 1024.0:F1} GB"
        : "不支持读取";
}

/// <summary>
/// 显卡与驱动信息读取（WMI Win32_VideoController），并可通过 CCD 上报的适配器设备路径
/// 精确定位“驱动当前这块显示器的是哪张显卡”。
/// </summary>
public sealed class GpuService
{
    private IReadOnlyList<GpuInfo>? _cache;

    public IReadOnlyList<GpuInfo> GetGpus(bool refresh = false)
    {
        if (_cache is not null && !refresh) return _cache;

        var list = new List<GpuInfo>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DriverVersion, DriverDate, PNPDeviceID, VideoProcessor, AdapterRAM, Status FROM Win32_VideoController");

            foreach (ManagementObject obj in searcher.Get())
            {
                using (obj)
                {
                    var name = obj["Name"]?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    DateTime? date = null;
                    var raw = obj["DriverDate"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        try
                        {
                            date = ManagementDateTimeConverter.ToDateTime(raw);
                        }
                        catch
                        {
                            date = null;
                        }
                    }

                    ulong? ram = null;
                    if (obj["AdapterRAM"] is not null && ulong.TryParse(obj["AdapterRAM"]!.ToString(), out var bytes))
                    {
                        ram = bytes;
                    }

                    list.Add(new GpuInfo
                    {
                        Name = name!,
                        DriverVersion = obj["DriverVersion"]?.ToString(),
                        DriverDate = date?.ToString("yyyy-MM-dd"),
                        PnpDeviceId = obj["PNPDeviceID"]?.ToString(),
                        VideoProcessor = obj["VideoProcessor"]?.ToString(),
                        AdapterRamBytes = ram,
                        Status = obj["Status"]?.ToString()
                    });
                }
            }
        }
        catch
        {
            // WMI 不可用时由上层显示“不支持读取”
        }

        _cache = list;
        return list;
    }

    public GpuInfo? ResolveForAdapter(string? adapterDevicePath)
    {
        var gpus = GetGpus();
        if (gpus.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(adapterDevicePath))
        {
            var normalizedPath = Normalize(adapterDevicePath!);
            var match = gpus.FirstOrDefault(g =>
                g.PnpDeviceId is not null && normalizedPath.Contains(Normalize(g.PnpDeviceId), StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }

        return gpus.FirstOrDefault(g =>
            !g.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase) &&
            !g.Name.Contains("Basic", StringComparison.OrdinalIgnoreCase) &&
            !g.Name.Contains("Remote", StringComparison.OrdinalIgnoreCase) &&
            !g.Name.Contains("Mirror", StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string path) =>
        path.Replace(@"\\?\", string.Empty).Replace('#', '\\');
}
