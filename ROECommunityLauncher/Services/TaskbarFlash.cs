using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ROECommunityLauncher.Services;

/// <summary>Lässt den Launcher in der Taskleiste blinken, bis er wieder im Vordergrund ist (ohne Ton).</summary>
public static class TaskbarFlash
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    private const uint FLASHW_TRAY = 2, FLASHW_TIMERNOFG = 12;

    public static void Start(Window w)
    {
        try
        {
            if (w.IsActive) return;
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            var fi = new FLASHWINFO { hwnd = h, dwFlags = FLASHW_TRAY | FLASHW_TIMERNOFG, uCount = uint.MaxValue, dwTimeout = 0 };
            fi.cbSize = (uint)Marshal.SizeOf(fi);
            FlashWindowEx(ref fi);
        }
        catch (Exception ex) { Log.Write("flash: " + ex.Message); }
    }
}
