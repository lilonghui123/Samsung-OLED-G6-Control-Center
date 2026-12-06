using System.Text;
using SamsungOLEDG6.Core.Logging;
using SamsungOLEDG6.Core.Services;

Console.OutputEncoding = Encoding.UTF8;
var logger = new FileLogger();
var monitorService = new MonitorService(logger);
var modeService = new DisplayModeService(logger);
var gpuService = new GpuService();

Console.WriteLine("========== 显示器枚举 ==========");
var monitors = monitorService.EnumerateMonitors(forceDdcProbe: true);
foreach (var m in monitors)
{
    Console.WriteLine($"GDI        : {m.GdiDeviceName}  Primary={m.IsPrimary}  Adapter={m.AdapterString}");
    Console.WriteLine($"名称       : {m.DisplayName}");
    Console.WriteLine($"厂商       : {m.Edid.ManufacturerName} ({m.Edid.ManufacturerId})  产品码 0x{m.Edid.ProductCode:X4}");
    Console.WriteLine($"序列号     : {m.SerialText}");
    Console.WriteLine($"生产日期   : {m.Edid.ManufactureDate}   {m.Edid.EdidVersionText}");
    Console.WriteLine($"尺寸       : {m.Edid.DiagonalText}  EDID 色深: {m.Edid.DigitalBitDepth} bit");
    Console.WriteLine($"接口(CCD)  : {m.ConnectionText}   EDID 声明: {m.Edid.DigitalInterface}");
    Console.WriteLine($"当前模式   : {m.ResolutionText} @ {m.RefreshText}  {m.CurrentBitsPerPel}bit");
    Console.WriteLine($"HDR        : {m.HdrText}  (支持={m.AdvancedColorSupported}, 开启={m.AdvancedColorEnabled}, bpc={m.BitsPerColorChannel})");
    Console.WriteLine($"刷新范围   : {m.Edid.RefreshRangeText}  自适应同步声明={m.Edid.HasAdaptiveSyncVendorBlock}");
    Console.WriteLine($"首选模式   : {m.Edid.PreferredModeText}");
    Console.WriteLine($"色域声明   : sRGB={m.Edid.ColorSrgb} AdobeRGB={m.Edid.ColorAdobeRgb} BT2020={m.Edid.ColorBt2020}");
    Console.WriteLine($"HDR静态元数据: max={m.Edid.MaxLuminance} fal={m.Edid.MaxFrameAverageLuminance} min={m.Edid.MinLuminance}");
    Console.WriteLine($"DDC/CI     : {(m.DdcAvailable ? "OK" : "FAIL")} - {m.DdcStatus}");
    Console.WriteLine($"色度       : {m.Edid.ChromaticityText}");
    var gpu = gpuService.ResolveForAdapter(m.AdapterDevicePath);
    Console.WriteLine($"显卡       : {gpu?.Name ?? "未知"}  驱动 {gpu?.DriverVersionText ?? "-"}");
    Console.WriteLine();
}

var samsung = monitors.FirstOrDefault(m => m.IsSamsung);
if (samsung is null)
{
    Console.WriteLine("未找到 Samsung 显示器");
    return;
}

Console.WriteLine("========== 支持的模式 (2560x1440) ==========");
var refresh = modeService.GetSupportedRefreshRates(samsung.GdiDeviceName, 2560, 1440);
Console.WriteLine(string.Join(", ", refresh.Select(r => r + "Hz")));

Console.WriteLine();
Console.WriteLine("========== 全部支持的分辨率 ==========");
foreach (var g in modeService.GetSupportedModes(samsung.GdiDeviceName).GroupBy(m => (m.Width, m.Height)))
{
    Console.WriteLine($"{g.Key.Width}x{g.Key.Height}: {string.Join(",", g.Select(x => x.RefreshRate).OrderBy(x => x))}");
}

Console.WriteLine();
Console.WriteLine("========== DDC/CI 能力 ==========");
using var session = monitorService.OpenDdc(samsung, out var err);
if (session is null)
{
    Console.WriteLine($"打开 DDC 失败: {err}");
    return;
}

session.LoadCapabilities(out var capErr);
Console.WriteLine($"Capabilities: {session.CapabilityString ?? capErr}");
Console.WriteLine($"MCCS 版本: {session.Capabilities.MccsVersion}  型号: {session.Capabilities.Model}  类型: {session.Capabilities.Type}");
Console.WriteLine($"VCP 码: {string.Join(" ", session.Capabilities.VcpCodes.OrderBy(x => x).Select(c => c.ToString("X2")))}");
Console.WriteLine($"命令码: {string.Join(" ", session.Capabilities.Commands.OrderBy(x => x).Select(c => c.ToString("X2")))}");
foreach (var kv in session.Capabilities.EnumeratedValues) Console.WriteLine($"  0x{kv.Key:X2} 可选值: {string.Join(",", kv.Value.Select(v => v.ToString("X2")))}");

