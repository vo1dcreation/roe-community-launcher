using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Symbol im Infobereich neben der Uhr (Shell_NotifyIcon, ohne Windows Forms). Linksklick: öffnen; Rechtsklick: Menü.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[] small, int count);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);

    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
    private const int WM_APP_TRAY = 0x8000 + 77, WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205;

    private readonly HwndSource _source;
    private readonly IntPtr _icon;
    private readonly int _taskbarCreated;
    private readonly Action _open;
    private readonly Func<System.Windows.Controls.ContextMenu> _menu;
    private bool _added;
    public bool Visible => _added;

    public TrayIcon(string tip, Action open, Func<System.Windows.Controls.ContextMenu> menu)
    {
        _open = open; _menu = menu;
        _source = new HwndSource(new HwndSourceParameters("RoE tray") { Width = 0, Height = 0, WindowStyle = 0 });
        _source.AddHook(Hook);
        var small = new IntPtr[1];
        try { ExtractIconEx(Environment.ProcessPath ?? "", 0, null, small, 1); } catch { }
        _icon = small[0];
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        Add(tip);
    }

    private NOTIFYICONDATA Data(string tip) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _source.Handle, uID = 1, uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
        uCallbackMessage = WM_APP_TRAY, hIcon = _icon, szTip = tip.Length > 120 ? tip[..120] : tip, szInfo = "", szInfoTitle = ""
    };

    private string _tip = "";
    private void Add(string tip)
    {
        _tip = tip;
        var d = Data(tip);
        _added = Shell_NotifyIcon(NIM_ADD, ref d);
        if (!_added) Log.Write("tray: could not add icon");
    }

    public void SetTip(string tip)
    {
        _tip = tip;
        if (!_added) return;
        var d = Data(tip);
        Shell_NotifyIcon(NIM_MODIFY, ref d);
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_APP_TRAY)
        {
            var ev = lParam.ToInt32() & 0xFFFF;
            if (ev == WM_LBUTTONUP) { _open(); handled = true; }
            else if (ev == WM_RBUTTONUP)
            {
                SetForegroundWindow(hwnd);   // sonst schließt sich das Menü nicht beim Klick daneben
                var m = _menu();
                m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
                m.IsOpen = true;
                handled = true;
            }
        }
        else if (msg == _taskbarCreated && _taskbarCreated != 0)
            Add(_tip);   // Explorer neu gestartet: Symbol neu anlegen
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        try
        {
            if (_added) { var d = Data(_tip); Shell_NotifyIcon(NIM_DELETE, ref d); _added = false; }
            if (_icon != IntPtr.Zero) DestroyIcon(_icon);
            _source.Dispose();
        }
        catch { }
    }
}

/// <summary>Mit Windows starten: Eintrag unter HKCU\…\Run (nur für diesen Benutzer, ohne Adminrechte).</summary>
public static class Autostart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "RoE Community Launcher";
    public const string TrayArg = "--tray";

    public static bool Enabled
    {
        get
        {
            try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) is string; }
            catch { return false; }
        }
    }

    /// <summary>
    /// Beim Start: Zeigt der Eintrag auf eine andere exe (Launcher verschoben, Testversion in einem anderen Ordner),
    /// startet Windows ihn nicht mehr. Dann auf diese exe umschreiben.
    /// </summary>
    public static void Repair()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
            if (k?.GetValue(Name) is not string v) return;
            var want = $"\"{Environment.ProcessPath}\" {TrayArg}";
            if (string.Equals(v, want, StringComparison.OrdinalIgnoreCase)) return;
            Log.Write($"autostart: entry pointed to {v}, now {want}");
            Set(true);
        }
        catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
    }

    public static void Set(bool on)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
            if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" {TrayArg}");
            else k.DeleteValue(Name, false);
            ActivityLog.Sys($"registry {(on ? "write" : "delete")} HKCU\\{Key}\\{Name}");
        }
        catch (Exception ex) { Log.Write("autostart: " + ex.Message); }
    }
}
