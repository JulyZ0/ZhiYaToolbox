using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ZhiYaToolbox;

/// <summary>让标题栏跟随明暗主题（Win10/11 都支持 DWMWA_USE_IMMERSIVE_DARK_MODE）。</summary>
public static class TitleBar
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeOld = 19;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr,
                                                    ref int value, int size);

    public static void Apply(Window window)
    {
        try
        {
            var h = new WindowInteropHelper(window).Handle;
            if (h == IntPtr.Zero) return;
            int dark = ThemeManager.IsDark ? 1 : 0;
            if (DwmSetWindowAttribute(h, DwmwaUseImmersiveDarkMode, ref dark,
                                      sizeof(int)) != 0)
                DwmSetWindowAttribute(h, DwmwaUseImmersiveDarkModeOld, ref dark,
                                      sizeof(int));
        }
        catch { /* 旧系统忽略 */ }
    }
}
