using System.Text.Json;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.Core.Services;

/// <summary>
/// 一个显示配置。所有参数按百分比保存，应用时换算为当前显示器的真实 VCP 范围，
/// 不保存也不伪造任何显示器未开放的能力。
/// </summary>
public sealed class MonitorProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "未命名配置";
    public string Category { get; set; } = "自定义";
    public bool IsBuiltIn { get; set; }
    public string? Description { get; set; }

    public double BrightnessPercent { get; set; } = 60;
    public double ContrastPercent { get; set; } = 60;
    public double SharpnessPercent { get; set; } = 50;
    public double RedPercent { get; set; } = 50;
    public double GreenPercent { get; set; } = 50;
    public double BluePercent { get; set; } = 55;
    public byte? ColorPreset { get; set; }

    public uint? RefreshRate { get; set; }
    public bool? HdrEnabled { get; set; }
    public uint? Width { get; set; }
    public uint? Height { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public string Summary
    {
        get
        {
            var parts = new List<string> { $"亮度 {BrightnessPercent:F0}%" };
            if (RefreshRate is > 0) parts.Add($"{RefreshRate}Hz");
            if (HdrEnabled == true) parts.Add("HDR");
            return string.Join(" · ", parts);
        }
    }
}

public sealed class AppProfileRule
{
    public string ProcessName { get; set; } = string.Empty;
    public string ProfileId { get; set; } = string.Empty;
}

