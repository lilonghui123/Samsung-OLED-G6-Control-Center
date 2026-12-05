using System.Diagnostics;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;
using static SamsungOLEDG6.Core.Interop.NativeMethods;

namespace SamsungOLEDG6.Core.Services;

/// <summary>
/// 按应用程序自动切换配置。默认关闭，必须由用户在“配置文件”页显式授权开启；
/// 只在用户设置的规则命中时触发，不做任何后台静默修改。
/// </summary>
public sealed class AppProfileSwitcher : IDisposable
{
    private readonly IAppLogger _log;
    private System.Threading.Timer? _timer;
    private string _lastProcess = string.Empty;

    public AppProfileSwitcher(IAppLogger log) => _log = log;

    public bool Enabled { get; set; }
    public Func<IReadOnlyList<AppProfileRule>>? RulesProvider { get; set; }
    public Func<string, MonitorProfile?>? ProfileResolver { get; set; }
    public event Action<MonitorProfile, string>? ProfileTriggered;

    public void Start()
    {
        _timer ??= new System.Threading.Timer(_ => Poll(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public static string GetForegroundProcessName()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return string.Empty;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return string.Empty;
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    private void Poll()
    {
        if (!Enabled) return;

        try
        {
            var processName = GetForegroundProcessName();
            if (string.IsNullOrEmpty(processName) || string.Equals(processName, _lastProcess, StringComparison.OrdinalIgnoreCase))
                return;

            _lastProcess = processName;
            var rules = RulesProvider?.Invoke();
            if (rules is null) return;

            var rule = rules.FirstOrDefault(r =>
                !string.IsNullOrWhiteSpace(r.ProcessName) &&
                string.Equals(
                    Path.GetFileNameWithoutExtension(r.ProcessName),
                    processName,
                    StringComparison.OrdinalIgnoreCase));

            if (rule is null) return;

            var profile = ProfileResolver?.Invoke(rule.ProfileId);
            if (profile is null) return;

            _log.Info($"应用规则命中：{processName} → {profile.Name}");
            ProfileTriggered?.Invoke(profile, processName);
        }
        catch (Exception ex)
        {
            _log.Warn($"应用切换检测异常：{ex.Message}");
        }
    }

    public void Dispose() => Stop();
}
