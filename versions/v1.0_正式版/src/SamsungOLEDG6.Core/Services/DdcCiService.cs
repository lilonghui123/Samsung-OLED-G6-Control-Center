using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.Core.Services;

/// <summary>VCP 码能力信息，完全来自显示器返回的 capabilities 字符串。</summary>
public sealed class VcpCapabilities
{
    public string? Raw { get; init; }
    public bool IsValid { get; init; }
    public string? Model { get; init; }
    public string? MccsVersion { get; init; }
    public string? Type { get; init; }
    public IReadOnlySet<byte> VcpCodes { get; init; } = new HashSet<byte>();
    public IReadOnlySet<byte> Commands { get; init; } = new HashSet<byte>();

    /// <summary>枚举型 VCP 的合法取值列表（来自能力字符串中的 14(05 08 0B 0C) 形式）。</summary>
    public IReadOnlyDictionary<byte, IReadOnlyList<byte>> EnumeratedValues { get; init; } =
        new Dictionary<byte, IReadOnlyList<byte>>();

    public bool Supports(byte code) => VcpCodes.Contains(code);

    public IReadOnlyList<byte> GetValues(byte code) =>
        EnumeratedValues.TryGetValue(code, out var list) ? list : Array.Empty<byte>();

    public static VcpCapabilities Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new VcpCapabilities { IsValid = false, Raw = raw };

        var codes = new HashSet<byte>();
        var commands = new HashSet<byte>();
        var values = new Dictionary<byte, IReadOnlyList<byte>>();

        var vcpBlock = ExtractBlock(raw, "vcp");
        if (vcpBlock is not null)
        {
            // 能力字符串在 vcp() 之后还有 mswhql()/asset_eep() 等块，这里截断，避免误解析
            foreach (var tail in new[] { "mswhql(", "mccs_ver(", "asset_eep(", "mpu_ver(" })
            {
                var cut = vcpBlock.IndexOf(tail, StringComparison.OrdinalIgnoreCase);
                if (cut > 0) vcpBlock = vcpBlock[..cut];
            }

            foreach (Match m in Regex.Matches(vcpBlock, @"(?<![0-9A-Fa-f])([0-9A-Fa-f]{2})(?:\(([^)]*)\))?"))
            {
                if (!byte.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var code))
                    continue;

                codes.Add(code);
                if (m.Groups[2].Success)
                {
                    var list = new List<byte>();
                    foreach (var token in m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (byte.TryParse(token, System.Globalization.NumberStyles.HexNumber, null, out var v))
                        {
                            list.Add(v);
                        }
                    }

                    if (list.Count > 0) values[code] = list;
                }
            }
        }

        var cmdBlock = ExtractBlock(raw, "cmds");
        if (cmdBlock is not null)
        {
            foreach (var token in cmdBlock.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (byte.TryParse(token, System.Globalization.NumberStyles.HexNumber, null, out var code))
                {
                    commands.Add(code);
                }
            }
        }

        return new VcpCapabilities
        {
            Raw = raw,
            IsValid = codes.Count > 0,
            Model = ExtractBlock(raw, "model")?.Trim(),
            MccsVersion = ExtractBlock(raw, "mccs_ver")?.Trim(),
            Type = ExtractBlock(raw, "type")?.Trim(),
            VcpCodes = codes,
            Commands = commands,
            EnumeratedValues = values
        };
    }

    /// <summary>按配对括号提取 block(...) 内容，可正确处理 vcp(14(05 08 0B 0C) ...) 这类嵌套。</summary>
    private static string? ExtractBlock(string raw, string key)
    {
        var idx = raw.IndexOf(key + "(", StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var start = idx + key.Length + 1;
        var depth = 1;
        for (var i = start; i < raw.Length; i++)
        {
            if (raw[i] == '(') depth++;
            else if (raw[i] == ')')
            {
                depth--;
                if (depth == 0) return raw[start..i];
            }
        }

        return null;
    }
}

public readonly record struct VcpReading(bool Supported, uint Current, uint Maximum, string? Error)
{
    public static VcpReading Unsupported(string? error = null) => new(false, 0, 0, error);
}

/// <summary>
/// 一台显示器的 DDC/CI 会话。持有物理显示器句柄，必须在用完后 Dispose。
/// 所有写入都遵循“先读取当前值与最大值 → 校验范围 → 再写入”的安全流程。
/// </summary>
public sealed class DdcSession : IDisposable
{
    private readonly IAppLogger _log;
    private readonly object _gate = new();
    private Dxva2Api.PHYSICAL_MONITOR[]? _monitors;

    internal DdcSession(IntPtr handle, string description, Dxva2Api.PHYSICAL_MONITOR[] monitors, IAppLogger log)
    {
        Handle = handle;
        Description = description;
        _monitors = monitors;
        _log = log;
    }

    public IntPtr Handle { get; }
    public string Description { get; }
    public bool IsOpen => Handle != IntPtr.Zero;
    public string? CapabilityString { get; private set; }
    public VcpCapabilities Capabilities { get; private set; } = VcpCapabilities.Parse(null);

    public bool LoadCapabilities(out string error)
    {
        error = string.Empty;
        if (!IsOpen)
        {
            error = "DDC/CI 句柄无效";
            return false;
        }

        // 显示器固件偶尔会返回被截断的能力字符串（VCP 数量会随机变少）。
        // 多次读取并保留最完整的一份，避免界面上的能力表每次启动都不一样。
        string? best = null;
        VcpCapabilities bestCaps = VcpCapabilities.Parse(null);
        var lastError = string.Empty;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt > 0) Thread.Sleep(600);

