using System.ComponentModel;
using System.Text.RegularExpressions;

namespace SamsungOLEDG6.App.Localization;

/// <summary>
/// 界面语言：简体中文 / English。
/// 静态文案通过 {loc:Tr 中文} 绑定，数据绑定通过 {loc:TrBind {Binding ...}} 转换，
/// 切换语言时只需要提升 LanguageVersion，所有绑定会自动重新取值。
/// </summary>
public sealed partial class LocalizationService : INotifyPropertyChanged
{
    public static LocalizationService Instance { get; } = new();

    private string _language = "zh-CN";
    private int _version;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language => _language;

    public bool IsEnglish => _language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>语言版本号，作为绑定源让所有本地化绑定在切换时刷新。</summary>
    public int LanguageVersion => _version;

    public string this[string key] => T(key);

    public static string Normalize(string? language) =>
        string.IsNullOrWhiteSpace(language) ? "zh-CN"
            : language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US"
            : "zh-CN";

    public void SetLanguage(string? language)
    {
        var next = Normalize(language);
        if (next == _language && _version > 0) return;
        _language = next;
        _version++;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnglish)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LanguageVersion)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }

    /// <summary>中文原文 → 当前语言；找不到时原样返回，保证不会出现空文本。</summary>
    public string T(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        if (!IsEnglish) return text;
        if (En.TryGetValue(text, out var translated)) return translated;
        foreach (var (pattern, replacement) in Rules)
        {
            if (!pattern.IsMatch(text)) continue;
            return PostProcess(pattern.Replace(text, replacement));
        }

        return PostProcess(text);
    }

    /// <summary>处理嵌在长句里的少量中文单位/状态词。</summary>
    private static string PostProcess(string text) => text
        .Replace(" 英寸", " in")
        .Replace("英寸", "in")
        .Replace(" 未声明", " not declared")
        .Replace("未声明", "not declared")
        .Replace("已声明", "declared")
        .Replace("物理显示器句柄为空", "physical monitor handle is null");

    public object? TranslateValue(object? value) => value is string s ? T(s) : value;

    private static readonly (Regex Pattern, string Replacement)[] Rules = BuildRules();

    private static (Regex, string)[] BuildRules() => new[]
    {
        (R(@"^已识别 (.+) · (.+) @ (.+) · (.+)$"), "Detected $1 · $2 @ $3 · $4"),
        (R(@"^枚举显示器失败：(.+)$"), "Monitor enumeration failed: $1"),
        (R(@"^DDC/CI 通道不可用：(.+)$"), "DDC/CI channel unavailable: $1"),
        (R(@"^(.+) · (\d+) bit 面板$"), "$1 · $2-bit panel"),
        (R(@"^EDID 声明 (.+)；开关由显卡驱动协商，Windows 无公开读取接口$"),
            "EDID declares $1; the switch is negotiated by the GPU driver and Windows exposes no public read API"),
        (R(@"^由 OSD 控制（当前色彩预设 0x([0-9A-Fa-f]{2})）$"), "Controlled by OSD (current color preset 0x$1)"),
        (R(@"^(\d+) 小时（显示器内部计时）$"), "$1 h (monitor internal counter)"),
        (R(@"^预设 0x([0-9A-Fa-f]{2})$"), "Preset 0x$1"),
        (R(@"^(.+) 已写入 (\d+)（回读 (\d+)）$"), "$1 set to $2 (read-back $3)"),
        (R(@"^(.+) 写入失败：(.+)$"), "Failed to set $1: $2"),
        (R(@"^色彩预设已切换为 (.+)（0x([0-9A-Fa-f]{2})）$"), "Color preset switched to $1 (0x$2)"),
        (R(@"^色彩预设写入失败：(.+)$"), "Failed to set color preset: $1"),
        (R(@"^已应用配置「(.+)」：(.+)$"), "Applied profile \"$1\": $2"),
        (R(@"^已应用「(.+)」：(.+)$"), "Applied \"$1\": $2"),
        (R(@"^配置「(.+)」已保存，包含当前全部可读参数$"), "Profile \"$1\" saved with all currently readable parameters"),
        (R(@"^已删除配置「(.+)」$"), "Profile \"$1\" deleted"),
        (R(@"^已导入 (\d+) 个配置$"), "Imported $1 profiles"),
        (R(@"^已导入：(.+)（可在列表中应用）$"), "Imported: $1 (apply it from the list)"),
        (R(@"^已应用 ICC 配置：(.+)$"), "Applied ICC profile: $1"),
        (R(@"^应用 ICC 失败：(.+)$"), "Failed to apply ICC profile: $1"),
        (R(@"^已请求切换输入源：(.+)$"), "Input switch requested: $1"),
        (R(@"^输入源切换失败：(.+)$"), "Input switch failed: $1"),
        (R(@"^当前接口与显卡提供：(.+)。未出现在列表中的刷新率表示显示器或显卡不支持。$"),
            "Available on this link and GPU: $1. Refresh rates not listed are not supported by the monitor or GPU."),
        (R(@"^(\d+) Hz 不在显示器与显卡支持的刷新率列表内，已阻止切换$"),
            "$1 Hz is not in the refresh-rate list supported by the monitor and GPU; switch blocked"),
        (R(@"^(\d+) × (\d+) 不被当前显示器支持$"), "$1 × $2 is not supported by the current monitor"),
        (R(@"^HDR 已开启$"), "HDR enabled"),
        (R(@"^HDR 已关闭$"), "HDR disabled"),
        (R(@"^HDR 切换失败：(.+)$"), "Failed to toggle HDR: $1"),
        (R(@"^已开启按应用自动切换（可通过本开关随时关闭）$"),
            "Auto-switch by app enabled (turn it off with this switch at any time)"),
        (R(@"^已关闭按应用自动切换$"), "Auto-switch by app disabled"),
        (R(@"^规则已保存：(.+) → (.+)$"), "Rule saved: $1 → $2"),
        (R(@"^已恢复 (\d+) 个色彩配置文件$"), "Restored $1 color profiles"),
        (R(@"^已备份色彩配置：(.+)$"), "Color profiles backed up: $1"),
        (R(@"^备份失败：(.+)$"), "Backup failed: $1"),
        (R(@"^恢复失败：(.+)$"), "Restore failed: $1"),
        (R(@"^配置已导出：(.+)$"), "Profile exported: $1"),
        (R(@"^导出失败：(.+)$"), "Export failed: $1"),
        (R(@"^导入失败：(.+)$"), "Import failed: $1"),
        (R(@"^无法打开：(.+)（(.+)）$"), "Cannot open: $1 ($2)"),
        (R(@"^设置已恢复，重启软件后全部生效$"), "Settings restored; restart the app to apply everything"),
        (R(@"^设置与配置档案已备份$"), "Settings and profiles backed up"),
        (R(@"^跟随系统 · 当前浅色$"), "Follow system · currently light"),
        (R(@"^跟随系统 · 当前深色$"), "Follow system · currently dark"),
        (R(@"^固定浅色$"), "Always light"),
        (R(@"^固定深色$"), "Always dark"),
        (R(@"^(\d+) 分 (\d+) 秒$"), "$1 min $2 s"),
        (R(@"^(\d+) 分$"), "$1 min"),
        (R(@"^DDC/CI 通道不可用：物理显示器句柄为空$"), "DDC/CI channel unavailable: physical monitor handle is null"),
        (R(@"^(\d+) 分钟$"), "$1 min"),
        (R(@"^(\d+(?:\.\d+)?) 英寸 \((.+)\)$"), "$1 in ($2)"),
        (R(@"^等待真实采样(\.{3}|…)$"), "Waiting for live samples…"),
        (R(@"^不可用：(.+)$"), "Unavailable: $1"),
        (R(@"^未检测到可识别的显示器，请检查连接与 DDC/CI 设置$"),
            "No recognizable monitor detected. Check the connection and DDC/CI settings."),
    };

    private static Regex R(string pattern) =>
        new(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant);
}
