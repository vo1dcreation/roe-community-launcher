using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Seite „Transparenz“: was der Launcher tut, live aus dem laufenden Programm.</summary>
public partial class MainWindow
{
    private bool _transBuilt, _activityHooked, _diagRunning;
    private string _transSig = "";   // Werte, die auf der Seite stehen: ändern sie sich, wird neu gebaut
    private TextBox? _activityBox, _diagBox;
    private TextBlock? _exeHash, _dllHash;
    private Button? _diagButton;

    private Style Sty(string key) => (Style)FindResource(key);
    private Brush Muted => (Brush)FindResource("MutedBrush");

    private TextBlock Para(string text, bool muted = false, double size = 15, double bottom = 8) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size,
        Foreground = muted ? Muted : Brushes.White, Margin = new Thickness(0, 0, 0, bottom)
    };

    private UIElement Item(string head, string body)
    {
        var p = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        p.Children.Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, FontSize = 15 });
        p.Children.Add(new TextBlock { Text = body, Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 3, 0, 0) });
        return p;
    }

    private Border Card(string title, params UIElement[] content)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title.ToUpper(UiCulture), Style = Sty("SectionLabel") });
        foreach (var c in content) panel.Children.Add(c);
        return new Border { Style = Sty("Card"), Child = panel };
    }

    private static Button Btn(string text, RoutedEventHandler click)
    {
        var b = new Button { Content = text.ToUpper(UiCulture), Padding = new Thickness(12, 6, 12, 6), FontSize = 13, Margin = new Thickness(0, 0, 8, 6) };
        b.Click += click;
        return b;
    }

    private static UIElement Row(params UIElement[] buttons)
    {
        var p = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var b in buttons) p.Children.Add(b);
        return p;
    }

    private TextBlock Mono() => new()
    {
        Text = Loc.T("tr_hash_calc"), Foreground = Muted, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 0, 0, 12)
    };

    /// <summary>vo1dcreation-Zeichen (Vektor, wie auf void-creation.de).</summary>
    private static Viewbox VcreationMark(double size)
    {
        var c = new Canvas { Width = 99, Height = 93 };
        foreach (var (d, col) in new[]
        {
            ("M6.1 2.2 L1.1 10.9 L43.1 91.1 L55.2 91.9 Z", "#1C6EB7"),
            ("M93.5 2.4 L65.6 51.1 L70.4 61.1 L97.6 11.6 Z", "#1C6EB7"),
            ("M6.4 2 L55.5 91.8 L65.8 70.2 L34 12.8 L44.4 11.8 L38.4 1.6 Z", "#34A9DF"),
            ("M92.5 1.8 L61.5 1.6 L55.5 11.8 L65 12.4 L54.6 31.4 L65.5 51.2 Z", "#34A9DF"),
        })
            c.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse(d), Fill = (Brush)new BrushConverter().ConvertFromString(col)! });
        return new Viewbox { Width = size, Height = size * 93 / 99, Child = c, FlowDirection = FlowDirection.LeftToRight };   // Logo nie spiegeln (Arabisch)
    }

    /// <summary>Aufklappbarer Abschnitt: Kopfzeile mit Titel und Kurzbeschreibung, Inhalt erst auf Klick.</summary>
    private Border Fold(string icon, string title, string summary, params UIElement[] content)
    {
        var body = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var c in content) body.Children.Add(c);
        var chevron = new TextBlock { Text = "", Style = Sty("Icon"), FontSize = 13, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
        var head = new DockPanel();
        DockPanel.SetDock(chevron, Dock.Right); head.Children.Add(chevron);
        var ic = new TextBlock { Text = icon, Style = Sty("Icon"), FontSize = 16, Foreground = (Brush)FindResource("OrangeBrush"), Width = 30, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(ic);
        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = title.ToUpper(UiCulture), Style = Sty("SectionLabel"), Margin = new Thickness(0) });
        txt.Children.Add(new TextBlock { Text = summary, Foreground = Muted, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
        head.Children.Add(txt);
        var toggle = new Button { Content = head, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(toggle, title);
        toggle.Click += (_, _) =>
        {
            var open = body.Visibility != Visibility.Visible;
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = open ? "" : "";
        };
        var panel = new StackPanel();
        panel.Children.Add(toggle);
        panel.Children.Add(body);
        return new Border { Style = Sty("Card"), Child = panel, Margin = new Thickness(0, 0, 0, 12) };
    }

    private void BuildTransparencyPage()
    {
        var sig = $"{SelectedServer?.Address}|{_cfg.SourceUrl}|{_cfg.DownloadEnabled}|{_cfg.ManifestUrl}|{_cfg.UpdateRepo}|{_u.CheckUpdates}|{_cfg.NewsUrl}|{_cfg.SupportUrl}|{ReportService.CommunityOff}|{_u.ChatStore}|{_s.Client}";
        if (_transBuilt && (sig == _transSig || _diagRunning)) return;   // laufende Diagnose nicht wegwerfen
        _transBuilt = true;
        _transSig = sig;
        TransHost.Children.Clear();
        var version = UpdateService.Current.ToString(3);
        var sourceOk = Uri.TryCreate(_cfg.SourceUrl, UriKind.Absolute, out var su) && su.Scheme == Uri.UriSchemeHttps;

        TransHost.Children.Add(new TextBlock { Text = Loc.T("tr_title").ToUpper(UiCulture), FontSize = 38, FontWeight = FontWeights.Black });
        TransHost.Children.Add(Para(Loc.T("tr_intro"), true, 15, 18));

        // Herausgeber
        var pub = new Grid();
        pub.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pub.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var markBox = new Border { Width = 96, Height = 96, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(0x22, 0x34, 0xA9, 0xDF)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x34, 0xA9, 0xDF)), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 20, 0) };
        markBox.Child = new Grid { Children = { VcreationMark(58) } };
        ((Grid)markBox.Child).Children[0].SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        ((Grid)markBox.Child).Children[0].SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        pub.Children.Add(markBox);
        var info = new StackPanel();
        info.Children.Add(new TextBlock { Text = Loc.T("tr_pub_h").ToUpper(UiCulture), Style = Sty("SectionLabel"), Margin = new Thickness(0, 0, 0, 4) });
        var name = new TextBlock { FontSize = 26, FontWeight = FontWeights.Black, Margin = new Thickness(0, 0, 0, 2) };
        name.Inlines.Add(new System.Windows.Documents.Run("vo1d") { Foreground = new SolidColorBrush(Color.FromRgb(0x34, 0xA9, 0xDF)) });
        name.Inlines.Add(new System.Windows.Documents.Run("creation"));
        info.Children.Add(name);
        info.Children.Add(Para(Loc.T("tr_pub_d"), true, 15, 10));
        info.Children.Add(Para(Loc.T("tr_pub_meta", version), true, 13, 6));
        var buttons = new List<UIElement>();
        var web = new Button { Style = Sty("PrimaryButton"), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 6), FontSize = 13 };
        web.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = "", Style = Sty("Icon") }, new TextBlock { Text = "void-creation.de", FontWeight = FontWeights.Bold } } };
        web.Click += (_, _) => OpenUrl(CreatorUrl);
        buttons.Add(web);
        if (sourceOk)
        {
            buttons.Add(Btn(Loc.T("tr_src_open"), (_, _) => OpenUrl(_cfg.SourceUrl)));
            buttons.Add(Btn(Loc.T("star_btn"), (_, _) => OpenUrl(_cfg.SourceUrl)));
        }
        buttons.Add(Btn(Loc.T("tr_btn_tech"), (_, _) => OpenUrl(TechUrl)));
        info.Children.Add(Row(buttons.ToArray()));
        Grid.SetColumn(info, 1); pub.Children.Add(info);
        TransHost.Children.Add(new Border { Style = Sty("Card"), Child = pub, Margin = new Thickness(0, 0, 0, 12), BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x34, 0xA9, 0xDF)) });

        // Grundsätze: immer sichtbar, kurz
        TransHost.Children.Add(Card(Loc.T("tr_dec_h"),
            new[] { "tr_dec1", "tr_dec2", "tr_dec3", "tr_dec4", "tr_dec5" }.Select(k => (UIElement)Para("• " + Loc.T(k), false, 14, 6)).ToArray()));
        TransHost.Children.Add(Para(Loc.T("tr_details"), true, 14, 10));

        // Herkunft & Prüfsummen
        _exeHash = Mono();
        _dllHash = Mono();
        TransHost.Children.Add(Fold("", Loc.T("tr_orig_h"), Loc.T("tr_orig_s"),
            Item(Loc.T("tr_o1_h", version), Loc.T("tr_o1_d")),
            _exeHash,
            Item(Loc.T("tr_o2_h"), Loc.T("tr_o2_d")),
            Item(Loc.T("tr_o3_h", VoiceService.VoiceFile), Loc.T("tr_o3_d")),
            _dllHash,
            sourceOk ? new TextBlock { Height = 0 } : Para(Loc.T("tr_src_none"), true, 14)));
        _ = FillHashesAsync();

        // Netzwerk
        var server = SelectedServer?.Address ?? "–";
        var dl = _cfg.DownloadEnabled && Uri.TryCreate(_cfg.ManifestUrl, UriKind.Absolute, out var mu) ? Loc.T("tr_net6_on", mu.Host) : Loc.T("tr_net6_off");
        var upd = UpdateService.Configured(_cfg.UpdateRepo) && _u.CheckUpdates ? Loc.T("tr_net4_on", _cfg.UpdateRepo) : Loc.T("tr_net4_off");
        TransHost.Children.Add(Fold("", Loc.T("tr_net_h"), Loc.T("tr_net_s"),
            Item(Loc.T("tr_net1_h", RoePaths.LobbyPort), Loc.T("tr_net1_d", server)),
            Item(Loc.T("tr_net2_h", RoePaths.AccountPort), Loc.T("tr_net2_d")),
            Item(Loc.T("tr_net3_h"), Loc.T("tr_net3_d")),
            Item(Loc.T("tr_net4_h"), upd),
            Item(Loc.T("tr_net8_h"), NewsService.Configured(_cfg.NewsUrl) ? Loc.T("tr_net8_on", new Uri(_cfg.NewsUrl).Host) : Loc.T("tr_net8_off")),
            Item(Loc.T("tr_net5_h"), Loc.T("tr_net5_d")),
            Item(Loc.T("tr_net6_h"), dl),
            Item(Loc.T("tr_net9_h"), ReportService.Configured(_cfg.SupportUrl) && Uri.TryCreate(_cfg.SupportUrl, UriKind.Absolute, out var rs) ? Loc.T("tr_net9_on", rs.Host) : Loc.T("tr_net9_off")),
            Item(Loc.T("tr_net11_h"), Loc.T("tr_net11_d")),
            Item(Loc.T("tr_net12_h"), Loc.T("tr_net12_d")),
            Item(Loc.T("tr_net17_h"), Loc.T("tr_net17_d")),
            Item(Loc.T("tr_net13_h"), Loc.T("tr_net13_d")),
            Item(Loc.T("tr_net14_h"), Loc.T("tr_net14_d")),
            Item(Loc.T("tr_net10_h"), StreamService.FeedUrl(_cfg.SupportUrl) is { } sf ? Loc.T("tr_net10_on", new Uri(sf).Host) : Loc.T("tr_net10_off")),
            Item(Loc.T("tr_net15_h"), Loc.T("tr_net15_d")),
            Item(Loc.T("tr_net16_h"), Loc.T("tr_net16_d")),
            Item(Loc.T("tr_net7_h"), Loc.T("tr_net7_d"))));

        // Dateien
        TransHost.Children.Add(Fold("", Loc.T("tr_files_h"), Loc.T("tr_files_s"),
            Item(RoePaths.Root, Loc.T("tr_f1_d")),
            Item(RoePaths.SettingsFile, Loc.T("tr_f2_d")),
            Item(AppPaths.ConfigDir, Loc.T("tr_f3_d")),
            Item(Loc.T("tr_f4_h"), Loc.T("tr_f4_d", VoiceService.VoiceFile, VoiceService.BackupName)),
            Item(ChatHistory.Dir, Loc.T(_u.ChatStore ? "tr_f5_on" : "tr_f5_off")),
            Item(Loc.T("tr_f6_h"), Loc.T("tr_f6_d")),
            Item(Loc.T("tr_f7_h"), Loc.T("tr_f7_d")),
            Row(Btn(Loc.T("tr_open_roe"), (_, _) => OpenFolder(RoePaths.Root)),
                Btn(Loc.T("tr_open_launcher"), (_, _) => OpenFolder(AppPaths.ConfigDir)))));

        // System
        var groupId = RoePaths.IsClient(_s.Client) ? RoePaths.GroupId(_s.Client) : "<ID>";
        TransHost.Children.Add(Fold("", Loc.T("tr_sys_h"), Loc.T("tr_sys_s"),
            Item(Loc.T("tr_s1_h"), Loc.T("tr_s1_d", groupId) + "\n" + Loc.T("tr_s1_b")),
            Item(Loc.T("tr_s2_h"), Loc.T("tr_s2_d", VoiceService.VoiceFile)),
            Item(Loc.T("tr_s3_h"), Loc.T("tr_s3_d")),
            Item(Loc.T("tr_s4_h"), $"{RoePaths.ClientExe} -language=en -garena -uid=<ID> -server=<IP>:{RoePaths.LobbyPort}")));

        // Live-Protokoll
        _activityBox = new TextBox { IsReadOnly = true, Height = 210, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FontSize = 14, FlowDirection = FlowDirection.LeftToRight };
        foreach (var e in ActivityLog.Snapshot()) _activityBox.AppendText(e + "\n");
        if (!_activityHooked)
        {
            _activityHooked = true;
            ActivityLog.Added += e => Dispatcher.BeginInvoke(() => { if (_activityBox == null) return; AppendCapped(_activityBox, e.ToString()); });
        }
        var box = _activityBox;
        TransHost.Children.Add(Fold("", Loc.T("tr_log_h"), Loc.T("tr_log_d"),
            box,
            Row(Btn(Loc.T("btn_openlog"), (_, _) => OpenFolder(AppPaths.ConfigDir)),
                Btn(Loc.T("tr_log_copy"), (_, _) => { try { Clipboard.SetText(box.Text); } catch { } }))));

        // Diagnose
        _diagBox = new TextBox { IsReadOnly = true, Height = 190, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FontSize = 14, FlowDirection = FlowDirection.LeftToRight };
        _diagButton = Btn(Loc.T("tr_diag_btn"), async (_, _) => await RunDiagnosticAsync());
        TransHost.Children.Add(Fold("", Loc.T("tr_diag_h"), Loc.T("tr_diag_d"), Row(_diagButton), _diagBox));
    }

    private async Task FillHashesAsync()
    {
        var exeBox = _exeHash!; var dllBox = _dllHash!;
        var exe = Environment.ProcessPath ?? "";
        try
        {
            var h = await Task.Run(() => Hashing.Sha256File(exe));
            var dll = typeof(MainWindow).Assembly.Location;
            var text = $"{exe}\nSHA-256: {h}";
            if (dll != "" && !string.Equals(dll, exe, StringComparison.OrdinalIgnoreCase))
                text += $"\n{dll}\nSHA-256: {await Task.Run(() => Hashing.Sha256File(dll))}";
            exeBox.Text = text;
        }
        catch (Exception ex) { exeBox.Text = Loc.T("tr_hash_unreadable", ex.Message); }

        var path = VoiceService.BundledDll;
        try
        {
            var h = await Task.Run(() => Hashing.Sha256File(path));
            dllBox.Text = $"{path}\nSHA-256: {h}\n" + (Hashing.Same(h, VoiceService.PublishedSha256) ? Loc.T("tr_hash_ok") : Loc.T("tr_hash_bad", VoiceService.PublishedSha256));
        }
        catch { dllBox.Text = Loc.T("tr_hash_missing", path); }
    }

    private async Task RunDiagnosticAsync()
    {
        BuildTransparencyPage();
        var sv = SelectedServer;
        if (_diagRunning || sv == null || _diagBox == null || _diagButton == null) return;
        var box = _diagBox; var button = _diagButton;
        _diagRunning = true;
        box.Clear();
        button.IsEnabled = false;
        try
        {
            void Report(string line) => Dispatcher.BeginInvoke(() => { box.AppendText(line + "\n"); box.ScrollToEnd(); });
            try { await ServerDiagnostics.RunAsync(sv.Address, Report); }
            catch (Exception ex) { Report("✘ " + ex.Message); }
            await ServerDiagnostics.RunLocalAsync(GameFiles.ChooseFolder(_gameBase, Dx12Box.IsChecked == true, out _), sv.Address, Report);
        }
        catch (Exception ex) { box.AppendText("✘ " + ex.Message + "\n"); }
        finally { button.IsEnabled = true; _diagRunning = false; }
    }
}
