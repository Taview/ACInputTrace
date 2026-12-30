using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ACInputTrace.Viewer;

/// <summary>Uses the OS caption and window buttons, with a dark appearance on supported Windows versions.</summary>
internal static class NativeWindowTheme
{
    private const int UseImmersiveDarkMode = 20;
    private const int LegacyImmersiveDarkMode = 19;

    public static void ApplyDarkCaption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var enabled = 1;
        if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref enabled, sizeof(int)) < 0)
            DwmSetWindowAttribute(handle, LegacyImmersiveDarkMode, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
