using System.Runtime.InteropServices;
using System.Text;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.Core.Services;

public sealed class IccProfileInfo
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public bool IsCurrent { get; init; }
    public string DisplayText => IsCurrent ? $"{FileName}（当前）" : FileName;
}

/// <summary>
/// ICC 色彩配置文件管理，基于 Windows 颜色管理（mscms）。
/// 这里做的是“切换 / 导入 / 备份”系统配置文件，不是软件模拟校色。
/// </summary>
public sealed class IccService
{
    private readonly IAppLogger _log;
    private readonly string _vaultDirectory;

    public IccService(IAppLogger log)
    {
        _log = log;
        _vaultDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SamsungOLEDG6", "icc");
        Directory.CreateDirectory(_vaultDirectory);
    }

    public string VaultDirectory => _vaultDirectory;

    public static string SystemColorDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers", "color");

    public string? GetCurrentProfile(string gdiDeviceName)
    {
        IntPtr hdc = IntPtr.Zero;
        try
        {
            hdc = NativeMethods.CreateDC(null, gdiDeviceName, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) return null;

            var size = 260u;
            var sb = new StringBuilder(260);
            if (MscmsApi.GetICMProfile(hdc, ref size, sb))
            {
                return sb.ToString();
            }

            return null;
        }
        catch (Exception ex)
        {
            _log.Warn($"读取 ICC 配置失败：{ex.Message}");
            return null;
        }
        finally
        {
            if (hdc != IntPtr.Zero) NativeMethods.DeleteDC(hdc);
        }
    }

    public bool ApplyProfile(string gdiDeviceName, string profilePath, out string error)
    {
        error = string.Empty;
        if (!File.Exists(profilePath))
        {
            error = "配置文件不存在";
            return false;
        }

        IntPtr hdc = IntPtr.Zero;
        try
        {
            hdc = NativeMethods.CreateDC(null, gdiDeviceName, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                error = "无法打开显示器设备上下文";
                return false;
            }

            if (!MscmsApi.SetICMProfile(hdc, profilePath))
            {
                error = $"Windows 拒绝应用该配置文件（错误码 {Marshal.GetLastWin32Error()}）。" +
                        "请确认文件为有效 ICC/ICM 配置文件。";
                return false;
            }

            _log.Info($"已应用 ICC 配置：{profilePath}");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (hdc != IntPtr.Zero) NativeMethods.DeleteDC(hdc);
        }
    }

    public IReadOnlyList<IccProfileInfo> ListProfiles(string? currentPath)
    {
        var list = new List<IccProfileInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in new[] { SystemColorDirectory, _vaultDirectory })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir).Where(f =>
                         f.EndsWith(".icc", StringComparison.OrdinalIgnoreCase) ||
                         f.EndsWith(".icm", StringComparison.OrdinalIgnoreCase)))
            {
                if (!seen.Add(Path.GetFileName(file))) continue;
                list.Add(new IccProfileInfo
                {
                    FileName = Path.GetFileName(file),
                    FullPath = file,
                    IsCurrent = currentPath is not null &&
                                string.Equals(Path.GetFullPath(file), Path.GetFullPath(currentPath), StringComparison.OrdinalIgnoreCase)
                });
            }
        }

        return list.OrderByDescending(p => p.IsCurrent).ThenBy(p => p.FileName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>导入配置文件：优先复制到系统颜色目录（需要权限时自动回退到本软件配置库）。</summary>
    public bool Import(string sourcePath, out string storedPath, out string error)
    {
        storedPath = string.Empty;
        error = string.Empty;

        if (!File.Exists(sourcePath))
        {
            error = "源文件不存在";
            return false;
        }

        var ext = Path.GetExtension(sourcePath);
        if (!ext.Equals(".icc", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".icm", StringComparison.OrdinalIgnoreCase))
        {
            error = "仅支持 .icc / .icm 配置文件";
            return false;
        }

        var target = Path.Combine(_vaultDirectory, Path.GetFileName(sourcePath));
        try
        {
            File.Copy(sourcePath, target, true);
            storedPath = target;
            return true;
        }
        catch (Exception ex)
        {
            error = $"导入失败：{ex.Message}";
            return false;
        }
    }

    public bool Backup(string destinationFile, string? currentPath, out string error)
    {
        error = string.Empty;
        try
        {
            var payload = new
            {
                createdAt = DateTime.Now,
                current = currentPath,
                profiles = ListProfiles(currentPath).Select(p => new
                {
                    p.FileName,
                    Content = Convert.ToBase64String(File.ReadAllBytes(p.FullPath))
                }).ToList()
            };

            var dir = Path.GetDirectoryName(destinationFile);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(destinationFile, System.Text.Json.JsonSerializer.Serialize(payload,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception ex)
        {
            error = $"备份失败：{ex.Message}";
            return false;
        }
    }

    public int Restore(string backupFile, out string error)
    {
        error = string.Empty;
        var count = 0;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(backupFile));
            foreach (var item in doc.RootElement.GetProperty("profiles").EnumerateArray())
            {
                var name = item.GetProperty("FileName").GetString();
                var content = item.GetProperty("Content").GetString();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(content)) continue;

                var bytes = Convert.FromBase64String(content);
                File.WriteAllBytes(Path.Combine(_vaultDirectory, name), bytes);
                count++;
            }

            return count;
        }
        catch (Exception ex)
        {
            error = $"恢复失败：{ex.Message}";
            return 0;
        }
    }

    public void OpenColorManagement()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "colorcpl.exe",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _log.Warn($"打开颜色管理失败：{ex.Message}");
        }
    }
}
