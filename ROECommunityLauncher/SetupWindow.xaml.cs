using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

public partial class SetupWindow : Window
{
    private readonly UserSettings _u;
    private readonly LauncherConfig _cfg;
    private readonly Stack<int> _history = new();
    private readonly List<SteamInstall> _installs = new();
    private int _page = -1;
    private string? _gameRoot;
    private CancellationTokenSource? _cts;
    private bool _downloading, _gateOk;

    public SetupWindow(UserSettings u, LauncherConfig cfg)
    {
        InitializeComponent();
        Height = Math.Min(700, SystemParameters.WorkArea.Height - 16);
        SourceInitialized += (_, _) => { if (WindowFrame.Apply(this)) FrameBorder.BorderThickness = new Thickness(0); };
        _u = u; _cfg = cfg;
        var stored = RoeSettings.Load();
        _gameRoot = GameValidator.FindClientRoot(stored.Client);
        VoiceCheck.IsChecked = stored.Voice ?? true;
        TargetBox.Text = AppPaths.DefaultInstallDir;

        var gate = DownloadService.Evaluate(_cfg);
        _gateOk = gate.Ok;
        GateText.Text = gate.Ok ? Loc.T("su_dl_on") : Loc.T("su_dl_off");
        StartButton.IsEnabled = gate.Ok;
        BuildLanguageChips();
        TargetBox.IsEnabled = TargetBrowse.IsEnabled = gate.Ok;
        GoTo(0, push: false);
    }

    /// <summary>Sprachwahl gleich auf der ersten Seite, damit niemand erst die Einstellungen suchen muss.</summary>
    private void BuildLanguageChips()
    {
        LangPanel.Children.Clear();
        foreach (var (code, name) in Loc.Languages)
        {
            var chip = new RadioButton { Content = name, Tag = code, GroupName = "setuplang", Style = (Style)FindResource("LangChip"), IsChecked = Loc.Lang == code };
            Ui.SetKeepCase(chip, true);
            chip.Checked += Lang_Checked;
            LangPanel.Children.Add(chip);
        }
    }

