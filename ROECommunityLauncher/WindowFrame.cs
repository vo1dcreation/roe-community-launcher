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

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor, Work; public int Flags; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);

    /// <summary>
    /// Hält das Fenster ganz im Arbeitsbereich des Bildschirms, auf dem es liegt. Greift nur bei Größenänderungen, nie beim Ziehen.
    /// </summary>
    public static void KeepInWorkArea(Window window)
    {
        void Clamp()
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (hwnd == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* nächster Bildschirm */), ref info)) return;
            var work = info.Work;
            window.MaxHeight = Math.Max(200, (work.Bottom - work.Top) / System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleY - 16);
            window.UpdateLayout();
            if (!GetWindowRect(hwnd, out var r)) return;
            var x = Math.Max(work.Left, Math.Min(r.Left, work.Right - (r.Right - r.Left)));
            var y = Math.Max(work.Top, Math.Min(r.Top, work.Bottom - (r.Bottom - r.Top)));
            if (x != r.Left || y != r.Top) SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);   // nur verschieben
        }
        // erst nach dem Layout: dann haben Fenstergröße und Startposition ihren neuen Stand
        void Later() => window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(Clamp));
        window.SizeChanged += (_, _) => Later();
        window.Loaded += (_, _) => Later();
    }
}
