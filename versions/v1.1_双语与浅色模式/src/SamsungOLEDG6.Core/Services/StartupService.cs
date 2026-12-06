using Microsoft.Win32;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.Core.Services;

/// <summary>开机启动（HKCU Run 项，无需管理员权限，用户可随时关闭）。</summary>
public sealed class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SamsungOLEDG6ControlCenter";

    private readonly IAppLogger _log;

    public StartupService(IAppLogger log) => _log = log;

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
            }
            catch
            {
                return false;
            }
        }
    }

    public bool SetEnabled(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ??
                            Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                key.SetValue(ValueName, $"\"{exePath}\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            _log.Info($"开机启动已{(enabled ? "开启" : "关闭")}");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("设置开机启动失败", ex);
            return false;
        }
    }
}
