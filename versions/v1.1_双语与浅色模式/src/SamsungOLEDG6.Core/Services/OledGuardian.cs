using System.Text.Json;
using System.Text;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;
using static SamsungOLEDG6.Core.Interop.NativeMethods;

namespace SamsungOLEDG6.Core.Services;

public sealed class OledStatus
{
    public TimeSpan ContinuousStatic { get; init; }
    public TimeSpan SessionDuration { get; init; }
    public double TodayStaticMinutes { get; init; }
    public int ProtectScore { get; init; }
    public DateTime? LastPanelRefresh { get; init; }
    public string ForegroundTitle { get; init; } = string.Empty;
    public bool IsFullscreen { get; init; }
    public double BrightnessPercent { get; init; }

    public string RiskLevel => ProtectScore switch
    {
        >= 85 => "状态良好",
        >= 70 => "轻度累积",
        >= 50 => "需要关注",
        _ => "高风险"
    };

    public string RiskColorKey => ProtectScore switch
    {
        >= 85 => "Success",
        >= 70 => "Accent",
        >= 50 => "Warning",
        _ => "Danger"
    };

    public string ContinuousText
    {
        get
        {
            var t = ContinuousStatic;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours} 小时 {t.Minutes} 分" : $"{t.Minutes} 分 {t.Seconds} 秒";
        }
    }

    public string SessionText
    {
        get
        {
            var t = SessionDuration;
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours} 小时 {t.Minutes} 分" : $"{t.Minutes} 分";
        }
    }

    public string TodayStaticText => TodayStaticMinutes >= 60
        ? $"{TodayStaticMinutes / 60:F1} 小时"
        : $"{TodayStaticMinutes:F0} 分钟";

    public string LastRefreshText => LastPanelRefresh is null
        ? "尚无记录"
        : $"{LastPanelRefresh:yyyy-MM-dd HH:mm}";
}

/// <summary>
/// OLED 保护监测器：通过 Windows 全局输入空闲时间与前台窗口变化，
/// 估算“静态画面持续时长”，并在达到用户设定阈值时给出提醒。
/// 监测基于系统输入事件，属于保守估算，不会宣称能阻止烧屏。
/// </summary>
public sealed class OledGuardian : IDisposable
{
    private readonly IAppLogger _log;
    private readonly string _statePath;
    private readonly object _gate = new();
    private System.Threading.Timer? _timer;

    private DateTime _sessionStart = DateTime.Now;
    private DateTime _staticStart = DateTime.Now;
    private DateTime _lastChange = DateTime.Now;
    private IntPtr _lastHwnd = IntPtr.Zero;
    private string _lastTitle = string.Empty;
    private NativeMethods.RECT _lastRect;
    private bool _wasFullscreen;
    private bool _staticReminded;
    private bool _restReminded;
    private bool _panelRefreshReminded;
    private double _todayStaticMinutes;
    private double _lastTickStaticMinutes;
    private DateTime _stateDate = DateTime.Today;

    public OledGuardian(IAppLogger log, string dataDirectory)
    {
        _log = log;
        _statePath = Path.Combine(dataDirectory, "oled-state.json");
        LoadState();
        Status = BuildStatus(0);
    }

    public OledStatus Status { get; private set; }
    public event Action<OledStatus>? Updated;
    public event Action<string, string>? Reminder;

    public int StaticThresholdMinutes { get; set; } = 45;
    public int RestReminderMinutes { get; set; } = 120;
    public bool RemindersEnabled { get; set; } = true;
    public bool GameExitReminder { get; set; } = true;
    public Func<double>? BrightnessProvider { get; set; }