/// <summary>配置档案管理：内置 6 套 + 用户自定义，支持导入导出与恢复默认。</summary>
public sealed class ProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IAppLogger _log;
    private readonly string _path;

    public ProfileService(IAppLogger log, string dataDirectory)
    {
        _log = log;
        _path = Path.Combine(dataDirectory, "profiles.json");
        Profiles = new List<MonitorProfile>();
        Rules = new List<AppProfileRule>();
        Load();
    }

    public List<MonitorProfile> Profiles { get; }
    public List<AppProfileRule> Rules { get; }
    public string ProfilesPath => _path;

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var doc = JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(_path), JsonOptions);
                if (doc is not null)
                {
                    Profiles.Clear();
                    Profiles.AddRange(doc.Profiles);
                    Rules.Clear();
                    Rules.AddRange(doc.Rules);
                }
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"读取配置档案失败，使用内置配置：{ex.Message}");
        }

        EnsureBuiltIns();
    }

    public void Save()
    {
        try
        {
            var doc = new ProfileDocument { Profiles = Profiles, Rules = Rules };
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(doc, JsonOptions));
            File.Move(tmp, _path, true);
        }
        catch (Exception ex)
        {
            _log.Error("保存配置档案失败", ex);
        }
    }

    public void EnsureBuiltIns()
    {
        if (Profiles.Any(p => p.IsBuiltIn)) return;

        Profiles.InsertRange(0, new[]
        {
            new MonitorProfile
            {
                Name = "FPS 电竞", Category = "电竞", IsBuiltIn = true,
                Description = "高亮度 + 高刷新 + 中性色温，适合射击游戏",
                BrightnessPercent = 65, ContrastPercent = 75, SharpnessPercent = 60,
                RedPercent = 50, GreenPercent = 50, BluePercent = 50, ColorPreset = 0x05,
                RefreshRate = 240, HdrEnabled = false, Width = 2560, Height = 1440
            },
            new MonitorProfile
            {
                Name = "HDR 游戏", Category = "游戏", IsBuiltIn = true,
                Description = "开启 Windows HDR，保留最高亮度与对比度",
                BrightnessPercent = 85, ContrastPercent = 80, SharpnessPercent = 50,
                RedPercent = 50, GreenPercent = 50, BluePercent = 50, ColorPreset = 0x05,
                RefreshRate = 240, HdrEnabled = true, Width = 2560, Height = 1440
            },
            new MonitorProfile
            {
                Name = "电影观影", Category = "观影", IsBuiltIn = true,
                Description = "6500K 色温 + 柔和亮度，适合暗室观影",
                BrightnessPercent = 45, ContrastPercent = 70, SharpnessPercent = 40,
                RedPercent = 50, GreenPercent = 50, BluePercent = 52, ColorPreset = 0x05,
                RefreshRate = 120, HdrEnabled = false, Width = 2560, Height = 1440
            },
            new MonitorProfile
            {
                Name = "办公", Category = "办公", IsBuiltIn = true,
                Description = "均衡亮度与对比度，长时间文字处理",
                BrightnessPercent = 55, ContrastPercent = 60, SharpnessPercent = 50,
                RedPercent = 50, GreenPercent = 50, BluePercent = 50, ColorPreset = 0x05,
                RefreshRate = 120, HdrEnabled = false, Width = 2560, Height = 1440
            },
            new MonitorProfile
            {
                Name = "阅读", Category = "阅读", IsBuiltIn = true,
                Description = "低亮度、低对比，降低夜间眼睛负担",
                BrightnessPercent = 35, ContrastPercent = 45, SharpnessPercent = 30,
                RedPercent = 50, GreenPercent = 50, BluePercent = 48, ColorPreset = 0x05,
                RefreshRate = 60, HdrEnabled = false, Width = 2560, Height = 1440
            },
            new MonitorProfile
            {
                Name = "OLED 保护", Category = "OLED", IsBuiltIn = true,
                Description = "低亮度 + 60Hz，减少静态元素的亮度负载",
                BrightnessPercent = 32, ContrastPercent = 50, SharpnessPercent = 30,
                RedPercent = 50, GreenPercent = 50, BluePercent = 50, ColorPreset = 0x05,
                RefreshRate = 60, HdrEnabled = false, Width = 2560, Height = 1440
            }
        });
        Save();
    }

    public MonitorProfile? Find(string id) => Profiles.FirstOrDefault(p => p.Id == id);

    public MonitorProfile Duplicate(MonitorProfile source, string newName)
    {
        var copy = new MonitorProfile
        {
            Name = newName,
            Category = "自定义",
            IsBuiltIn = false,
            Description = source.Description,
            BrightnessPercent = source.BrightnessPercent,
            ContrastPercent = source.ContrastPercent,
            SharpnessPercent = source.SharpnessPercent,
            RedPercent = source.RedPercent,
            GreenPercent = source.GreenPercent,
            BluePercent = source.BluePercent,
            ColorPreset = source.ColorPreset,
            RefreshRate = source.RefreshRate,
            HdrEnabled = source.HdrEnabled,
            Width = source.Width,
            Height = source.Height
        };
        Profiles.Add(copy);
        Save();
        return copy;
    }

    public bool Delete(string id)
    {
        var p = Find(id);
        if (p is null || p.IsBuiltIn) return false;
        Profiles.Remove(p);
        Rules.RemoveAll(r => r.ProfileId == id);
        Save();
        return true;
    }

    public bool Export(string file, out string error)
    {
        error = string.Empty;
        try
        {
            File.WriteAllText(file, JsonSerializer.Serialize(
                new ProfileDocument { Profiles = Profiles, Rules = Rules }, JsonOptions));
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public int Import(string file, out string error)
    {
        error = string.Empty;
        try
        {
            var doc = JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(file), JsonOptions);
            if (doc is null || doc.Profiles.Count == 0)
            {
                error = "文件中没有可导入的配置";
                return 0;
            }

            var added = 0;
            foreach (var p in doc.Profiles)
            {
                p.Id = Guid.NewGuid().ToString("N");
                p.IsBuiltIn = false;
                p.Category = string.IsNullOrWhiteSpace(p.Category) ? "导入" : p.Category;
                Profiles.Add(p);
                added++;
            }

            Save();
            return added;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return 0;
        }
    }

    public void ResetToDefaults()
    {
        Profiles.RemoveAll(p => p.IsBuiltIn);
        Rules.Clear();
        EnsureBuiltIns();
    }

    private sealed class ProfileDocument
    {
        public List<MonitorProfile> Profiles { get; set; } = new();
        public List<AppProfileRule> Rules { get; set; } = new();
    }
}
