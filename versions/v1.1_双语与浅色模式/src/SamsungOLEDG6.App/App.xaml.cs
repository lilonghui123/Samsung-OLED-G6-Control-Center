using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SamsungOLEDG6.App.Localization;
using SamsungOLEDG6.App.Services;
using SamsungOLEDG6.App.ViewModels;
using SamsungOLEDG6.App.Views;
using SamsungOLEDG6.Core.Logging;
using Forms = System.Windows.Forms;

namespace SamsungOLEDG6.App;

public partial class App : Application
{
    private const string MutexName = @"Global\SamsungOLEDG6ControlCenter.SingleInstance";
    private const string ShowEventName = @"Global\SamsungOLEDG6ControlCenter.Show";

    private readonly IAppLogger _log = new FileLogger();
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;
    private MainViewModel? _vm;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out var isNewInstance);
        if (!isNewInstance)
        {
            try
            {
                EventWaitHandle.OpenExisting(ShowEventName).Set();
            }
            catch
            {
                // 旧实例尚未创建信号量时忽略
            }

            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var listener = new Thread(() =>
        {
            while (_showEvent.WaitOne())
            {
                Dispatcher.BeginInvoke(new Action(() => _window?.ShowFromTray()));
            }
        })
        {
            IsBackground = true,
            Name = "SingleInstanceShowListener"
        };
        listener.Start();

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        try
        {
            _vm = new MainViewModel();

            // 截图自检可强制指定主题：--theme=light / --theme=dark，不影响已保存设置。
            var themeArg = GetArgument(e.Args, "--theme");
            if (!string.IsNullOrWhiteSpace(themeArg) && !string.Equals(themeArg, "screenshots", StringComparison.OrdinalIgnoreCase))
            {
                ThemeManager.SetMode(themeArg);
            }

            // 截图自检可强制指定语言：--lang=en / --lang=zh，不影响已保存设置。
            var langArg = GetArgument(e.Args, "--lang");
            if (!string.IsNullOrWhiteSpace(langArg) && !string.Equals(langArg, "screenshots", StringComparison.OrdinalIgnoreCase))
            {
                LocalizationService.Instance.SetLanguage(langArg);
            }

            _window = new MainWindow { DataContext = _vm };
            MainWindow = _window;

            var screenshotDir = GetArgument(e.Args, "--screenshots");
            if (!string.IsNullOrWhiteSpace(screenshotDir))
            {
                RunScreenshotMode(screenshotDir);
                return;
            }

            _vm.NotificationRequested += ShowBalloon;
            _vm.TaskbarDimChanged += (enabled, opacity) => _window.ApplyTaskbarDim(enabled, opacity);
            _vm.RequestGuide += ShowGuide;

            CreateTrayIcon();
            _window.Show();

            if (_vm.TaskbarDimEnabled)
            {
                _window.ApplyTaskbarDim(true, _vm.TaskbarDimOpacity);
            }

            _log.Info("应用启动完成");
        }
        catch (Exception ex)
        {
            _log.Error("应用启动失败", ex);
            MessageBox.Show(
                $"Samsung OLED G6 Control Center 启动失败：{Environment.NewLine}{ex.Message}{Environment.NewLine}{Environment.NewLine}日志目录：{_log.LogDirectory}",
                "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    // ---------------- 界面截图（用于版本说明与自检） ----------------

    private static string? GetArgument(string[] args, string name)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                return arg[(name.Length + 1)..].Trim('"');
            }

            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
            {
                return "screenshots";
            }
        }

        return null;
    }

    /// <summary>
    /// 以真实主窗口渲染九个页面并保存 PNG。仅用于构建自检与版本截图，
    /// 不修改任何显示器状态（截图过程不触发参数写入）。
    /// </summary>
    private void RunScreenshotMode(string directory)
    {
        var target = Path.GetFullPath(directory);
        Directory.CreateDirectory(target);
        _window!.WindowStartupLocation = WindowStartupLocation.Manual;
        _window.Left = 0;
        _window.Top = 0;
        _window.Show();
        _window.UpdateLayout();

        var pages = new (string Key, string File)[]
        {
            ("Home", "01-首页"),
            ("Display", "02-显示器控制"),
            ("Oled", "03-OLED保护"),
            ("Game", "04-游戏优化"),
            ("Refresh", "05-刷新率管理"),
            ("Color", "06-色彩管理"),
            ("Hardware", "07-硬件监控"),
            ("Profiles", "08-配置文件"),
            ("Settings", "09-软件设置")
        };

        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(1800);
                foreach (var (key, file) in pages)
                {
                    _vm!.NavigateCommand.Execute(key);
                    await Task.Delay(550);
                    _window.UpdateLayout();
                    SaveWindowShot(Path.Combine(target, file + ".png"));
                }

                _log.Info($"界面截图已输出：{target}");
            }
            catch (Exception ex)
            {
                _log.Error("界面截图失败", ex);
            }
            finally
            {
                ExitApp();
            }
        });
    }

    private void SaveWindowShot(string file)
    {
        var content = (FrameworkElement)_window!.Content;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(content);
        var width = Math.Max(1, (int)Math.Ceiling(content.ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Ceiling(content.ActualHeight * dpi.DpiScaleY));

        var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY,
            System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }

    // ---------------- 托盘 ----------------

    private void CreateTrayIcon()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = BuildTrayIcon(),
            Text = "Samsung OLED G6 Control Center",
            Visible = true
        };

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(LocalizationService.Instance.T("打开控制台"), null, (_, _) => _window?.ShowFromTray());

        var oled = new Forms.ToolStripMenuItem(LocalizationService.Instance.T("OLED 保护中心"));
        oled.Click += (_, _) =>
        {
            _vm?.NavigateCommand.Execute("Oled");
            _window?.ShowFromTray();
        };
        menu.Items.Add(oled);

        var refresh = new Forms.ToolStripMenuItem(LocalizationService.Instance.T("刷新率管理"));
        refresh.Click += (_, _) =>
        {
            _vm?.NavigateCommand.Execute("Refresh");
            _window?.ShowFromTray();
        };
        menu.Items.Add(refresh);

        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(LocalizationService.Instance.T("退出"), null, (_, _) => ExitApp());

        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => _window?.ShowFromTray();
    }

    private static Icon BuildTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.Transparent);

            using var path = new GraphicsPath();
            const int r = 8;
            path.AddArc(0, 0, r, r, 180, 90);
            path.AddArc(32 - r, 0, r, r, 270, 90);
            path.AddArc(32 - r, 32 - r, r, r, 0, 90);
            path.AddArc(0, 32 - r, r, r, 90, 90);
            path.CloseFigure();

            using var brush = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
                Color.FromArgb(0x3B, 0x82, 0xF6), Color.FromArgb(0x8B, 0x5C, 0xF6), 45f);            g.FillPath(brush, path);

            using var font = new System.Drawing.Font(new System.Drawing.FontFamily("Segoe UI"), 11f,
                System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("G6", font, textBrush, new RectangleF(0, 1, 32, 30), format);
        }

        var handle = bitmap.GetHicon();
        return Icon.FromHandle(handle);
    }

    private void ShowBalloon(string title, string message)
    {
        try
        {
            _tray?.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            _log.Warn("托盘气泡显示失败：" + ex.Message);
        }
    }

    // ---------------- OSD 指引 ----------------

    private void ShowGuide(string key)
    {
        try
        {
            var guide = new OsdGuideWindow(key) { Owner = _window };
            guide.ShowDialog();
        }
        catch (Exception ex)
        {
            _log.Error("OSD 指引窗口显示失败", ex);
        }
    }

    // ---------------- 退出 ----------------

    public void ExitApp()
    {
        try
        {
            _window?.PrepareForExit();
        }
        catch (Exception ex)
        {
            _log.Warn("退出清理异常：" + ex.Message);
        }

        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _tray = null;
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ThemeManager.Shutdown();
        try
        {
            _tray?.Dispose();
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
            _showEvent?.Dispose();
        }
        catch
        {
            // 退出阶段忽略释放异常
        }

        _log.Info("应用已退出");
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log.Error("UI 线程未处理异常", e.Exception);
        MessageBox.Show(
            $"程序遇到一个未处理的错误：{Environment.NewLine}{e.Exception.Message}{Environment.NewLine}{Environment.NewLine}已写入日志：{_log.LogDirectory}",
            "Samsung OLED G6 Control Center", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _log.Error("后台线程未处理异常", ex);
        }
    }
}