    public void Start()
    {
        _sessionStart = DateTime.Now;
        _staticStart = DateTime.Now;
        _timer = new System.Threading.Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Tick()
    {
        try
        {
            if (DateTime.Today != _stateDate)
            {
                _stateDate = DateTime.Today;
                _todayStaticMinutes = 0;
                _lastTickStaticMinutes = 0;
                SaveState();
            }

            var hwnd = GetForegroundWindow();
            var title = GetWindowTitle(hwnd);
            var rect = GetWindowBounds(hwnd);
            var isFullscreen = IsFullscreen(hwnd, rect);

            var changed = hwnd != _lastHwnd || !string.Equals(title, _lastTitle, StringComparison.Ordinal) || !SameRect(rect, _lastRect);
            if (changed)
            {
                _lastHwnd = hwnd;
                _lastTitle = title;
                _lastRect = rect;
                _lastChange = DateTime.Now;
                _staticStart = DateTime.Now;
                _staticReminded = false;
            }

            // 全屏内容（游戏/视频）同样计入静态时长，但退出全屏时单独提醒
            if (_wasFullscreen && !isFullscreen && GameExitReminder && RemindersEnabled && DateTime.Now - _sessionStart > TimeSpan.FromMinutes(5))
            {
                Reminder?.Invoke("游戏结束", "已退出全屏游戏。OLED 面板在长时间高亮后建议让屏幕休息或执行像素刷新。");
            }

            _wasFullscreen = isFullscreen;

            var now = DateTime.Now;
            var continuous = now - _staticStart;

            // 每 5 秒累计静态时长（同一画面持续存在）
            var deltaMinutes = (now - _lastChange).TotalMinutes;
            var tickDelta = Math.Max(0, deltaMinutes - _lastTickStaticMinutes);
            if (tickDelta > 0 && continuous > TimeSpan.FromMinutes(1))
            {
                _todayStaticMinutes += Math.Min(tickDelta, 1.0);
                _lastTickStaticMinutes = deltaMinutes;
            }

            if (RemindersEnabled)
            {
                if (!_staticReminded && continuous.TotalMinutes >= StaticThresholdMinutes)
                {
                    _staticReminded = true;
                    Reminder?.Invoke("静态画面提醒",
                        $"同一画面已持续 {StaticThresholdMinutes} 分钟以上。建议切换窗口、隐藏任务栏或短暂息屏，降低 OLED 静态元素累积。");
                }

                if (!_restReminded && now - _sessionStart > TimeSpan.FromMinutes(RestReminderMinutes))
                {
                    _restReminded = true;
                    Reminder?.Invoke("休息提醒",
                        $"已连续使用 {(int)(now - _sessionStart).TotalHours} 小时 {(now - _sessionStart).Minutes} 分钟，建议让显示器休息或执行一次面板刷新。");
                }

                var lastRefresh = LastPanelRefresh;
                if (!_panelRefreshReminded && _todayStaticMinutes > 240 &&
                    (lastRefresh is null || now - lastRefresh.Value > TimeSpan.FromHours(20)))
                {
                    _panelRefreshReminded = true;
                    Reminder?.Invoke("面板维护提醒",
                        "今日静态画面累计已超过 4 小时，建议在显示器 OSD 菜单中执行“面板刷新 / Pixel Refresh”。本软件不会自动触发该程序。");
                }
            }

            Status = BuildStatus(_todayStaticMinutes);
            Updated?.Invoke(Status);
        }
        catch (Exception ex)
        {
            _log.Warn($"OLED 监测异常：{ex.Message}");
        }
    }

    private OledStatus BuildStatus(double todayMinutes)
    {
        var continuous = DateTime.Now - _staticStart;
        var session = DateTime.Now - _sessionStart;

        var score = 100.0;
        score -= Math.Min(35, todayMinutes / 6.0);
        score -= Math.Min(30, continuous.TotalMinutes * 0.8);
        if (session.TotalHours > 8) score -= 8;
        if (LastPanelRefresh is { } lr && DateTime.Now - lr < TimeSpan.FromHours(24)) score += 5;

        var brightness = 0.0;
        try
        {
            brightness = BrightnessProvider?.Invoke() ?? 0;
        }
        catch
        {
            // 忽略
        }

        if (brightness > 80) score -= 5;

        return new OledStatus
        {
            ContinuousStatic = continuous,
            SessionDuration = session,
            TodayStaticMinutes = todayMinutes,
            ProtectScore = (int)Math.Clamp(Math.Round(score), 0, 100),
            LastPanelRefresh = LastPanelRefresh,
            ForegroundTitle = _lastTitle,
            IsFullscreen = _wasFullscreen,
            BrightnessPercent = brightness
        };
    }

    public DateTime? LastPanelRefresh { get; private set; }

    /// <summary>用户在显示器 OSD 中手动执行面板刷新后调用，记录时间并清零静态累计。</summary>
    public void MarkPanelRefresh()
    {
        LastPanelRefresh = DateTime.Now;
        _todayStaticMinutes = 0;
        _lastTickStaticMinutes = (DateTime.Now - _lastChange).TotalMinutes;
        _staticStart = DateTime.Now;
        _staticReminded = false;
        _panelRefreshReminded = false;
        SaveState();
        _log.Info("已记录一次面板刷新（Pixel Refresh）");
        Status = BuildStatus(_todayStaticMinutes);
        Updated?.Invoke(Status);
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return string.Empty;
        var length = GetWindowTextLength(hwnd);
        if (length <= 0) return string.Empty;
        var sb = new StringBuilder(length + 2);
        GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static NativeMethods.RECT GetWindowBounds(IntPtr hwnd)
    {
        return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var rect) ? rect : default;
    }

    private static bool SameRect(NativeMethods.RECT a, NativeMethods.RECT b) =>
        a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

    private static bool IsFullscreen(IntPtr hwnd, NativeMethods.RECT rect)
    {
        if (hwnd == IntPtr.Zero || rect.Width <= 0) return false;
        var hmon = MonitorFromPoint(new NativeMethods.POINT { X = rect.Left + 2, Y = rect.Top + 2 }, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFOEX>() };
        if (hmon == IntPtr.Zero || !GetMonitorInfo(hmon, ref info)) return false;

        var m = info.rcMonitor;
        return rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
    }

    private void LoadState()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(_statePath));
            var root = doc.RootElement;
            if (root.TryGetProperty("date", out var date) && DateTime.TryParse(date.GetString(), out var d) && d.Date == DateTime.Today)
            {
                if (root.TryGetProperty("todayStaticMinutes", out var mins)) _todayStaticMinutes = mins.GetDouble();
            }

            if (root.TryGetProperty("lastPanelRefresh", out var refresh) &&
                DateTime.TryParse(refresh.GetString(), out var r))
            {
                LastPanelRefresh = r;
            }
        }
        catch
        {
            // 状态文件损坏时忽略
        }
    }

    private void SaveState()
    {
        try
        {
            var payload = new
            {
                date = _stateDate.ToString("yyyy-MM-dd"),
                todayStaticMinutes = _todayStaticMinutes,
                lastPanelRefresh = LastPanelRefresh?.ToString("O")
            };
            File.WriteAllText(_statePath, JsonSerializer.Serialize(payload));
        }
        catch
        {
            // 忽略
        }
    }

    public void Dispose()
    {
        Stop();
        SaveState();
    }
}
