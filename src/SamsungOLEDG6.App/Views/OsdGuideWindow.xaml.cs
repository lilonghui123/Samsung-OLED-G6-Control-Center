using System.Linq;
using System.Windows;
using System.Windows.Input;
using SamsungOLEDG6.App.Localization;

namespace SamsungOLEDG6.App.Views;

/// <summary>显示器 OSD 操作指引：明确告诉用户哪些功能只能用实体按键在显示器菜单里完成。</summary>
public partial class OsdGuideWindow : Window
{
    public OsdGuideWindow(string key)
    {
        InitializeComponent();
        var loc = LocalizationService.Instance;
        var (title, subtitle, steps) = GuideContent.For(key);
        TitleText.Text = loc.T(title);
        SubtitleText.Text = loc.T(subtitle);
        StepsList.ItemsSource = steps.Select(loc.T).ToArray();
    }

    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

internal static class GuideContent
{
    public static (string Title, string Subtitle, string[] Steps) For(string key) => key switch
    {
        "picture" => (
            "图像细节调整（仅 OSD）",
            "G61SD 未通过 DDC/CI 开放饱和度、Gamma、黑色均衡器，请使用显示器五向摇杆键。",
            new[]
            {
                "按显示器背面右下方的五向摇杆键（JOG 键）呼出主菜单。",
                "向上/向下移动摇杆，选择“图像”，按摇杆中央确认。",
                "进入“专家设置”，可调 Gamma（Mode1/2/3）、色温、RGB 增益。",
                "返回“图像”，可调黑色均衡器（仅部分输入与模式可用）。",
                "调整完成后按摇杆中央保存，再按一次退出菜单。"
            }),
        "mode" => (
            "图像模式与护眼（仅 OSD）",
            "图像模式、Eye Saver、屏幕比例均由显示器固件处理，本软件不伪造远程开关。",
            new[]
            {
                "按 JOG 键呼出菜单，进入“图像”。",
                "选择“图像模式”，可在 Custom / FPS / RPG / RTS / Cinema / Dynamic Contrast 间切换。",
                "返回上级，选择“护眼模式”可开关 Eye Saver 并调节低蓝光档位。",
                "在“屏幕尺寸/比例”中可切换 16:9、4:3 或全屏扫描。",
                "注意：切换图像模式会覆盖自定义亮度与色彩，切回 Custom 可恢复手工设置。"
            }),
        "game" => (
            "游戏功能（仅 OSD）",
            "响应时间、动态亮度、虚拟准星等由显示器游戏菜单提供，无法通过 DDC/CI 远程控制。",
            new[]
            {
                "按 JOG 键呼出菜单，进入“游戏”。",
                "“响应时间”可设 Standard / Faster / Extreme；Extreme 可能产生逆残影。",
                "“动态亮度”用于 HDR 场景的峰值亮度策略，桌面使用建议关闭。",
                "“虚拟准星”“屏幕尺寸”仅在部分刷新率与输入下可用。",
                "开启 Adaptive-Sync 后，部分响应时间档位会被固件锁定，属正常限制。"
            }),
        "oled" => (
            "OLED 面板维护（仅 OSD）",
            "像素刷新由显示器固件自行调度。本软件只做提醒与记录，不主动触发、不打断该过程。",
            new[]
            {
                "按 JOG 键呼出菜单，进入“系统”或“支持”。",
                "找到“面板维护/像素刷新”，可查看固件建议与上次执行时间。",
                "显示器在累计使用达到阈值后，关机时会自动执行短周期刷新，请保持通电。",
                "不要频繁手动执行“立即刷新”，过频操作可能加速像素老化。",
                "若屏幕出现残影，先让面板休息 10–20 分钟，再执行一次刷新。"
            }),
        "color" => (
            "色彩空间与白平衡（仅 OSD）",
            "sRGB / DCI-P3 / 原生色域与色温 Gamma 仅在显示器菜单内可切换。",
            new[]
            {
                "按 JOG 键呼出菜单，进入“图像 → 色彩”。",
                "“色彩空间”可选 Auto / Native / sRGB / DCI-P3（具体项随固件版本略有差异）。",
                "需要准确 sRGB 时选择 sRGB，此时亮度与 RGB 增益会被固件锁定。",
                "“色温”提供 Bluish / Normal / Warm1 / Warm2；自定义模式可调 RGB。",
                "在 Windows 侧配合本软件的 ICC 管理，可完成系统级配置切换。"
            }),
        _ => (
            "显示器实体按键说明",
            "Samsung Odyssey OLED G6 G61SD 的主要设置在显示器 OSD 内完成，Windows 侧只能控制其中一部分。",
            new[]
            {
                "JOG 五向摇杆位于屏幕背面右下方，短按呼出菜单，长按可退出。",
                "主菜单包含：图像、游戏、屏幕显示、系统、支持。",
                "“图像”负责亮度、对比度、锐度、色彩与 Gamma。",
                "“游戏”负责响应时间、动态亮度、虚拟准星与 Adaptive-Sync 提示。",
                "“系统/支持”包含语言、电源 LED、面板维护与信息。"
            })
    };
}
