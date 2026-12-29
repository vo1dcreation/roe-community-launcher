using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ROECommunityLauncher.Services;

/// <summary>Zugriffe auf das Hauptfenster, die der Testlauf braucht (die Methoden dort sind privat).</summary>
internal sealed record UiTestHost(
    Action<string> ShowPage,
    Func<string, Task> OpenProfile,
    Func<Task> OpenMail,
    Action<string> ShowSettingsTab,
    Action<string?> Panel,
    Func<string> MyName,
    Func<string, Task> LoadPage,
    Func<Window> Report,
    Func<SetupWindow> Setup,
    Func<Task<Window?>> Tray);

/// <summary>
/// Läuft nur im UI-Testmodus (<see cref="UiTestMode"/>): geht alle Seiten in zwei Fenstergrößen durch, macht je Seite einen Screenshot
/// und prüft den sichtbaren Inhalt. Ergebnis unter <c>&lt;out&gt;/&lt;sprache&gt;/&lt;B&gt;x&lt;H&gt;/&lt;seite&gt;.png</c> und <c>&lt;out&gt;/manifest.json</c>
/// (Aufbau siehe tests/ui-fixtures/README.md). Exitcode: 0 = durchgelaufen (auch mit Befunden), 1 = Ausnahme im Lauf, 3 = Zeitüberschreitung.
/// </summary>
internal sealed class UiTestRunner
{
    private static readonly (int W, int H)[] Sizes = { (1440, 900), (1440, 860) };   // 860 = kompaktes Menü (unter 880 px Höhe)
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);
    private static readonly Regex KeyLike = new(@"^[a-z]{2,4}_[a-z0-9_]+$", RegexOptions.Compiled);
    private static readonly Regex StampRx = new(@"^\d\d:\d\d:\d\d\.\d{3}\s+", RegexOptions.Compiled);
    private static readonly Regex ActionRx = new(@"action=([A-Za-z_]+)", RegexOptions.Compiled);
    // Schreibende Aktionen/Befehle: ihre fehlenden Beispieldaten sind gewollt (siehe README der Fixtures)
    private static readonly HashSet<string> WriteActions = new(StringComparer.OrdinalIgnoreCase)
        { "rename", "save", "erase", "set", "send", "vote", "comment", "add", "block", "unblock", "checkin", "create", "submit", "mark", "reply", "report", "claim", "avatar_set" };
    private static readonly HashSet<string> WriteCommands = new(StringComparer.OrdinalIgnoreCase)
        { "FRIEND", "SAY", "CLAIM", "NEW", "BAN", "GMCHAT" };

    private sealed record Step(string Id, string Description, Func<Task> Show);
    private sealed record Check(string Page, string Size, string Severity, string Message);
    private sealed record Screen(string Page, string Size, string File, string Description);

    private readonly Window _win;
    private readonly UiTestHost _host;
    private readonly object _gate = new();
    private readonly List<Screen> _screens = new();
    private readonly List<Check> _checks = new();
    private readonly HashSet<string> _seen = new();
    private readonly List<Step> _steps;
    private HashSet<string>? _keys;
    private System.Threading.Timer? _watchdog;
    private string _page = "", _size = "";
    private long _uiLogPos, _appLogPos;
    private bool _finished;

    public UiTestRunner(Window win, UiTestHost host)
    {
        _win = win; _host = host;
        Task Do(Action a) { a(); return Task.CompletedTask; }
        string Me() => _host.MyName() is { Length: > 0 } n ? n : UiTestMode.PlayerName;
        _steps = new List<Step>
        {
            new("play", "Spielen (Startseite)", () => Do(() => _host.ShowPage("play"))),
            new("play-region", "Spielen mit aufgeklappter Region", async () => { _host.ShowPage("play"); await _host.LoadPage("region"); }),
            new("news", "Neuigkeiten", () => Do(() => _host.ShowPage("news"))),
            new("streams", "Streams", () => Do(() => _host.ShowPage("streams"))),
            new("live", "Matches (live)", () => Do(() => _host.ShowPage("live"))),
            new("live-running", "Matches: laufend", async () => { _host.ShowPage("live"); await _host.LoadPage("live-running"); }),
            new("live-customs", "Matches: Custom-Spiele", async () => { _host.ShowPage("live"); await _host.LoadPage("live-customs"); }),
            new("leaderboard", "Rangliste", async () => { _host.ShowPage("leaderboard"); await _host.LoadPage("leaderboard"); }),
            new("tournaments", "Turniere", () => Do(() => _host.ShowPage("tournaments"))),
            new("roadmap", "Roadmap", async () => { _host.ShowPage("roadmap"); await _host.LoadPage("roadmap"); }),
            new("lounge", "Lounge", () => Do(() => _host.ShowPage("lounge"))),
            new("friends", "Freunde und Chat", () => Do(() => _host.ShowPage("friends"))),
            new("settings-general", "Einstellungen: Allgemein", () => Do(() => _host.ShowSettingsTab("general"))),
            new("settings-game", "Einstellungen: Spiel", () => Do(() => _host.ShowSettingsTab("game"))),
            new("settings-social", "Einstellungen: Benachrichtigungen und Chat", () => Do(() => _host.ShowSettingsTab("social"))),
            new("settings-updates", "Einstellungen: Updates", () => Do(() => _host.ShowSettingsTab("updates"))),
            new("settings-help", "Einstellungen: Konten und Hilfe", () => Do(() => _host.ShowSettingsTab("help"))),
            new("trans", "Transparenz", () => Do(() => _host.ShowPage("trans"))),
            new("profile", "Eigenes Profil (Testpilot)", () => _host.OpenProfile(Me())),
            new("profile-rival", "Profil eines anderen Spielers (Rival_Fox)", () => _host.OpenProfile("Rival_Fox")),
            new("mail", "Postfach", () => _host.OpenMail()),
            // Freundesleiste über der Startseite (eigene Leiste, nicht die Seite „Freunde“); zuletzt, weil sie über anderen Seiten offen bliebe
            new("friends-panel", "Freundesleiste über der Startseite (Liste)", () => Do(() => { _host.ShowPage("play"); _host.Panel("list"); })),
            new("friends-panel-chat", "Freundesleiste über der Startseite (Chat)", () => Do(() => _host.Panel("chat"))),
            new("mytickets", "Meine Tickets mit Verlauf", async () => { _host.Panel(null); _host.ShowPage("play"); await _host.LoadPage("mytickets"); }),
        };
    }

    public async Task RunAsync()
    {
        _watchdog = new System.Threading.Timer(_ => OnWatchdog(), null, Limit, Timeout.InfiniteTimeSpan);
        try
        {
            UiTestMode.Log("RUNNER start");
            InstallMinMaxHook();
            await Idle();
            await Task.Delay(3000);   // Startdaten (Status, Freunde, News …) laden lassen
            _uiLogPos = LogLength(UiLogFile); _appLogPos = LogLength(AppPaths.LogFile);

            foreach (var (w, h) in Sizes)
            {
                _size = $"{w}x{h}"; _page = "(Fenster)";
                await ApplySizeAsync(w, h);
                foreach (var step in _steps) await RunStepAsync(step);
                _host.Panel(null);
                await _host.LoadPage("overlay-close");
            }
            // Kleiner Bildschirm (Inhalt verkleinert): nur die Spielen-Seite
            _size = "1100x704"; _page = "(Fenster)";
            await ApplySizeAsync(1100, 704);
            await RunStepAsync(_steps[0] with { Id = "play-small" });
            // Eigene Fenster (Melden, Einrichtung, Dialog, Hinweis, Infobereich-Menü): liegen ebenfalls im 1440x900-Ordner
            _size = "1440x900"; _page = "(Fenster)";
            await ApplySizeAsync(1440, 900);
            await RunWindowsAsync();
            Finish(0, null);
        }
        catch (Exception ex)
        {
            UiTestMode.Log("RUNNER exception: " + ex);
            Finish(1, "Fehler im Testlauf: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    // ---------- Ablauf ----------

    /// <summary>Fenster neben dem Hauptfenster: nur Show() (nie ShowDialog), danach wieder schließen.</summary>
    private async Task RunWindowsAsync()
    {
        await RunWindowAsync("report-window", "Fenster „Problem melden“", () => Shown(_host.Report()));

        SetupWindow? setup = null;
        var titles = new[] { "Auswahl", "vorhandene Installation", "neu installieren", "Fertig" };
        for (var i = 0; i < titles.Length; i++)
        {
            var page = i;
            await RunWindowAsync($"setup-{page + 1}", "Einrichtung: " + titles[page], () =>
            {
                if (setup == null) { setup = _host.Setup(); setup.Show(); }
                setup.ShowPageForTest(page);
                return Task.FromResult<Window?>(setup);
            }, close: page == titles.Length - 1);
        }

        await RunWindowAsync("dialog", "Dialog (Beispiel)", () => Shown(new DialogWindow(_win, Loc.T("su_dl_running"), Loc.T("su_dl_running_title"),
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)));
        await RunWindowAsync("toast", "Hinweis unten rechts", () =>
        {
            Toast.Show("Rival_Fox", Loc.T("nt_online"), "R", null, null, Toast.Green);
            return Task.FromResult(Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsVisible && w.Topmost));
        });
        await RunWindowAsync("tray", "Menü im Infobereich", () => _host.Tray());

        static Task<Window?> Shown(Window w) { w.Show(); return Task.FromResult<Window?>(w); }
    }

    private async Task RunWindowAsync(string id, string description, Func<Task<Window?>> show, bool close = true)
    {
        _page = id; _seen.Clear();
        UiTestMode.Log($"RUNNER window {id}");
        try
        {
            var window = await show();
            if (window == null) { Add("error", "Fenster wurde nicht geöffnet"); return; }
            await WaitLoadedAsync();
            // Das Menü schließt sich selbst, sobald es den Fokus verliert
            if (!window.IsVisible) Add("warning", "Fenster hat sich vor dem Screenshot geschlossen");
            else
            {
                window.UpdateLayout();
                CheckTree(window);
                Capture(new Step(id, description, () => Task.CompletedTask), window);
                if (close) window.Close();
            }
        }
        catch (Exception ex)
        {
            UiTestMode.Log($"RUNNER window {id} failed: {ex}");
            Add("error", $"Fenster konnte nicht fotografiert werden: {ex.GetType().Name}: {ex.Message}");
        }
        CheckLogs();
    }

    private async Task RunStepAsync(Step step)
    {
        _page = step.Id; _seen.Clear();
        UiTestMode.Log($"RUNNER page {step.Id} at {_size}");
        try { await step.Show(); }
        catch (Exception ex)
        {
            // Fehler im Launcher-Code der Seite: melden und mit der nächsten Seite weitermachen
            UiTestMode.Log($"RUNNER page {step.Id} failed: {ex}");
            Add("error", $"Seite konnte nicht geöffnet werden: {ex.GetType().Name}: {ex.Message}");
        }
        await WaitLoadedAsync();
        CheckTree(_win);
        CheckLogs();
        Capture(step, _win);
    }

    private async Task ApplySizeAsync(int w, int h)
    {
        _win.WindowState = WindowState.Normal;
        _win.WindowStartupLocation = WindowStartupLocation.Manual;
        _win.Left = 0; _win.Top = 0;
        _win.Width = w; _win.Height = h;
        await Idle();
        await Task.Delay(1000);
        _win.UpdateLayout();
        var el = _win.Content as FrameworkElement;
        var aw = el?.ActualWidth ?? _win.ActualWidth;
        var ah = el?.ActualHeight ?? _win.ActualHeight;
        UiTestMode.Log($"SIZE wanted {w}x{h}; content {aw:0.#}x{ah:0.#}; window {_win.ActualWidth:0.#}x{_win.ActualHeight:0.#}; " +
                       $"screen {SystemParameters.PrimaryScreenWidth:0}x{SystemParameters.PrimaryScreenHeight:0}; work area {SystemParameters.WorkArea.Width:0}x{SystemParameters.WorkArea.Height:0}; " +
                       $"dpi {VisualTreeHelper.GetDpi(_win).DpiScaleX:0.##}");
        if (Math.Abs(aw - w) > 2 || Math.Abs(ah - h) > 2)
            Add("error", $"Fenstergröße stimmt nicht: gewünscht {w}x{h}, tatsächlich {aw:0}x{ah:0} (Bildschirm {SystemParameters.PrimaryScreenWidth:0}x{SystemParameters.PrimaryScreenHeight:0})");
    }

    /// <summary>Windows begrenzt die Fenstergröße über WM_GETMINMAXINFO auf den Bildschirm; im Test wird das Limit angehoben.</summary>
    private void InstallMinMaxHook()
    {
        var src = PresentationSource.FromVisual(_win) as HwndSource ?? HwndSource.FromHwnd(new WindowInteropHelper(_win).EnsureHandle());
        src?.AddHook(MinMaxHook);
    }

    private const int WM_GETMINMAXINFO = 0x0024;
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MINMAXINFO { public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }

    private static IntPtr MinMaxHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxTrackSize.X = Math.Max(mmi.ptMaxTrackSize.X, 4000);
            mmi.ptMaxTrackSize.Y = Math.Max(mmi.ptMaxTrackSize.Y, 3000);
            Marshal.StructureToPtr(mmi, lParam, true);
        }
        return IntPtr.Zero;   // nicht als behandelt markieren: WPF und WindowChrome füllen den Rest selbst
    }

    private Task Idle() => _win.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    /// <summary>Mindestens 1,5 s warten, danach bis zu 6 s (ab Seitenwechsel), bis keine Ladeanzeige mehr sichtbar ist.</summary>
    private async Task WaitLoadedAsync()
    {
        var sw = Stopwatch.StartNew();
        await Idle();
        await Task.Delay(1500);
        while (sw.ElapsedMilliseconds < 6000 && IsLoading()) await Task.Delay(150);
        if (IsLoading()) Add("warning", "Ladeanzeige nach 6 s noch sichtbar");
        await Task.Delay(200);
        await Idle();
        _win.UpdateLayout();
    }

    private bool IsLoading()
    {
        var texts = new[] { Loc.T("fr_loading"), Loc.T("prf_loading") };
        foreach (var d in Walk(_win))
        {
            if (d is TextBlock tb && texts.Contains(tb.Text)) return true;
            if (d is ProgressBar { IsIndeterminate: true }) return true;
        }
        return false;
    }

    // ---------- Screenshot ----------

    private void Capture(Step step, Window window)
    {
        var w = (int)Math.Ceiling(window.ActualWidth);
        var h = (int)Math.Ceiling(window.ActualHeight);
        // play-small liegt im 1440x900-Ordner, weil die Vorschau im Workflow nur dort sucht
        var rel = $"{UiTestMode.Lang}/{(step.Id == "play-small" ? "1440x900" : _size)}/{step.Id}.png";
        var path = Path.Combine(UiTestMode.OutDir, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(window);
        var stride = w * 4;
        var pixels = new byte[stride * h];
        rtb.CopyPixels(pixels, stride, 0);
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        var same = true;
        for (var i = 1; i < words.Length; i++) if (words[i] != words[0]) { same = false; break; }
        if (same) Add("error", "Screenshot ist leer: alle Pixel haben dieselbe Farbe");

        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = File.Create(path)) enc.Save(fs);
        lock (_gate) _screens.Add(new Screen(step.Id, _size, rel, step.Description));
        UiTestMode.Log($"SHOT {rel} ({w}x{h})");
    }

    // ---------- Prüfungen ----------

    private void Add(string severity, string message)
    {
        if (!_seen.Add(severity + "|" + message)) return;
        lock (_gate) _checks.Add(new Check(_page, _size, severity, message));
    }

    /// <summary>Sichtbare Elemente des Fensters (unsichtbare samt Unterbaum werden übersprungen).</summary>
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d is UIElement { IsVisible: false }) continue;
            yield return d;
            for (var i = VisualTreeHelper.GetChildrenCount(d) - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(d, i));
        }
    }

    private static IEnumerable<Run> Runs(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is Run r) yield return r;
            else if (inline is Span s) foreach (var x in Runs(s.Inlines)) yield return x;
        }
    }

    private static string Short(string s)
    {
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 40 ? s[..40] + "…" : s;
    }

    private static string Named(FrameworkElement e) => string.IsNullOrEmpty(e.Name) ? "" : $" [Element {e.Name}]";

    private bool IsKey(string? text)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t)) return false;
        _keys ??= new HashSet<string>(Strings.De.Keys.Concat(Strings.En.Keys).Concat(Strings.Zh.Keys).Concat(Strings.Ru.Keys).Concat(Strings.Ar.Keys));
        return _keys.Contains(t) || KeyLike.IsMatch(t);
    }

    private void CheckTree(Window window)
    {
        foreach (var d in Walk(window))
        {
            // (e) Liste der Seite leer, obwohl die Beispieldaten sie füllen sollen (nur Seiten mit Beispielliste)
            if (d is ItemsControl { Name: "LbList" or "RmList" } list && list.Items.Count == 0 && _page is "leaderboard" or "roadmap")
                Add("warning", $"Liste leer [Element {list.Name}]");
            if (d is not TextBlock tb) continue;
            // (a) Textschlüssel statt Text: Übersetzung fehlt oder falscher Schlüssel
            if (IsKey(tb.Text)) Add("error", $"Textschlüssel statt Text sichtbar: \"{Short(tb.Text)}\"{Named(tb)}");
            foreach (var run in Runs(tb.Inlines))
                if (IsKey(run.Text)) Add("error", $"Textschlüssel statt Text sichtbar: \"{Short(run.Text)}\"{Named(tb)}");
            // (b) abgeschnittene oder überlaufende Texte
            if (string.IsNullOrWhiteSpace(tb.Text) || tb.ActualWidth <= 0 || tb.ActualHeight <= 0) continue;
            try { CheckFit(tb); } catch (Exception ex) { UiTestMode.Log("RUNNER fit check skipped: " + ex.Message); }
        }
    }

    private void CheckFit(TextBlock tb)
    {
        var availW = tb.ActualWidth - tb.Padding.Left - tb.Padding.Right;
        if (tb.TextTrimming != TextTrimming.None)
        {
            // Text über FormattedText messen, ohne das Layout des echten Elements anzufassen
            var ft = new FormattedText(tb.Text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.Black,
                VisualTreeHelper.GetDpi(tb).PixelsPerDip);
            bool trimmed;
            if (tb.TextWrapping == TextWrapping.NoWrap) trimmed = ft.Width > availW + 1;
            else
            {
                ft.MaxTextWidth = Math.Max(1, availW);
                trimmed = ft.Height > tb.ActualHeight - tb.Padding.Top - tb.Padding.Bottom + 1;
            }
            if (trimmed) Add("warning", $"Text wird abgeschnitten: \"{Short(tb.Text)}\"{Named(tb)}");
        }
        else if (tb.TextWrapping == TextWrapping.NoWrap && VisualTreeHelper.GetParent(tb) is FrameworkElement parent
                 && parent.ActualWidth > 0 && tb.DesiredSize.Width > parent.ActualWidth + 1)
            Add("warning", $"Text ohne Umbruch ist breiter als sein Rahmen: \"{Short(tb.Text)}\"{Named(tb)}");
    }

    private static string UiLogFile => Path.Combine(UiTestMode.OutDir, "ui-test.log");

    private static long LogLength(string file)
    {
        try { return File.Exists(file) ? new FileInfo(file).Length : 0; } catch (IOException) { return 0; }
    }

    private static void ReadNew(string file, ref long pos, Action<string> onLine)
    {
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var end = fs.Length;
            if (end < pos) pos = 0;
            fs.Seek(pos, SeekOrigin.Begin);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            string? line;
            while ((line = sr.ReadLine()) != null) onLine(line);
            pos = end;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (IOException) { }
    }

    /// <summary>(c) Unbehandelte Fehler und blockierte Dialoge, (d) fehlende Beispieldaten – jeweils seit der letzten Seite.</summary>
    private void CheckLogs()
    {
        ReadNew(UiLogFile, ref _uiLogPos, raw =>
        {
            var line = StampRx.Replace(raw, "");
            if (line.StartsWith("Unhandled", StringComparison.Ordinal) || line.StartsWith("Unobserved task", StringComparison.Ordinal))
                Add("error", "Unbehandelter Fehler: " + Cut(line));
            else if (line.StartsWith("DIALOG blocked", StringComparison.Ordinal))
                Add("warning", "Dialog unterdrückt (Testmodus): " + Cut(line["DIALOG blocked".Length..].Trim()));
            else if (line.StartsWith("HTTP MISS", StringComparison.Ordinal))
            {
                if (line.Contains("api.github.com", StringComparison.OrdinalIgnoreCase) || line.Contains("/releases", StringComparison.OrdinalIgnoreCase)) return;
                var m = ActionRx.Match(line);
                if (line.Contains("[POST") && m.Success && (WriteActions.Contains(m.Groups[1].Value) || m.Groups[1].Value.StartsWith("delete", StringComparison.OrdinalIgnoreCase)
                                                             || m.Groups[1].Value.StartsWith("discord", StringComparison.OrdinalIgnoreCase))) return;
                Add("warning", "Beispieldaten fehlen: " + Cut(line));
            }
            else if (line.StartsWith("ACCOUNT MISS", StringComparison.Ordinal))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 2 && WriteCommands.Contains(parts[2])) return;
                Add("warning", "Beispieldaten fehlen: " + Cut(line));
            }
        });
        // Das Launcher-Protokoll (launcher.log unter appdata): Fehler, die die App selbst als „Unhandled“ aufschreibt
        ReadNew(AppPaths.LogFile, ref _appLogPos, line =>
        {
            if (line.Contains("Unhandled", StringComparison.Ordinal)) Add("error", "Launcher-Protokoll: " + Cut(line));
        });
    }

    private static string Cut(string s) => s.Length > 300 ? s[..300] + "…" : s;

    // ---------- Ende ----------

    private void WriteManifest()
    {
        object doc;
        lock (_gate)
            doc = new
            {
                lang = UiTestMode.Lang,
                screens = _screens.Select(s => new { page = s.Page, size = s.Size, file = s.File, description = s.Description }).ToArray(),
                checks = _checks.Select(c => new { page = c.Page, size = c.Size, severity = c.Severity, message = c.Message }).ToArray()
            };
        var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        File.WriteAllText(Path.Combine(UiTestMode.OutDir, "manifest.json"), json, new UTF8Encoding(false));
    }

    private void Finish(int code, string? error)
    {
        lock (_gate) { if (_finished) return; _finished = true; }
        _watchdog?.Dispose();
        if (error != null) lock (_gate) _checks.Add(new Check(_page, _size, "error", error));
        try { WriteManifest(); }
        catch (Exception ex) { UiTestMode.Log("RUNNER manifest failed: " + ex.Message); code = 1; }
        UiTestMode.Log($"RUNNER end, exit {code}: {_screens.Count} screens, {_checks.Count} checks");
        Application.Current.Shutdown(code);
    }

    /// <summary>Läuft auf einem Hintergrundthread, damit es auch greift, wenn die Oberfläche hängt.</summary>
    private void OnWatchdog()
    {
        lock (_gate)
        {
            if (_finished) return;
            _finished = true;
            _checks.Add(new Check(_page, _size, "error", $"Zeitüberschreitung: der Testlauf dauerte länger als {Limit.TotalMinutes:0} Minuten (zuletzt Seite {_page})"));
        }
        try { WriteManifest(); } catch (Exception ex) { UiTestMode.Log("RUNNER manifest failed: " + ex.Message); }
        UiTestMode.Log("RUNNER watchdog: timeout, exit 3");
        Environment.Exit(3);
    }
}
