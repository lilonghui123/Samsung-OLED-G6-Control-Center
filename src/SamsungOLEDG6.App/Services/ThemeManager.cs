using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SamsungOLEDG6.App.Services;

public enum AppTheme
{
    Dark,
    Light
}

/// <summary>
/// 主题管理：深色 / 浅色 / 跟随系统。
/// 系统主题来自 HKCU\...\Themes\Personalize\AppsUseLightTheme，
/// 并监听 UserPreferenceChanged，使 Windows 切换浅色/深色时本程序实时跟随。
/// </summary>
public static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly string[] KnownModes = { "System", "Light", "Dark" };
    private static string _mode = "System";
    private static AppTheme _current = AppTheme.Dark;
    private static bool _watching;
    private static int _applyVersion;

    public static event EventHandler? ThemeChanged;

    public static AppTheme Current => _current;

    public static bool IsLight => _current == AppTheme.Light;

    /// <summary>当前外观模式：System / Light / Dark。</summary>
    public static string Mode => _mode;

    public static string NormalizeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode)) return "System";
        foreach (var known in KnownModes)
        {
            if (string.Equals(known, mode.Trim(), StringComparison.OrdinalIgnoreCase)) return known;
        }

        return "System";
    }

    /// <summary>启动时调用一次：应用保存的模式并开始监听系统主题变化。</summary>
    public static void Initialize(string? mode)
    {
        _mode = NormalizeMode(mode);
        ApplyPalette(ResolveTheme(), force: true);

        if (_watching) return;
        _watching = true;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    /// <summary>切换外观模式并立即生效（Light / Dark / System）。</summary>
    public static void SetMode(string? mode)
    {
        var next = NormalizeMode(mode);
        var changed = !string.Equals(next, _mode, StringComparison.OrdinalIgnoreCase);
        _mode = next;
        var theme = ResolveTheme();
        ApplyPalette(theme, force: changed || theme != _current);
    }

    public static void RefreshFromSystem()
    {
        if (!string.Equals(_mode, "System", StringComparison.OrdinalIgnoreCase)) return;
        ApplyPalette(ResolveTheme(), force: false);
    }

    /// <summary>退出前解除系统事件订阅，避免 SystemEvents 监听线程拖住进程退出。</summary>
    public static void Shutdown()
    {
        if (!_watching) return;
        _watching = false;
        try
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }
        catch
        {
            // 退出阶段忽略
        }
    }

    private static AppTheme ResolveTheme()
    {
        if (string.Equals(_mode, "Light", StringComparison.OrdinalIgnoreCase)) return AppTheme.Light;
        if (string.Equals(_mode, "Dark", StringComparison.OrdinalIgnoreCase)) return AppTheme.Dark;
        return IsSystemLight() ? AppTheme.Light : AppTheme.Dark;
    }

    /// <summary>读取系统“应用模式”是否为浅色；读取失败按深色处理。</summary>
    public static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int intValue && intValue == 1;
        }
        catch
        {
            return false;
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!string.Equals(_mode, "System", StringComparison.OrdinalIgnoreCase)) return;
        if (e.Category != UserPreferenceCategory.General &&
            e.Category != UserPreferenceCategory.Color &&
            e.Category != UserPreferenceCategory.VisualStyle)
        {
            return;
        }

        // 注册表写入可能略晚于广播，稍等再读一次，并在 UI 线程应用。
        var app = Application.Current;
        if (app is null) return;
        var version = Interlocked.Increment(ref _applyVersion);
        app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            await Task.Delay(250);
            if (version != Volatile.Read(ref _applyVersion)) return;
            RefreshFromSystem();
        }));
    }

    private static void OnDisplaySettingsChanged(object? sender, EventArgs e) => RefreshFromSystem();

    private static void ApplyPalette(AppTheme theme, bool force)
    {
        if (!force && theme == _current) return;

        var app = Application.Current;
        if (app is null) return;
        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.Invoke(() => ApplyPalette(theme, force));
            return;
        }

        try
        {
            var source = theme == AppTheme.Light ? "Themes/Palette.Light.xaml" : "Themes/Palette.Dark.xaml";
            var dictionary = new ResourceDictionary { Source = new Uri(source, UriKind.Relative) };
            var merged = app.Resources.MergedDictionaries;

            var index = -1;
            for (var i = 0; i < merged.Count; i++)
            {
                var path = merged[i].Source?.OriginalString;
                if (path is not null && path.Contains("Palette.", StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }

            if (index >= 0) merged[index] = dictionary;
            else merged.Insert(0, dictionary);

            _current = theme;
            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }
        catch
        {
            // 主题切换失败时保持当前配色，不影响主功能。
        }
    }
}