    private void Lang_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string code } || code == Loc.Lang) return;
        _u.Language = code;
        SettingsService.Save(_u);
        Loc.Set(code);
        GateText.Text = _gateOk ? Loc.T("su_dl_on") : Loc.T("su_dl_off");
        GoTo(_page, push: false);
    }

    /// <summary>Nur für den UI-Testlauf: eine Seite ohne Klicks zeigen.</summary>
    internal void ShowPageForTest(int page) => GoTo(page, push: false);

    private void GoTo(int page, bool push = true)
    {
        if (push && _page >= 0) _history.Push(_page);
        _page = page;
        PageScroll.ScrollToTop();
        P0.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
        P1.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
        P2.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
        P3.Visibility = page == 3 ? Visibility.Visible : Visibility.Collapsed;
        (StepText.Text, TitleText.Text) = page switch
        {
            0 => (Loc.T("su_step_welcome"), Loc.T("su_t_welcome")),
            1 => (Loc.T("su_step_exist"), Loc.T("su_t_exist")),
            2 => (Loc.T("su_step_new"), Loc.T("su_t_new")),
            _ => (Loc.T("su_step_done"), Loc.T("su_t_done"))
        };
        TitleText.Text = TitleText.Text.ToUpper(MainWindow.UiCulture);
        if (page == 1) Scan();
        if (page == 3) SummaryGame.Text = _gameRoot ?? Loc.T("su_none");
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        BackButton.IsEnabled = _history.Count > 0 && !_downloading;
        NextButton.Visibility = _page == 0 ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Content = Loc.T(_page == 3 ? "btn_finish" : "btn_next").ToUpper(MainWindow.UiCulture);
        NextButton.IsEnabled = !_downloading && (_page is 1 or 2 ? _gameRoot != null : true);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ChooseExisting_Click(object sender, RoutedEventArgs e) => GoTo(1);
    private void ChooseNew_Click(object sender, RoutedEventArgs e) => GoTo(2);

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_history.Count > 0) GoTo(_history.Pop(), push: false);
    }

    private async void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_page == 3) { Finish(); return; }
        if (_gameRoot == null) return;
        // Spielversion prüfen, bevor es weitergeht
        NextButton.IsEnabled = false;
        var root = _gameRoot;   // die Auswahl kann sich während der Prüfung ändern
        try
        {
            await Task.Run(() => GameFiles.ValidateClient(root));
            if (root == _gameRoot) GoTo(3); else UpdateButtons();
        }
        catch (Exception ex)
        {
            if (root == _gameRoot) Dlg.Show(this, ex.Message, Loc.T("su_version_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            UpdateButtons();
        }
    }

    private void Finish()
    {
        if (_gameRoot != null)
        {
            var s = RoeSettings.Load();
            s.Client = _gameRoot;
            s.Voice = VoiceCheck.IsChecked == true;
            s.Save();
            _u.SetupDone = true;
            SettingsService.Save(_u);
        }
        Close();
    }

    // ----- Seite 1 -----
    private void Scan()
    {
        var manual = _installs.Where(i => i.Manual).ToList();
        _installs.Clear();
        _installs.AddRange(manual);
        try { _installs.AddRange(SteamLocator.FindInstalls(_cfg.SteamAppId).Where(f => !manual.Any(m => SamePath(m.Path, f.Path)))); }
        catch (Exception ex) { ROECommunityLauncher.Services.Log.Write("Scan: " + ex); }
        // Bereits eingestellten bzw. zuletzt gewählten Spielordner vorauswählen (ggf. als manuellen Eintrag ergänzen)
        var cur = _gameRoot != null ? GameFiles.GameBase(_gameRoot) : null;
        var curIdx = cur != null ? _installs.FindIndex(i => SamePath(i.Path, cur)) : -1;
        if (cur != null && curIdx < 0) { _installs.Insert(0, new SteamInstall { Path = cur, Manual = true }); curIdx = 0; }
        InstallList.ItemsSource = null;
        InstallList.ItemsSource = _installs;
        ScanText.Text = _installs.Count > 0 ? Loc.T("su_scan_found", _installs.Count) : Loc.T("su_scan_none");
        if (_installs.Count > 0) InstallList.SelectedIndex = curIdx >= 0 ? curIdx : 0; else UpdateButtons();
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private void Rescan_Click(object sender, RoutedEventArgs e) => Scan();

    private void InstallList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InstallList.SelectedItem is SteamInstall si)
        {
            // gleicher Hauptordner: gewählte Variante (XVersion) beibehalten
            if (_gameRoot == null || !SamePath(si.Path, GameFiles.GameBase(_gameRoot))) _gameRoot = si.Path;
            UpdateButtons();
        }
    }

    private void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("dlg_folder_title") };
        if (dlg.ShowDialog(this) != true) return;
        var root = GameValidator.FindClientRoot(dlg.FolderName);
        if (root == null) { Dlg.Show(this, Loc.T("dlg_noexe"), Loc.T("dlg_invalid_folder"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _installs.Insert(0, new SteamInstall { Path = root, Manual = true });
        InstallList.ItemsSource = null;
        InstallList.ItemsSource = _installs;
        InstallList.SelectedIndex = 0;
    }

    // ----- Seite 2 -----
    private void SteamInstall_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ActivityLog.Sys($"steam://install/{_cfg.SteamAppId}");
            Process.Start(new ProcessStartInfo($"steam://install/{_cfg.SteamAppId}") { UseShellExecute = true });
            SteamResultText.Text = Loc.T("su_steam_opened");
        }
        catch (Exception ex) { SteamResultText.Text = Loc.T("su_steam_err", ex.Message); }
    }

    private void SteamRescan_Click(object sender, RoutedEventArgs e)
    {
        SteamInstall? found = null;
        try { found = SteamLocator.FindInstalls(_cfg.SteamAppId).FirstOrDefault(); }
        catch (Exception ex) { ROECommunityLauncher.Services.Log.Write("Scan: " + ex); }
        if (found != null) { _gameRoot = found.Path; SteamResultText.Text = Loc.T("su_found", found.Path); }
        else SteamResultText.Text = Loc.T("su_notfound");
        UpdateButtons();
    }

    private void TargetBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Loc.T("su_target") };
        if (dlg.ShowDialog(this) == true) TargetBox.Text = dlg.FolderName;
    }

    private async void StartDownload_Click(object sender, RoutedEventArgs e)
    {
        if (_downloading) return;
        var target = TargetBox.Text.Trim();
        if (target == "" || !Path.IsPathRooted(target))
        {
            Dlg.Show(this, Loc.T("su_dl_abs"), Loc.T("su_target"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _downloading = true;
        _cts = new CancellationTokenSource();
        StartButton.IsEnabled = false; CancelButton.IsEnabled = true; TargetBox.IsEnabled = false;
        UpdateButtons();
        try
        {
            ProgressText.Text = Loc.T("su_dl_manifest");
            var manifest = await DownloadService.FetchManifestAsync(_cfg, _cts.Token);
            var gb = manifest.TotalSize / 1024.0 / 1024 / 1024;
            var host = new Uri(_cfg.ManifestUrl).Host;
            if (Dlg.Show(this, Loc.T("su_dl_confirm", manifest.Version, manifest.Files.Count, gb, host, target),
                Loc.T("su_dl_confirm_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            { ProgressText.Text = Loc.T("play_cancelled"); return; }

            await DownloadService.InstallAsync(manifest, target, new Progress<DownloadProgress>(UpdateProgress), _cts.Token);
            _gameRoot = GameValidator.FindClientRoot(target)
                        ?? throw new InvalidDataException(Loc.T("su_dl_noexe", GameValidator.ClientExe));
            ProgressText.Text = Loc.T("su_dl_done");
            Bar.Value = 100;
        }
        catch (OperationCanceledException) { ProgressText.Text = Loc.T("su_dl_paused"); }
        catch (Exception ex)
        {
            ROECommunityLauncher.Services.Log.Write("Download: " + ex);
            ProgressText.Text = Loc.T("play_error", ex.Message);
            Dlg.Show(this, ex.Message, Loc.T("su_dl_failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _downloading = false;
            CancelButton.IsEnabled = false;
            var gate = DownloadService.Evaluate(_cfg);
            StartButton.IsEnabled = gate.Ok; TargetBox.IsEnabled = gate.Ok;
            UpdateButtons();
        }
    }

    private void UpdateProgress(DownloadProgress p)
    {
        Bar.Value = p.BytesTotal == 0 ? 0 : p.BytesDone * 100.0 / p.BytesTotal;
        var mb = p.BytesPerSecond / 1024 / 1024;
        var remaining = p.BytesPerSecond > 1 ? TimeSpan.FromSeconds((p.BytesTotal - p.BytesDone) / p.BytesPerSecond) : (TimeSpan?)null;
        ProgressText.Text = Loc.T("su_dl_progress", p.FileIndex, p.FileCount, p.CurrentFile, p.BytesDone / 1024 / 1024, p.BytesTotal / 1024 / 1024, mb) +
                            (remaining is { } r ? Loc.T("su_dl_eta", (int)r.TotalMinutes) : "");
    }

    private void CancelDownload_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_downloading)
        {
            if (Dlg.Show(this, Loc.T("su_dl_running"), Loc.T("su_dl_running_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            { e.Cancel = true; return; }
            _cts?.Cancel();
        }
        base.OnClosing(e);
    }
}
