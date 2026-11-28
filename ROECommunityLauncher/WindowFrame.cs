using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ROECommunityLauncher;

/// <summary>
/// Einheitlicher Fensterrahmen: dunkle Titelleiste, Rahmen in Launcher-Farbe statt Windows-Akzentfarbe, runde Ecken (Windows 11).
/// Auf älteren Windows-Versionen schlagen die Aufrufe still fehl.
/// </summary>
internal static class WindowFrame
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DarkMode = 20, DarkModeOld = 19, Corner = 33, BorderColor = 34, CaptionColor = 35, TextColor = 36;

    private static int Set(IntPtr hwnd, int attr, int value) => DwmSetWindowAttribute(hwnd, attr, ref value, sizeof(int));

    /// <summary>true, wenn Windows den Rahmen zeichnet (Windows 11) und ein eigener Rahmen entfallen kann.</summary>
    public static bool Apply(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return false;
            if (Set(hwnd, DarkMode, 1) != 0) Set(hwnd, DarkModeOld, 1);
            Set(hwnd, CaptionColor, 0x00140D08); // #080D14 als BGR
            Set(hwnd, TextColor, 0x00FFFFFF);
            if (Set(hwnd, Corner, 2) != 0) return false;   // DWMWCP_ROUND
            return Set(hwnd, BorderColor, 0x00483A2E) == 0; // #2E3A48 als BGR
        }
        catch { return false; }
    }
}
