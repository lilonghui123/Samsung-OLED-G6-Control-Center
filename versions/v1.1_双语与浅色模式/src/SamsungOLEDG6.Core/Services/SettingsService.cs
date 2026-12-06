using System.Text.Json;
using System.Text.Json.Serialization;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.Core.Services;

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool AutoSwitchProfiles { get; set; }

    public bool OledRemindersEnabled { get; set; } = true;
    public int StaticReminderMinutes { get; set; } = 45;
    public bool ScreenOffReminder { get; set; } = true;
    public int ScreenOffReminderMinutes { get; set; } = 120;
    public bool GameExitReminder { get; set; } = true;
    public bool TaskbarDimEnabled { get; set; }
    public double TaskbarDimOpacity { get; set; } = 0.35;
    public bool DarkDesktopHint { get; set; } = true;

    /// <summary>外观模式：System（跟随系统）/ Light / Dark。</summary>
    public string AppearanceMode { get; set; } = "System";

    /// <summary>界面语言：zh-CN / en-US。</summary>
    public string Language { get; set; } = "zh-CN";

    public string? LastMonitorKey { get; set; }
    public int SamplingSeconds { get; set; } = 30;
    public string LastPage { get; set; } = "Home";
}

/// <summary>设置存储：%LOCALAPPDATA%\SamsungOLEDG6\settings.json，原子写入并保留 .bak。</summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IAppLogger _log;
    private readonly string _path;

    public SettingsService(IAppLogger log, string? directory = null)
    {
        _log = log;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SamsungOLEDG6");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "settings.json");
        DataDirectory = dir;
    }

    public string DataDirectory { get; }
    public string SettingsPath => _path;
    public AppSettings Current { get; private set; } = new();

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                Current = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"读取设置失败，使用默认值：{ex.Message}");
            Current = new AppSettings();
        }

        return Current;
    }

    public void Save()
    {
        try
        {
            if (File.Exists(_path)) File.Copy(_path, _path + ".bak", true);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
            File.Move(tmp, _path, true);
        }
        catch (Exception ex)
        {
            _log.Error("保存设置失败", ex);
        }
    }
}
