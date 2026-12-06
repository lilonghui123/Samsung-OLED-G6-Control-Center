using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SamsungOLEDG6.Core.Interop;

namespace SamsungOLEDG6.App.Views;

/// <summary>
/// 任务栏区域遮罩：把程序窗口所在显示器的任务栏条带压暗，降低 OLED 静态元素亮度。
/// 纯视觉覆盖层，点击穿透、不抢焦点、不改变任何系统设置，可随时关闭。
/// </summary>
public sealed class TaskbarDimWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public NativeMethods.RECT rcMonitor;
        public NativeMethods.RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    public TaskbarDimWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Black;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Width = 1;
        Height = 1;
        Left = -10000;
        Top = -10000;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var ex = NativeMethods.GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        NativeMethods.SetWindowLongPtr(hwnd, GWL_EXSTYLE,
            new IntPtr(ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    /// <summary>在指定显示器上覆盖始终可见的任务栏条带；任务栏自动隐藏时返回 false（不显示）。</summary>
    public bool ShowOn(NativeMethods.RECT monitorBounds, double opacity)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        var point = new NativeMethods.POINT
        {
            X = monitorBounds.Left + 10,
            Y = monitorBounds.Top + 10
        };
        var hMon = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (hMon == IntPtr.Zero || !GetMonitorInfo(hMon, ref info)) return false;

        var rc = info.rcMonitor;
        var work = info.rcWork;

        int left, top, width, height;
        if (work.Bottom < rc.Bottom)
        {
            left = rc.Left; top = work.Bottom; width = rc.Width; height = rc.Bottom - work.Bottom;
        }
        else if (work.Top > rc.Top)
        {
            left = rc.Left; top = rc.Top; width = rc.Width; height = work.Top - rc.Top;
        }
        else if (work.Right < rc.Right)
        {
            left = work.Right; top = rc.Top; width = rc.Right - work.Right; height = rc.Height;
        }
        else if (work.Left > rc.Left)
        {
            left = rc.Left; top = rc.Top; width = work.Left - rc.Left; height = rc.Height;
        }
        else
        {
            // 任务栏处于自动隐藏状态，没有静态条带可压暗
            Hide();
            return false;
        }

        if (width <= 0 || height <= 0) return false;

        Left = left;
        Top = top;
        Width = width;
        Height = height;
        Opacity = Math.Clamp(opacity, 0.05, 0.95);
        if (!IsVisible) Show();
        return true;
    }
}
