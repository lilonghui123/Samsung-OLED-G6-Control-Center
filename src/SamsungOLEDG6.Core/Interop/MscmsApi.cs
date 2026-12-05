using System.Runtime.InteropServices;
using System.Text;

namespace SamsungOLEDG6.Core.Interop;

/// <summary>
/// Windows 颜色管理（mscms.dll）封装：读取 / 应用显示器 ICC 配置文件。
/// 只使用系统公开的 ICC 管理接口，不做任何“软件模拟校色”。
/// </summary>
public static class MscmsApi
{
    public const int MAX_PATH = 260;

    // GetICMProfile / SetICMProfile 属于 GDI 导出（gdi32.dll），mscms.dll 并不导出这两个函数。
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool GetICMProfile(IntPtr hDC, ref uint pBufSize, StringBuilder pszFilename);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool SetICMProfile(IntPtr hDC, string pszFileName);

    [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool GetColorDirectory(string? pMachineName, StringBuilder pBuffer, ref uint pdwSize);

    [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool InstallColorProfile(string? pMachineName, string pProfileName);

    [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool UninstallColorProfile(string? pMachineName, string pProfileName, bool bDelete);

    [DllImport("mscms.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool WcsGetDefaultColorProfile(
        uint scope,
        string? pDeviceName,
        uint cptColorProfileType,
        uint cpstColorProfileSubType,
        uint dwProfileID,
        uint cbProfileName,
        StringBuilder? pProfileName);
}