            if (!Dxva2Api.GetCapabilitiesStringLength(Handle, out var length) || length == 0)
            {
                lastError = $"读取能力字符串失败（Win32 错误码 {Marshal.GetLastWin32Error()}）";
                continue;
            }

            var buffer = new byte[length + 1];
            if (!Dxva2Api.CapabilitiesRequestAndCapabilitiesReply(Handle, buffer, length))
            {
                lastError = $"显示器未返回能力字符串（Win32 错误码 {Marshal.GetLastWin32Error()}）";
                continue;
            }

            var text = Encoding.ASCII.GetString(buffer).TrimEnd('\0', '\r', '\n', ' ');
            var caps = VcpCapabilities.Parse(text);
            if (!caps.IsValid)
            {
                lastError = "能力字符串中没有 VCP 列表（显示器可能仅支持有限 DDC/CI）";
                continue;
            }

            if (best is null || caps.VcpCodes.Count > bestCaps.VcpCodes.Count)
            {
                best = text;
                bestCaps = caps;
            }

            // 完整回复一定以 ')' 收尾且带 mccs_ver；满足条件即可提前结束
            if (text.EndsWith(')') && text.Contains("mccs_ver", StringComparison.OrdinalIgnoreCase)) break;
        }

        if (best is null)
        {
            error = string.IsNullOrEmpty(lastError) ? "读取能力字符串失败" : lastError;
            return false;
        }

        CapabilityString = best;
        Capabilities = bestCaps;
        return true;
    }

    public VcpReading Read(byte code)
    {
        if (!IsOpen) return VcpReading.Unsupported("DDC/CI 未连接");

        lock (_gate)
        {
            if (!Dxva2Api.GetVCPFeatureAndVCPFeatureReply(Handle, code, out _, out var current, out var maximum))
            {
                var err = Marshal.GetLastWin32Error();
                return VcpReading.Unsupported($"读取 0x{code:X2} 失败（错误码 {err}）");
            }

            return new VcpReading(true, current, maximum, null);
        }
    }

    public bool Write(byte code, uint value, out string error)
    {
        error = string.Empty;
        if (!IsOpen)
        {
            error = "DDC/CI 未连接";
            return false;
        }

        lock (_gate)
        {
            var before = Read(code);
            if (!before.Supported)
            {
                error = $"显示器未开放 VCP 0x{code:X2}，拒绝写入";
                return false;
            }

            var max = before.Maximum == 0 ? 100u : before.Maximum;
            if (value > max)
            {
                error = $"写入值 {value} 超出显示器允许范围（0 - {max}）";
                return false;
            }

            if (!Dxva2Api.SetVCPFeature(Handle, code, value))
            {
                error = $"写入 0x{code:X2} 失败（Win32 错误码 {Marshal.GetLastWin32Error()}）";
                _log.Warn(error);
                return false;
            }

            var after = Read(code);
            if (after.Supported && after.Current != value)
            {
                // 部分显示器采用渐变方式生效，允许一次短暂不一致，但需记录
                _log.Info($"VCP 0x{code:X2} 写入 {value} 后回读 {after.Current}（显示器可能正在渐变生效）");
            }

            return true;
        }
    }

    public void Dispose()
    {
        if (_monitors is { Length: > 0 })
        {
            try
            {
                Dxva2Api.DestroyPhysicalMonitors((uint)_monitors.Length, _monitors);
            }
            catch
            {
                // 忽略释放异常
            }

            _monitors = null;
        }
    }
}

/// <summary>DDC/CI 通道工厂。只通过 Windows 提供的 dxva2 接口访问显示器 VCP。</summary>
public sealed class DdcCiService
{
    private readonly IAppLogger _log;

    public DdcCiService(IAppLogger log) => _log = log;

    public DdcSession? TryOpen(IntPtr hMonitor, out string error)
    {
        error = string.Empty;
        if (hMonitor == IntPtr.Zero)
        {
            error = "无效的显示器句柄";
            return null;
        }

        // 释放上一个物理显示器句柄后，显示驱动需要一点时间回收，立即重开可能返回 0 个物理显示器。
        // 这里做短间隔重试，避免把“刚关闭过通道”误判成“不支持 DDC/CI”。
        uint count = 0;
        for (var attempt = 0; attempt < 12; attempt++)
        {
            if (Dxva2Api.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out count) && count > 0)
            {
                break;
            }

            if (attempt < 11) Thread.Sleep(130);
        }

        if (count == 0)
        {
            error = "系统未返回物理显示器（该接口可能不支持 DDC/CI，或为虚拟显示器）";
            return null;
        }

        var array = new Dxva2Api.PHYSICAL_MONITOR[count];
        if (!Dxva2Api.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, array))
        {
            error = $"获取物理显示器句柄失败（Win32 错误码 {Marshal.GetLastWin32Error()}）";
            return null;
        }

        var first = array[0];
        if (first.hPhysicalMonitor == IntPtr.Zero)
        {
            Dxva2Api.DestroyPhysicalMonitors(count, array);
            error = "物理显示器句柄为空";
            return null;
        }

        return new DdcSession(first.hPhysicalMonitor, first.szPhysicalMonitorDescription ?? string.Empty, array, _log);
    }
}