Console.WriteLine();
Console.WriteLine("========== VCP 逐项读取 ==========");
var known = new (byte Code, string Name)[]
{
    (0x02, "New Control Value"), (0x10, "亮度"), (0x12, "对比度"), (0x14, "颜色预设/色温"),
    (0x16, "红增益"), (0x18, "绿增益"), (0x1A, "蓝增益"), (0x52, "Active Control"),
    (0x60, "输入源"), (0x62, "音量"), (0x6C, "显示应用"), (0x6E, "?"),
    (0x70, "?"), (0x86, "显示缩放"), (0x87, "锐度"), (0x8A, "饱和度"),
    (0x8D, "?"), (0xAC, "水平频率"), (0xAE, "垂直频率"), (0xB6, "使用时间"),
    (0xC0, "?"), (0xC6, "?"), (0xC8, "?"), (0xC9, "?"), (0xCA, "OSD 锁定"),
    (0xD6, "电源模式"), (0xDF, "VCP 版本"), (0xE0, "?"), (0xE1, "?"), (0xE2, "?"),
    (0xE3, "?"), (0xE4, "?"), (0xE5, "?"), (0xE6, "?"), (0xE7, "?"), (0xE8, "?"),
    (0xE9, "?"), (0xEA, "?"), (0xEB, "?"), (0xEC, "?"), (0xED, "?"), (0xEE, "?"),
    (0xEF, "?"), (0xF0, "?"), (0xF1, "?"), (0xF2, "?"), (0xF3, "?"), (0xFB, "?")
};

foreach (var (code, name) in known)
{
    var advertised = session.Capabilities.Supports(code) ? "声明" : "未声明";
    var reading = session.Read(code);
    if (reading.Supported)
    {
        Console.WriteLine($"0x{code:X2}  {name,-16} [{advertised}]  当前={reading.Current}  最大={reading.Maximum}");
    }
    else if (session.Capabilities.Supports(code))
    {
        Console.WriteLine($"0x{code:X2}  {name,-16} [{advertised}]  读取失败: {reading.Error}");
    }
}

Console.WriteLine();
Console.WriteLine("完成。日志目录: " + logger.LogDirectory);

if (args.Contains("--hmon-test"))
{
    Console.WriteLine();
    Console.WriteLine("========== HMONITOR 句柄诊断 ==========");
    foreach (var m in monitors)
    {
        var pt = new SamsungOLEDG6.Core.Interop.NativeMethods.POINT
        {
            X = (m.Bounds.Left + m.Bounds.Right) / 2,
            Y = (m.Bounds.Top + m.Bounds.Bottom) / 2
        };
        var fresh = SamsungOLEDG6.Core.Interop.NativeMethods.MonitorFromPoint(pt, 2);
        var ok1 = SamsungOLEDG6.Core.Interop.Dxva2Api.GetNumberOfPhysicalMonitorsFromHMONITOR(m.HMonitor, out var c1);
        var ok2 = SamsungOLEDG6.Core.Interop.Dxva2Api.GetNumberOfPhysicalMonitorsFromHMONITOR(fresh, out var c2);
        Console.WriteLine($"{m.GdiDeviceName} bounds={m.Bounds.Left},{m.Bounds.Top},{m.Bounds.Right},{m.Bounds.Bottom}");
        Console.WriteLine($"   stored={m.HMonitor} ok={ok1} count={c1}");
        Console.WriteLine($"   fresh ={fresh} ok={ok2} count={c2}");
    }
}

if (args.Contains("--reopen-test")){
    Console.WriteLine();
    Console.WriteLine("========== 重新打开 DDC 会话测试（模拟主程序加载流程）==========");
    System.Threading.Thread.Sleep(800);
    foreach (var m in monitors)
    {
        var s = monitorService.OpenDdc(m, out var openError);
        Console.Write($"{m.GdiDeviceName} hMonitor={m.HMonitor} -> {(s is null ? "失败: " + openError : "成功")}");
        if (s is not null)
        {
            var b = s.Read(0x10);
            Console.WriteLine($"  亮度={(b.Supported ? $"{b.Current}/{b.Maximum}" : b.Error)}");
            s.Dispose();
        }
        else
        {
            Console.WriteLine();
        }
    }
}

if (args.Contains("--write-test"))
{
    Console.WriteLine();
    Console.WriteLine("========== 写入回环测试（亮度）==========");
    using var s2 = monitorService.OpenDdc(samsung, out var e2);
    if (s2 is null) { Console.WriteLine("打开失败: " + e2); return; }
    var before = s2.Read(0x10);
    Console.WriteLine($"写入前亮度: {before.Current}/{before.Maximum}");
    var trial = before.Current > 0 ? before.Current - 1 : before.Current + 1;
    var ok = s2.Write(0x10, trial, out var we);
    var after = s2.Read(0x10);
    Console.WriteLine($"写入 {trial} -> {(ok ? "命令成功" : "失败:" + we)}，回读 {after.Current}");
    var restore = s2.Write(0x10, before.Current, out var re);
    var back = s2.Read(0x10);
    Console.WriteLine($"恢复 {before.Current} -> {(restore ? "成功" : "失败:" + re)}，回读 {back.Current}");
}
