using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SamsungOLEDG6.App.ViewModels;
using SamsungOLEDG6.App.Views;
using SamsungOLEDG6.Core.Interop;
using SamsungOLEDG6.Core.Logging;

namespace SamsungOLEDG6.App;

public partial class MainWindow : Window
{
    private const int WM_GETMINMAXINFO = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    private readonly IAppLogger _log = new FileLogger();
    private bool _exiting;
    private bool _trayHintShown;
    private TaskbarDimWindow? _dim;

    public MainWindow()
    {
        InitializeComponent();
        _log.Info("主窗口初始化");
    }

    public MainViewModel? ViewModel => DataContext as MainViewModel;

    // ---------------- 窗口行为 ----------------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WndProc);
        }
    }

    /// <summary>WindowStyle=None 时修正最大化尺寸，避免盖住任务栏。</summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        var monitor = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = 0, Y = 0 }, 2);
        var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
        if (NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var work = info.rcWork;
            var mon = info.rcMonitor;

            mmi.ptMaxPosition.X = (int)((work.Left - mon.Left) / dpi.DpiScaleX);
            mmi.ptMaxPosition.Y = (int)((work.Top - mon.Top) / dpi.DpiScaleY);
            mmi.ptMaxSize.X = (int)((work.Right - work.Left) / dpi.DpiScaleX);
            mmi.ptMaxSize.Y = (int)((work.Bottom - work.Top) / dpi.DpiScaleY);
            mmi.ptMaxTrackSize.X = mmi.ptMaxSize.X;
            mmi.ptMaxTrackSize.Y = mmi.ptMaxSize.Y;

            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && ViewModel?.MinimizeToTray == true)
        {
            Hide();
            ShowTrayHintOnce();
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_exiting) return;

        if (ViewModel?.CloseToTray == true)
        {
            e.Cancel = true;
            Hide();
            ShowTrayHintOnce();
            return;
        }

        _log.Info("用户关闭主窗口，程序退出");
        Dispatcher.BeginInvoke(new Action(() => (Application.Current as App)?.ExitApp()));
    }

    private void ShowTrayHintOnce()
    {
        if (_trayHintShown) return;
        _trayHintShown = true;
        ViewModel?.Notify("已最小化到系统托盘", "双击托盘图标可重新打开控制台；需完全退出请使用托盘菜单。");
    }

    // ---------------- 供 App 调用 ----------------

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void ApplyTaskbarDim(bool enabled, double opacity)
    {
        try
        {
            if (!enabled)
            {
                _dim?.Hide();
                return;
            }

            var bounds = ViewModel?.SelectedMonitor?.Bounds;
            if (bounds is null) return;

            _dim ??= new TaskbarDimWindow();
            if (!_dim.ShowOn(bounds.Value, opacity))
            {
                ViewModel?.ShowStatus("任务栏遮罩未启用：当前任务栏为自动隐藏，无静态条带可压暗。", true);
            }
        }
        catch (Exception ex)
        {
            _log.Error("任务栏遮罩应用失败", ex);
            ViewModel?.ShowStatus("任务栏遮罩应用失败：" + ex.Message, true);
        }
    }

    public void PrepareForExit()
    {
        _exiting = true;
        try
        {
            _dim?.Close();
        }
        catch
        {
            // 退出阶段忽略遮罩关闭异常
        }

        ViewModel?.Dispose();
    }
}
