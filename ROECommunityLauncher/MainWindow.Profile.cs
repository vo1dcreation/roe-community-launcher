using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Spielerprofile (ansehen, eigenes bearbeiten) und Postfach (Nachrichten, auch an Spieler, die gerade offline sind).
/// Daten auf der Support-Seite (api/profile.php), Statistik aus Barrufets Rangliste. Kompaktes Menü bei niedrigen Fenstern.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _mailTimer = new() { Interval = TimeSpan.FromMinutes(2) };
    private string _pfName = "";
    private PlayerProfile? _pfProfile;
    private PlayerProfile? _myProfile;
    private string _myProfileKey = "";
    private int _mailUnread = -1;
    private List<MailItem> _mailItems = new();
    /// <summary>Ausgewähltes Gespräch (Name des Partners).</summary>
    private string? _mailPeer;
    private List<string> _mailBlocks = new();
    private LbInfo? _pfLbInfo;
    private string _pfLbBase = "";
    private int _pfLoad;
    private List<string> _myOwned = new();

    private bool ProfileOn => RmWho != null && RoadmapService.Enabled(_cfg.SupportUrl);
    private string MyName => RmWho?.Name ?? "";
    private bool IsMe(string name) => MyName != "" && name.Equals(MyName, StringComparison.OrdinalIgnoreCase);

    private void InitProfile()
    {
        _mailTimer.Tick += async (_, _) => { if (!HoldPolling) await RefreshMailCountAsync(true); };
        SizeChanged += (_, _) => { UpdateScale(); UpdateCompactNav(); };
        // Menüpunkte oder Knöpfe unten kommen und gehen ohne Größenänderung des Fensters
        foreach (var item in NavTop.Children.OfType<RadioButton>().Cast<FrameworkElement>().Concat(NavBottom.Children.OfType<FrameworkElement>()))
        {
            item.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(UpdateCompactNav, DispatcherPriority.Loaded);
            item.SizeChanged += (_, e) => { if (item is Button && e.HeightChanged) UpdateCompactNav(); };
        }
        Activated += (_, _) => ShowPrivacyOnce();
        OnReady(async () =>
        {
            ShowPrivacyOnce();
            UpdateCompactNav();
            _mailTimer.Start();
            await RefreshMailCountAsync(false);
        });
    }

    /// <summary>
    /// Einmal beim ersten Start (bzw. nach dem Update auf diese Version): was der Launcher wohin sendet und dass sich
    /// die Community-Funktionen abschalten lassen. Erst, wenn das Fenster sichtbar ist (nicht beim Autostart im Infobereich).
    /// </summary>
    private void ShowPrivacyOnce()
    {
        if (_u.PrivacyShown || !IsVisible || WindowState == WindowState.Minimized) return;
        _u.PrivacyShown = true;
        SettingsService.Save(_u);
        var host = Uri.TryCreate(_cfg.SupportUrl, UriKind.Absolute, out var u) ? u.Host : "–";
        var r = Dlg.Show(this, Loc.T("privacy_first", host), Loc.T("privacy_first_title"), MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (r == MessageBoxResult.No) ShowPage("trans");
    }

    /// <summary>
    /// Einmal nach dem 5. erfolgreichen Spielstart: Bitte um einen Stern auf GitHub (hilft beim kostenlosen Code-Signing-Zertifikat).
    /// Nur bei sichtbarem Fenster, sonst beim nächsten Mal.
    /// </summary>
    private void ShowStarHintOnce()
    {
        if (_u.StarHintShown || _u.PlayCount < 5 || !IsVisible || WindowState == WindowState.Minimized) return;
        if (!Uri.TryCreate(_cfg.SourceUrl, UriKind.Absolute, out var su) || su.Scheme != Uri.UriSchemeHttps) return;
        _u.StarHintShown = true;
        SettingsService.Save(_u);
        var r = Dlg.Show(this, Loc.T("star_hint_text"), Loc.T("star_hint_title"), MessageBoxButton.YesNo, MessageBoxImage.Information,
            MessageBoxResult.None, Loc.T("star_yes"), Loc.T("star_no"));
        if (r == MessageBoxResult.Yes) OpenUrl(_cfg.SourceUrl);
    }

    /// <summary>Server oder Konto gewechselt: Postfach neu zählen, offene Profil-/Postfach-Seite schließen.</summary>
    private void OnProfileIdentityChanged()
    {
        if (!IsInitialized) return;
        _myProfile = null; _myProfileKey = ""; _mailUnread = -1; _mailItems.Clear(); _mailPeer = null; _mailBlocks.Clear();
        MailTo.Text = ""; MailBody.Text = ""; MailStatus.Text = "";   // Entwurf gehört zum vorigen Konto
        if (MailPage.Visibility == Visibility.Visible || (ProfilePage.Visibility == Visibility.Visible && _pfName != "" && !IsMe(_pfName))) ShowPage("play");
        _ = RefreshMailCountAsync(false);
    }

    // ---------- Kompaktes Menü ----------

    private int _compact;
    private double _uiScale = 1;

    /// <summary>Kleines Fenster: den ganzen Inhalt samt Titelleiste gleichmäßig verkleinern (nie vergrößern, höchstens auf 75 %).</summary>
    private void UpdateScale()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var s = Math.Max(0.75, Math.Min(1, Math.Min(ActualWidth / 1340, ActualHeight / 780)));
        if (s >= 0.999) s = 1;
        if (s == _uiScale) return;
        _uiScale = s;
        RootGrid.LayoutTransform = s == 1 ? Transform.Identity : new ScaleTransform(s, s);
        System.Windows.Shell.WindowChrome.GetWindowChrome(this).CaptionHeight = 52 * s;
    }

    /// <summary>Passen Menü und Knöpfe nicht in die Höhe: Menüpunkte enger, Logo kleiner, Schriftzug aus; reicht das nicht, noch eine Stufe.</summary>
    private void UpdateCompactNav()
    {
        // Höhe in normaler Darstellung: Kopf (173), Menüpunkte zu je 46, Block unten samt Abstand, Fensterrahmen (2)
        var items = NavTop.Children.OfType<RadioButton>().Count(r => r.Visibility == Visibility.Visible);
        var bottom = NavBottom.Children.OfType<FrameworkElement>().Sum(e => e.DesiredSize.Height) + NavBottom.Margin.Bottom + 2;
        var height = ActualHeight / _uiScale;
        // Kompakt: Kopf 125 (Logo 80, ohne Schriftzug), Menüpunkte zu je 38
        var c = ActualHeight <= 0 || height >= 173 + 46 * items + bottom ? 0 : height >= 125 + 38 * items + bottom ? 1 : 2;
        if (c == _compact && SideBar.Resources.Contains("NavHeight")) return;
        _compact = c;
        SideBar.Resources["NavHeight"] = c == 0 ? 46.0 : c == 1 ? 38.0 : 34.0;
        SideLogo.Height = c == 0 ? 104 : c == 1 ? 80 : 60;
        SideLabel.Visibility = c == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- Postfach-Zähler ----------

    private async Task RefreshMailCountAsync(bool notify)
    {
        SpProfileRow.Visibility = ProfileOn ? Visibility.Visible : Visibility.Collapsed;
        if (!ProfileOn) { MailPill.Visibility = Visibility.Collapsed; return; }
        var who = RmWho!;
        var key = who.Server + "|" + who.Name;
        int n;
        if (_myProfileKey != key)
        {
            var me = await ProfileService.MeAsync(_cfg.SupportUrl!, who);
            if (me.Profile == null) { MailPill.Visibility = Visibility.Collapsed; return; }
            if (RmWho?.Server != who.Server || RmWho?.Name != who.Name) return;   // inzwischen gewechselt
            _myProfile = me.Profile; _myProfileKey = key; n = me.Unread;
            _myOwned = me.Owned;
            _ = NotifyNewRewardsAsync(me.Owned);
        }
        else
        {
            var u = await ProfileService.UnreadAsync(_cfg.SupportUrl!, who);
            n = u.Unread;
            // Neue Belohnung, während der Launcher läuft: gleich Bescheid geben
            if (u.Owned != null && RmWho?.Server == who.Server && RmWho?.Name == who.Name)
            {
                _myOwned = u.Owned;
                _ = NotifyNewRewardsAsync(u.Owned);
            }
        }
        if (n < 0 || RmWho?.Server != who.Server || RmWho?.Name != who.Name) return;
        MailPill.Visibility = Visibility.Visible;
        var before = _mailUnread;
        _mailUnread = n;
        SetMailBadge(n);
        if (notify && before >= 0 && n > before && NotifyAny && (!_gameRunning || _u.NotifyWhilePlaying))
            Toast.Show(Loc.T("mbx_title"), n - before == 1 ? Loc.T("mbx_toast_one") : Loc.T("mbx_toast_many", n - before), "✉",
                () => { BringToFront(); _ = OpenMailAsync(null); });
        if (MailPage.Visibility == Visibility.Visible && n > before && before >= 0) await LoadMailAsync();
    }

    /// <summary>Neue Belohnungen seit dem letzten Start: einmal Bescheid geben, Klick öffnet das eigene Profil.</summary>
    private async Task NotifyNewRewardsAsync(List<string> owned)
    {
        var fresh = owned.Where(id => !_u.SeenRewards.Contains(id)).ToList();
        if (fresh.Count == 0) return;
        await RewardService.LoadAsync(_cfg.SupportUrl);
        _u.SeenRewards = _u.SeenRewards.Union(fresh).ToList();
        SettingsService.Save(_u);
        var names = fresh.Select(id => RewardService.Get(id)?.Title).Where(t => !string.IsNullOrEmpty(t)).Distinct().ToList();
        if (names.Count == 0) return;
        var mine = MyName;
        Toast.Show(Loc.T("rw_toast_title"), Loc.T("rw_toast_text", string.Join(", ", names)), "★",
            () => { BringToFront(); if (mine != "") _ = OpenProfileAsync(mine); }, null, Toast.Green);
    }

    private void SetMailBadge(int n)
    {
        MailBadge.Visibility = SpMailBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        MailBadgeText.Text = SpMailBadgeText.Text = n > 99 ? "99+" : n.ToString();
    }

    private async void MailPill_Click(object sender, RoutedEventArgs e) { SetPanel(false); await OpenMailAsync(null); }

    // ---------- Profil ansehen ----------

    private void SpProfile_Click(object sender, RoutedEventArgs e)
    {
        if (!ProfileOn) { Dlg.Show(this, Loc.T("prf_need_account"), Loc.T("prf_title"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        SetPanel(false);
        _ = OpenProfileAsync(MyName);
    }

    /// <summary>Menü zu einem Spielernamen: Profil, Flüstern, Herausfordern, Freund hinzufügen/entfernen.</summary>
    private void ShowPlayerMenu(string name, UIElement target)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (ProfileOn) menu.Items.Add(ProfileMenuEntry(name));
        if (!IsMe(name))
        {
            var social = _social != null && _social.Token != "";
            if (!social) menu.Items.Add(MenuEntry("\uf05a", Loc.T("lb_need_social"), null));
            else
            {
                if (_feat.Chat) menu.Items.Add(MenuEntry("\uf075", Loc.T("fr_whisper"), () => { SetPanel(true); OpenChannel(name); }));
                if (_feat.Chat && IsFriend(name)) menu.Items.Add(MenuEntry("\uf522", Loc.T("lg_ch_menu"), async () => await ChallengeAsync(name)));
                if (ProfileOn) menu.Items.Add(MenuEntry("\uf0e0", Loc.T("prf_msg_menu"), () => _ = OpenMailAsync(name)));
                if (_feat.Friends)
                    menu.Items.Add(IsFriend(name)
                        ? MenuEntry("\uf235", Loc.T("lb_remove_friend"), async () => { await ConfirmRemoveAsync(name); if (LeaderboardPage.Visibility == Visibility.Visible) RenderLeaderboard(); })
                        : MenuEntry("\uf234", Loc.T("lb_add_friend"), async () => { await FriendActionAsync("add", name); if (LeaderboardPage.Visibility == Visibility.Visible) RenderLeaderboard(); }));
            }
        }
        if (menu.Items.Count == 0) return;
        menu.IsOpen = true;
    }

    private MenuItem ProfileMenuEntry(string name) => MenuEntry("\uf2bb", Loc.T("prf_view"), () => _ = OpenProfileAsync(name));

    private async Task OpenProfileAsync(string name)
    {
        name = name.Trim();
        if (name == "") return;
        if (!RoadmapService.Enabled(_cfg.SupportUrl)) { Dlg.Show(this, Loc.T("prf_offline"), Loc.T("prf_title"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var load = ++_pfLoad;
        // Von einem Profil zum nächsten: das vorige für „Zurück“ merken
        if (!_navBack && _page == "profile" && !_pfName.Equals(name, StringComparison.OrdinalIgnoreCase)) PushPageHistory();
        _pfName = name; _pfProfile = null;
        ShowPage("profile");
        ProfilePage.ScrollToTop();
        _avatars.Recheck(AvServer, name);   // gerade geändertes Bild sofort zeigen, nicht erst nach 10 Minuten
        RenderProfileHead(name, null);
        RenderProfileBody(null);
        _ = LoadProfileStatsAsync(name, load);
        var server = AvatarService.ServerKey(AvServer);
        var (p, error) = await ProfileService.GetWithErrorAsync(_cfg.SupportUrl!, server, name);
        if (load != _pfLoad) return;
        if (p == null && error != "limit" && IsMe(name))
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (load != _pfLoad || _page != "profile" || !IsMe(name) || AvatarService.ServerKey(AvServer) != server) return;
            (p, error) = await ProfileService.GetWithErrorAsync(_cfg.SupportUrl!, server, name);
            if (load != _pfLoad) return;
        }
        if (p == null) { PfNote.Text = Loc.T(error == "limit" ? "mbx_err_limit" : "prf_offline"); PfNote.Visibility = Visibility.Visible; return; }
        if (p.Name != "") _pfName = p.Name;
        // Abzeichen und exklusives Titelbild von der Support-Seite holen (beim ersten Mal)
        await RewardService.PrepareAsync(_cfg.SupportUrl, p.Badges.Select(b => b.Id).Append(p.Banner));
        if (load != _pfLoad) return;
        _pfProfile = p;
        if (IsMe(name)) _myProfile = p;
        RenderProfileHead(_pfName, p);
        RenderProfileBody(p);
    }

    /// <summary>Avatar nachgeladen: offenes Profil und Postfach zeigen das neue Bild (Freunde und Chat zeichnen sich selbst neu).</summary>
    private void RefreshAvatarViews()
    {
        if (ProfilePage.Visibility == Visibility.Visible && _pfName != "")
            PfAvatar.Fill = new ImageBrush(_avatars.For(AvServer, _pfName)) { Stretch = Stretch.UniformToFill };
        if (MailPage.Visibility != Visibility.Visible || _mailItems.Count == 0) return;
        RenderMailList();
        // Im offenen Gespräch nur das Bild tauschen, damit markierter Text und Position bleiben
        if (_mailPeer != null && MailFromAvatar.Children.Count > 0 && MailFromAvatar.Children[0] is Rectangle r)
            r.Fill = new ImageBrush(_avatars.For(AvServer, MailFrom.Text)) { Stretch = Stretch.UniformToFill };
    }

    private void RenderProfileHead(string name, PlayerProfile? p)
    {
        var me = IsMe(name);
        PfName.Text = name;
        PfAvatar.Fill = new ImageBrush(_avatars.For(AvServer, name)) { Stretch = Stretch.UniformToFill };
        var friend = _friends?.Friends.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        PfOnline.Visibility = me || friend != null ? Visibility.Visible : Visibility.Collapsed;
        PfOnline.Fill = me ? new SolidColorBrush(Color.FromRgb(0x7F, 0xD6, 0xA0)) : friend != null ? StateBrush(friend) : Brushes.Transparent;
        PfBanner.Background = new ImageBrush(ProfileService.BannerImage(p?.Banner ?? "")) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center, Opacity = 0.9 };
        var country = p?.Country ?? "";
        PfFlag.Source = country != "" ? ProfileService.Flag(country) : null;
        PfFlag.Visibility = PfFlag.Source != null ? Visibility.Visible : Visibility.Collapsed;
        PfCountry.Text = country != "" ? ProfileService.CountryName(country) : "";
        var meta = new List<string> { AvatarService.ServerKey(AvServer).ToUpperInvariant() };
        if (friend != null) meta.Add(FriendState(friend));
        else if (me) meta.Add(Loc.T("prf_you"));
        PfMeta.Text = (PfCountry.Text != "" ? "  ·  " : "") + string.Join("  ·  ", meta);
        RenderBadges(p);

        var social = _social != null && _social.Token != "";
        PfEditButton.Visibility = me && p != null ? Visibility.Visible : Visibility.Collapsed;
        PfBannerButton.Visibility = PfEditButton.Visibility;
        PfAvatarHost.Cursor = me ? Cursors.Hand : null;
        PfAvatarHost.ToolTip = me ? Loc.T("av_change") : null;
        PfFriendText.Text = Loc.T("prf_add_friend").ToUpper(UiCulture);
        PfFriendButton.Visibility = !me && social && _feat.Friends && friend == null ? Visibility.Visible : Visibility.Collapsed;
        PfMsgButton.Visibility = !me && p is { Launcher: true } && ProfileOn ? Visibility.Visible : Visibility.Collapsed;
        PfMsgButton.IsEnabled = p != null && MailAllowed(p);
        PfMsgButton.ToolTip = p == null || MailAllowed(p) ? null : Loc.T(p.Mail == "none" ? "prf_mail_closed" : "prf_mail_friends", name);
        PfMoreButton.Visibility = Visibility.Visible;
        PfNote.Visibility = Visibility.Collapsed;
        if (p != null && !p.Launcher && !me) { PfNote.Text = Loc.T("prf_no_launcher", name); PfNote.Visibility = Visibility.Visible; }
    }

    /// <summary>Abzeichen unter dem Namen: Bild und Name, beim Überfahren Anlass und Datum.</summary>
    private void RenderBadges(PlayerProfile? p)
    {
        PfBadges.Children.Clear();
        foreach (var b in p?.Badges ?? new())
        {
            if (RewardService.Get(b.Id) is not { } r) continue;
            var tip = new StackPanel { MaxWidth = 280 };
            tip.Children.Add(new TextBlock { Text = r.Title, FontWeight = FontWeights.Bold });
            if (b.Note != "") tip.Children.Add(new TextBlock { Text = b.Note, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (b.At is { } at) tip.Children.Add(new TextBlock { Text = Loc.T("rw_since", Dates.Day(at)), Opacity = 0.7, Margin = new Thickness(0, 2, 0, 0) });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (RewardService.Image(b.Id) is { } img)
                row.Children.Add(new Image { Source = img, Width = 22, Height = 22, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = r.Title, FontSize = 14, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            PfBadges.Children.Add(new Border { Child = row, Padding = new Thickness(6, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(12),
                                               Background = (Brush)FindResource("ButtonBrush"),
                                               BorderBrush = (Brush)FindResource("ButtonLineBrush"), BorderThickness = new Thickness(1), ToolTip = tip });
        }
        PfBadges.Visibility = PfBadges.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool MailAllowed(PlayerProfile p) => p.Launcher && p.Mail switch { "none" => false, "friends" => IsFriend(p.Name), _ => true };

    private void RenderProfileBody(PlayerProfile? p)
    {
        var muted = (Brush)FindResource("MutedBrush");
        PfBio.Text = p == null ? "…" : p.Bio != "" ? p.Bio : Loc.T(IsMe(_pfName) ? "prf_bio_empty_me" : "prf_bio_empty");
        PfBio.Foreground = p != null && p.Bio != "" ? new SolidColorBrush(Color.FromRgb(0xC2, 0xC8, 0xD0)) : muted;

        PfLinks.Children.Clear();
        foreach (var k in ProfileService.LinkKinds)
        {
            if (p == null || !p.Links.TryGetValue(k.Key, out var handle)) continue;
            var icon = new TextBlock { Text = k.Icon, Style = (Style)FindResource("BrandIcon"), FontSize = 15, Margin = new Thickness(0),
                                       Foreground = (Brush)new BrushConverter().ConvertFromString(k.Color)! };
            var b = new Button { Content = icon, Width = 44, Height = 34, Padding = new Thickness(0), Margin = new Thickness(0, 0, 8, 8),
                                 ToolTip = LinkLabel(k.Key, handle) };
            System.Windows.Automation.AutomationProperties.SetName(b, LinkLabel(k.Key, handle));
            var kind = k.Key; var h = handle;
            b.Click += (_, _) => OpenProfileLink(kind, h);
            PfLinks.Children.Add(b);
        }
        PfLinksLabel.Visibility = PfLinks.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        PfSince.Text = p?.Since is { } d ? Dates.MonthYear(d) : "–";
        PfLangs.Children.Clear();
        foreach (var l in p?.Langs ?? new List<string>())
        {
            var flag = ProfileService.Flag(ProfileService.LanguageFlag(l));
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 6), ToolTip = ProfileService.LanguageName(l) };
            if (flag != null) sp.Children.Add(new Image { Source = flag, Width = 22, Height = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = ProfileService.LanguageName(l), FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(0xC2, 0xC8, 0xD0)), VerticalAlignment = VerticalAlignment.Center });
            PfLangs.Children.Add(sp);
        }
        if (PfLangs.Children.Count == 0) PfLangs.Children.Add(new TextBlock { Text = "–", FontSize = 17, Foreground = muted });

        PfLounge.Children.Clear();
        PfLounge.Children.Add(StatTile("\uf017", Loc.T("prf_sol_best"), p is { SolBestMs: > 0 } ? TimeSpan.FromMilliseconds(p.SolBestMs).ToString(@"m\:ss") : "–", false, 26));
        PfLounge.Children.Add(StatTile("\uf274", Loc.T("prf_sol_days"), p != null ? p.SolDays.ToString("N0") : "–", false, 26));
    }

    internal static CultureInfo UiCulture
    {
        get { try { return CultureInfo.GetCultureInfo(Loc.Lang switch { "zh" => "zh-CN", "ar" => "ar-AE", var l => l }); } catch { return CultureInfo.CurrentCulture; } }
    }

    private static string LinkLabel(string kind, string handle) => kind switch
    {
        "twitch" => "Twitch: " + handle, "youtube" => "YouTube: @" + handle, "tiktok" => "TikTok: @" + handle, "x" => "X: @" + handle,
        "instagram" => "Instagram: @" + handle, "steam" => "Steam: " + handle, "discord" => "Discord: " + handle, _ => handle
    };

    /// <summary>Links öffnen erst nach Rückfrage (fremde Inhalte). Discord hat keine Profiladresse: Namen kopieren.</summary>
    private void OpenProfileLink(string kind, string handle)
    {
        var url = ProfileService.LinkUrl(kind, handle);
        if (url == null)
        {
            try { Clipboard.SetText(handle); } catch { }
            Dlg.Show(this, Loc.T("prf_discord_copied", handle), "Discord", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (Dlg.Show(this, Loc.T("prf_open_link", url), LinkLabel(kind, handle), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            OpenUrl(url);
    }

    private Border StatTile(string icon, string label, string value, bool accent, double size = 30)
    {
        var sp = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock { Text = icon, Style = (Style)FindResource("Icon"), FontSize = 13, Foreground = (Brush)FindResource("OrangeBrush") });
        head.Children.Add(new TextBlock { Text = label.ToUpper(UiCulture), Style = (Style)FindResource("StatLabel"), VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(head);
        sp.Children.Add(new TextBlock { Text = value, FontSize = size, FontWeight = FontWeights.Black, Margin = new Thickness(0, 8, 0, 0),
                                        Foreground = accent ? (Brush)FindResource("OrangeBrush") : Brushes.White });
        return new Border { Child = sp, Background = (Brush)FindResource("ButtonBrush"), BorderBrush = (Brush)FindResource("LineBrush"),
                            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 10, 10) };
    }

    // ---------- Statistik aus der Rangliste ----------

    // Platzierungen je Region/Team/Ansicht (Schlüssel "region|team|view"); 5 Minuten zwischengespeichert, damit
    // Barrufets Server beim Hin- und Herklicken nicht jedes Mal gefragt wird.
    private readonly Dictionary<string, (DateTime At, Dictionary<string, LbRow?> Rows)> _pfStatCache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, LbRow?> _pfRows = new();
    private string _pfSort = "rating", _pfSeason = "current";

    private async Task LoadProfileStatsAsync(string name, int load)
    {
        PfStats.Children.Clear(); PfPlacements.Children.Clear();
        PfPlacementsLabel.Visibility = Visibility.Collapsed;
        PfStatsNone.Visibility = Visibility.Collapsed;
        var b = LeaderboardService.Base(SelectedServer?.Address);
        if (b == null) { PfStatsNone.Text = Loc.T("prf_stats_none_server"); PfStatsNone.Visibility = Visibility.Visible; return; }
        PfStatsNone.Text = Loc.T("prf_loading"); PfStatsNone.Visibility = Visibility.Visible;
        if (_pfLbInfo == null || _pfLbBase != b) { _pfLbInfo = await LeaderboardService.InfoAsync(b); _pfLbBase = b; }
        if (load != _pfLoad) return;
        var info = _pfLbInfo;
        if (info == null || info.Regions.Count == 0) { PfStatsNone.Text = Loc.T("lb_offline"); _pfLbInfo = null; return; }
        string Pick(List<string> list, string want) => list.Contains(want) ? want : list.FirstOrDefault() ?? want;
        _pfSort = Pick(info.Sorts, "rating"); _pfSeason = Pick(info.Seasons, "current");

        var key = b + "|" + name;
        if (_pfStatCache.TryGetValue(key, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(5)) _pfRows = c.Rows;
        else
        {
            // Alle Kombinationen (höchstens 24 Abfragen, 4 gleichzeitig): so findet das Profil jede Platzierung
            var combos = (from r in info.Regions.Take(4) from t in info.Teams.Take(3) from v in info.Views.Take(2) select (r.Id, t, v)).ToList();
            using var gate = new SemaphoreSlim(4);
            var tasks = combos.Select(async x =>
            {
                await gate.WaitAsync();
                try { return (Key: $"{x.Id}|{x.t}|{x.v}", Row: await LeaderboardService.PlayerAsync(b, x.Id, x.t, x.v, _pfSort, _pfSeason, name)); }
                finally { gate.Release(); }
            }).ToList();
            var rows = await Task.WhenAll(tasks);
            if (load != _pfLoad) return;
            _pfRows = rows.ToDictionary(r => r.Key, r => r.Row, StringComparer.OrdinalIgnoreCase);
            _pfStatCache[key] = (DateTime.UtcNow, _pfRows);
        }

        // Nur Kombinationen mit Platzierung, beste zuerst (Region, Team, Ansicht in der Reihenfolge des Servers)
        var found = _pfRows.Where(r => r.Value != null).OrderBy(r => r.Value!.Rank).ToList();
        if (found.Count == 0)
        {
            PfStatsNone.Text = Loc.T("prf_stats_none", _pfName);
            PfStatsNone.Visibility = Visibility.Visible;
            return;
        }
        PfStatsNone.Visibility = Visibility.Collapsed;
        PfPlacementsLabel.Visibility = Visibility.Visible;
        var first = true;
        foreach (var (k, row) in found)
        {
            var parts = k.Split('|');
            var region = info.Regions.FirstOrDefault(r => r.Id == parts[0]).Name ?? parts[0];
            region = region.Replace(" SERVER", "", StringComparison.OrdinalIgnoreCase).Replace(" Server", "");
            var label = new TextBlock { Text = $"{region.ToUpper(UiCulture)} · {parts[1].ToUpperInvariant()} · {parts[2].ToUpperInvariant()}",VerticalAlignment = VerticalAlignment.Center };
            var rank = new TextBlock { Text = Bidi.Ltr("#" + row!.Rank.ToString("N0")),FontWeight = FontWeights.Black, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                                       Foreground = (Brush)FindResource("OrangeBrush") };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(label); content.Children.Add(rank);
            var rb = new RadioButton { Content = content, GroupName = "pfPlace", Style = (Style)FindResource("LangChip"), Margin = new Thickness(0, 0, 8, 8) };
            var r0 = row;
            rb.Checked += (_, _) => { rank.Foreground = (Brush)FindResource("InkBrush"); RenderProfileStats(r0); };
            rb.Unchecked += (_, _) => rank.Foreground = (Brush)FindResource("OrangeBrush");
            PfPlacements.Children.Add(rb);
            if (first) { rb.IsChecked = true; first = false; }
        }
    }

    private void RenderProfileStats(LbRow row)
    {
        PfStats.Children.Clear();
        PfStats.Children.Add(StatTile("\uf091", Loc.T("prf_rank"), Bidi.Ltr("#" + row.Rank.ToString("N0")), true));
        PfStats.Children.Add(StatTile("\uf201", Loc.T("lb_sort_rating"), row.Rating.ToString("N0"), false));
        PfStats.Children.Add(StatTile("\uf2f2", Loc.T("lb_sort_survival"), row.Survival.ToString("N0"), false));
        PfStats.Children.Add(StatTile("\uf05b", Loc.T("lb_sort_kills"), row.Kill.ToString("N0"), false));
    }

    // ---------- Knöpfe auf dem Profil ----------

    private void PfMsg_Click(object sender, RoutedEventArgs e) => _ = OpenMailAsync(_pfName);

    private async void PfFriend_Click(object sender, RoutedEventArgs e)
    {
        PfFriendButton.IsEnabled = false;
        try { if (await FriendActionAsync("add", _pfName)) PfFriendText.Text = Loc.T("prf_request_sent").ToUpper(UiCulture); }
        finally { PfFriendButton.IsEnabled = true; }
    }

    private void PfMore_Click(object sender, RoutedEventArgs e)
    {
        var name = _pfName;
        var menu = new ContextMenu { PlacementTarget = PfMoreButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (IsMe(name))
        {
            menu.Items.Add(MenuEntry("\uf2bd", Loc.T("av_change"), () => SpAvatar_Click(this, new RoutedEventArgs())));
            if (_pfProfile != null) menu.Items.Add(MenuEntry("\uf2ed", Loc.T("prf_erase"), async () => await EraseProfileAsync()));
        }
        else
        {
            var social = _social != null && _social.Token != "";
            if (social && _feat.Chat) menu.Items.Add(MenuEntry("\uf075", Loc.T("fr_whisper"), () => { SetPanel(true); OpenChannel(name); }));
            if (social && _feat.Chat && IsFriend(name)) menu.Items.Add(MenuEntry("\uf522", Loc.T("lg_ch_menu"), async () => await ChallengeAsync(name)));
            if (ProfileOn && _pfProfile is { Launcher: true })
            {
                var blocked = _mailBlocks.Contains(name, StringComparer.OrdinalIgnoreCase);
                menu.Items.Add(MenuEntry("\uf05e", Loc.T(blocked ? "mbx_unblock" : "mbx_block_name", name), async () => await SetMailBlockAsync(name, !blocked)));
            }
            if (social && _feat.Friends && IsFriend(name)) menu.Items.Add(MenuEntry("\uf235", Loc.T("fr_remove"), async () => { await ConfirmRemoveAsync(name); RenderProfileHead(name, _pfProfile); }));
        }
        if (menu.Items.Count == 0) menu.Items.Add(MenuEntry("\uf05a", Loc.T("prf_no_actions"), null));
        menu.IsOpen = true;
    }

    private async Task EraseProfileAsync()
    {
        if (RmWho is not { } who) return;
        if (Dlg.Show(this, Loc.T("prf_erase_q"), Loc.T("prf_erase"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        if (!await ProfileService.EraseAsync(_cfg.SupportUrl!, who)) { Dlg.Show(this, Loc.T("prf_offline"), Loc.T("prf_title"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _myProfileKey = ""; _myProfile = null;
        AddLog(Loc.T("prf_erase_done"));
        await OpenProfileAsync(who.Name);
    }

    // ---------- Profil bearbeiten (Overlay) ----------

    private Grid? _pe;

    private async void PfEdit_Click(object sender, RoutedEventArgs e)
    {
        if (_pfProfile == null || !IsMe(_pfName)) return;
        await RewardService.PrepareBannersAsync(_cfg.SupportUrl);
        if (_pfProfile == null || !IsMe(_pfName)) return;
        ShowProfileEditor(_pfProfile);
    }

    private void ShowProfileEditor(PlayerProfile src)
    {
        CloseProfileEditor();
        var draft = new PlayerProfile { Name = src.Name, Banner = src.Banner, Country = src.Country, Langs = src.Langs.ToList(), Bio = src.Bio, Links = new(src.Links), Mail = src.Mail };
        var muted = (Brush)FindResource("MutedBrush");
        TextBlock Label(string key) => new() { Text = Loc.T(key).ToUpper(UiCulture), Style = (Style)FindResource("SectionLabel"), Margin = new Thickness(0, 14, 0, 8) };

        var body = new StackPanel();
        // Titelbild: Vorschaubilder, Standard = Wallpaper
        var bannerLabel = Label("pfe_banner"); bannerLabel.Margin = new Thickness(0, 4, 0, 8);
        body.Children.Add(bannerLabel);
        body.Children.Add(BannerPicker(() => draft.Banner, id => draft.Banner = id, 2));
        // Herkunft: Suchfeld + Liste mit Flaggen
        body.Children.Add(Label("pfe_country"));
        var countryNow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var countryImg = new Image { Width = 24, Height = 18, Margin = new Thickness(0, 0, 8, 0) };
        var countryText = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var countryClear = new Button { Content = "✕", Padding = new Thickness(8, 2, 8, 2), FontSize = 13, Margin = new Thickness(10, 0, 0, 0), ToolTip = Loc.T("pfe_country_clear") };
        countryNow.Children.Add(countryImg); countryNow.Children.Add(countryText); countryNow.Children.Add(countryClear);
        void ShowCountry()
        {
            countryImg.Source = draft.Country != "" ? ProfileService.Flag(draft.Country) : null;
            countryImg.Visibility = countryImg.Source != null ? Visibility.Visible : Visibility.Collapsed;
            countryText.Text = draft.Country != "" ? ProfileService.CountryName(draft.Country) : Loc.T("pfe_country_none");
            countryText.Foreground = draft.Country != "" ? Brushes.White : muted;
            countryClear.Visibility = draft.Country != "" ? Visibility.Visible : Visibility.Collapsed;
        }
        countryClear.Click += (_, _) => { draft.Country = ""; ShowCountry(); };
        body.Children.Add(countryNow);
        var search = new TextBox { MaxLength = 40 };
        System.Windows.Automation.AutomationProperties.SetName(search, Loc.T("pfe_country_search"));
        var searchHost = new Grid();
        searchHost.Children.Add(search);
        var searchHint = new TextBlock { Text = Loc.T("pfe_country_search"), Foreground = (Brush)FindResource("MutedBrush"), FontSize = 14, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        searchHost.Children.Add(searchHint);
        body.Children.Add(searchHost);
        var list = new StackPanel();
        var listScroll = new ScrollViewer { Content = list, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        body.Children.Add(listScroll);
        var names = ProfileService.Countries.Select(c => (Code: c, Name: ProfileService.CountryName(c))).OrderBy(c => c.Name, StringComparer.Create(UiCulture, true)).ToList();
        search.TextChanged += (_, _) =>
        {
            var q = search.Text.Trim();
            searchHint.Visibility = q == "" ? Visibility.Visible : Visibility.Collapsed;
            list.Children.Clear();
            listScroll.Visibility = q == "" ? Visibility.Collapsed : Visibility.Visible;
            if (q == "") return;
            foreach (var (code, nm) in names.Where(n => n.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || n.Code.Equals(q, StringComparison.OrdinalIgnoreCase)).Take(30))
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                if (ProfileService.Flag(code) is { } fl) row.Children.Add(new Image { Source = fl, Width = 20, Height = 15, Margin = new Thickness(0, 0, 8, 0) });
                row.Children.Add(new TextBlock { Text = nm, FontSize = 15 });
                var b = new Button { Content = row, Style = (Style)FindResource("SpRow"), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 2) };
                var c = code;
                b.Click += (_, _) => { draft.Country = c; ShowCountry(); search.Text = ""; };
                list.Children.Add(b);
            }
            if (list.Children.Count == 0) list.Children.Add(new TextBlock { Text = Loc.T("pfe_country_nomatch", q), Foreground = muted, FontSize = 14, Margin = new Thickness(8, 4, 0, 4) });
        };
        ShowCountry();

        // Über mich
        body.Children.Add(Label("pfe_bio"));
        var bio = new TextBox { Text = draft.Bio, MaxLength = 200, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 96, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var bioCount = new TextBlock { FontSize = 13, Foreground = muted, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        bio.TextChanged += (_, _) => bioCount.Text = $"{bio.Text.Length} / 200";
        bioCount.Text = $"{bio.Text.Length} / 200";
        body.Children.Add(bio); body.Children.Add(bioCount);

        // Sprachen: bis zu 5, als Chips
        body.Children.Add(Label("pfe_langs"));
        var langs = new WrapPanel();
        body.Children.Add(langs);
        void ShowLangs()
        {
            langs.Children.Clear();
            foreach (var l in draft.Langs)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                if (ProfileService.Flag(ProfileService.LanguageFlag(l)) is { } fl) sp.Children.Add(new Image { Source = fl, Width = 20, Height = 15, Margin = new Thickness(0, 0, 6, 0) });
                sp.Children.Add(new TextBlock { Text = ProfileService.LanguageName(l), FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = "  ✕", FontSize = 13, Foreground = muted, VerticalAlignment = VerticalAlignment.Center });
                var b = new Button { Content = sp, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 8), ToolTip = Loc.T("pfe_lang_remove") };
                var lang = l;
                b.Click += (_, _) => { draft.Langs.Remove(lang); ShowLangs(); };
                langs.Children.Add(b);
            }
            if (draft.Langs.Count < 5)
            {
                var add = new Button { Content = "+  " + Loc.T("pfe_lang_add").ToUpper(UiCulture), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 8) };
                add.Click += (_, _) =>
                {
                    var menu = new ContextMenu { PlacementTarget = add, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, MaxHeight = 320 };
                    foreach (var (lang, flag) in ProfileService.Languages.Where(x => !draft.Langs.Contains(x.Lang)).OrderBy(x => ProfileService.LanguageName(x.Lang), StringComparer.Create(UiCulture, true)))
                    {
                        var mi = new MenuItem { Header = ProfileService.LanguageName(lang), Icon = new Image { Source = ProfileService.Flag(flag), Width = 18, Height = 13 } };
                        var l2 = lang;
                        mi.Click += (_, _) => { if (draft.Langs.Count < 5) draft.Langs.Add(l2); ShowLangs(); };
                        menu.Items.Add(mi);
                    }
                    menu.IsOpen = true;
                };
                langs.Children.Add(add);
            }
        }
        ShowLangs();

        // Links: nur Benutzernamen
        body.Children.Add(Label("pfe_links"));
        var linkBoxes = new Dictionary<string, TextBox>();
        foreach (var k in ProfileService.LinkKinds)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var ic = new TextBlock { Text = k.Icon, Style = (Style)FindResource("BrandIcon"), FontSize = 15, Width = 30, TextAlignment = TextAlignment.Center,
                                     Foreground = (Brush)new BrushConverter().ConvertFromString(k.Color)!, Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);
            var tb = new TextBox { Text = draft.Links.GetValueOrDefault(k.Key, ""), MaxLength = 40, ToolTip = Loc.T("pfe_link_tip_" + k.Key) };
            System.Windows.Automation.AutomationProperties.SetName(tb, LinkLabel(k.Key, ""));
            var g = new Grid();
            g.Children.Add(tb);
            var hint = new TextBlock { Text = Loc.T("pfe_link_tip_" + k.Key), Foreground = (Brush)FindResource("MutedBrush"), FontSize = 14, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
                                     Visibility = tb.Text == "" ? Visibility.Visible : Visibility.Collapsed };
            tb.TextChanged += (_, _) => hint.Visibility = tb.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            g.Children.Add(hint);
            dp.Children.Add(g);
            linkBoxes[k.Key] = tb;
            body.Children.Add(dp);
        }
        body.Children.Add(new TextBlock { Text = Loc.T("pfe_links_hint"), Foreground = muted, FontSize = 13, TextWrapping = TextWrapping.Wrap });

        // Nachrichten
        body.Children.Add(Label("pfe_mail"));
        var mailRow = new WrapPanel();
        foreach (var m in new[] { "all", "friends", "none" })
        {
            var rb = new RadioButton { Content = Loc.T("pfe_mail_" + m), GroupName = "pfeMail", IsChecked = draft.Mail == m, Style = (Style)FindResource("LangChip"), Margin = new Thickness(0, 0, 8, 8) };
            var mm = m;
            rb.Checked += (_, _) => draft.Mail = mm;
            mailRow.Children.Add(rb);
        }
        body.Children.Add(mailRow);

        // Kopf, Fuß, Rahmen
        var status = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)), FontSize = 14, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var save = new Button { Content = Loc.T("pfe_save").ToUpper(UiCulture), Style = (Style)FindResource("PrimaryButton"), Padding = new Thickness(20, 9, 20, 9), Margin = new Thickness(10, 0, 0, 0) };
        var cancel = new Button { Content = Loc.T("pfe_cancel").ToUpper(UiCulture), Padding = new Thickness(18, 9, 18, 9) };
        cancel.Click += (_, _) => CloseProfileEditor();
        save.Click += async (_, _) =>
        {
            draft.Bio = bio.Text.Trim();
            draft.Links.Clear();
            foreach (var (key, tb) in linkBoxes)
            {
                var v = tb.Text.Trim();
                if (v == "") continue;
                if (key is "youtube" or "tiktok" or "x" or "instagram") v = v.TrimStart('@');
                if (key == "discord") v = v.ToLowerInvariant();
                if (!ProfileService.LinkValid(key, v)) { status.Text = Loc.T("pfe_err_link", LinkLabel(key, "").TrimEnd(' ', ':', '@')); tb.Focus(); return; }
                draft.Links[key] = v;
            }
            if (RmWho is not { } who) return;
            save.IsEnabled = false; status.Text = "";
            var err = await ProfileService.SaveAsync(_cfg.SupportUrl!, who, draft);
            save.IsEnabled = true;
            if (err != "") { status.Text = err.StartsWith("link_") ? Loc.T("pfe_err_link", err[5..]) : err == "limit" ? Loc.T("mbx_err_limit") : Loc.T(err is "banner" or "owner" ? "prf_err_" + err : "prf_offline"); return; }
            CloseProfileEditor();
            AddLog(Loc.T("pfe_saved"));
            await OpenProfileAsync(who.Name);
        };
        var foot = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        btns.Children.Add(cancel); btns.Children.Add(save);
        DockPanel.SetDock(btns, Dock.Right);
        foot.Children.Add(btns); foot.Children.Add(status);

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var close = new Button { Content = new TextBlock { Text = "\uf00d", Style = (Style)FindResource("Icon"), Margin = new Thickness(0) }, Padding = new Thickness(10, 6, 10, 6), ToolTip = Loc.T("pfe_cancel") };
        close.Click += (_, _) => CloseProfileEditor();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = Loc.T("pfe_title"), FontSize = 20, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center });

        var card = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        card.Children.Add(head); card.Children.Add(foot);
        card.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 10, 0) });
        ShowOverlay(card, 600, true);
        search.Focus();
    }

    /// <summary>
    /// Titelbild-Auswahl in Gruppen (Standard, Ring of Elysium, Figuren, Exklusiv) als Raster mit gleich großen Kacheln.
    /// Das gewählte Bild hat einen orangen Rahmen und einen Haken; gesperrte exklusive Bilder sind ausgegraut mit Schloss.
    /// </summary>
    private ScrollViewer BannerPicker(Func<string> current, Action<string> pick, int columns = 2)
    {
        var frames = new List<(Border Frame, Border Check, string Id)>();
        var dim = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
        void Mark()
        {
            foreach (var (f, c, id) in frames)
            {
                var on = id == current();
                f.BorderBrush = on ? (Brush)FindResource("OrangeBrush") : dim;
                c.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        Button Tile(string id, bool locked, object? tip)
        {
            var img = new Border { CornerRadius = new CornerRadius(4), Background = new ImageBrush(ProfileService.BannerImage(id, true)) { Stretch = Stretch.UniformToFill },
                                   Opacity = locked ? 0.3 : 1 };
            var check = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = (Brush)FindResource("OrangeBrush"), Margin = new Thickness(6),
                                     HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
                                     Child = new TextBlock { Text = "\uf00c", Style = (Style)FindResource("Icon"), FontSize = 12, Margin = new Thickness(0), Foreground = Brushes.Black,
                                                             HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var inner = new Grid();
            inner.Children.Add(img);
            if (locked)
                inner.Children.Add(new TextBlock { Text = "\uf023", Style = (Style)FindResource("Icon"), FontSize = 18, Margin = new Thickness(0),
                                                   HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            inner.Children.Add(check);
            // Seitenverhältnis 4:1 wie im Profil
            var box = new Viewbox { Stretch = Stretch.Uniform, Child = new Grid { Width = 400, Height = 100, Children = { inner } } };
            var frame = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Padding = new Thickness(1), Child = box, BorderBrush = dim };
            var b = new Button { Content = frame, Padding = new Thickness(0), Margin = new Thickness(0, 0, 10, 10), Cursor = locked ? Cursors.Arrow : Cursors.Hand,
                                 ToolTip = tip, Style = (Style)FindResource("SpRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            if (!locked) b.Click += (_, _) => { pick(id); Mark(); };
            frames.Add((frame, check, id));
            return b;
        }
        var all = new StackPanel();
        void Group(string title, IEnumerable<Button> tiles)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns, Margin = new Thickness(0, 0, -10, 6) };
            foreach (var t in tiles) grid.Children.Add(t);
            if (grid.Children.Count == 0) return;
            all.Children.Add(new TextBlock { Text = title.ToUpper(UiCulture), Style = (Style)FindResource("SectionLabel"), Margin = new Thickness(0, all.Children.Count == 0 ? 0 : 10, 0, 8) });
            all.Children.Add(grid);
        }
        Group(Loc.T("pfe_banner_group_std"), new[] { Tile("", false, Loc.T("pfe_banner_default")) });
        Group(Loc.T("pfe_banner_group_roe"), ProfileService.Banners.Where(x => x.StartsWith("roe_", StringComparison.Ordinal)).Select(x => Tile(x, false, null)));
        Group(Loc.T("pfe_banner_group_chars"), ProfileService.Banners.Where(x => !x.StartsWith("roe_", StringComparison.Ordinal)).Select(x => Tile(x, false, Loc.T("avn_" + x))));
        // Exklusiv: freigeschaltete wählbar, die anderen ausgegraut mit Hinweis, wie man sie bekommt
        Group(Loc.T("rw_exclusive"), RewardService.Banners.Select(r =>
        {
            var owned = _myOwned.Contains(r.Id) || current() == r.Id;
            var tip = new StackPanel { MaxWidth = 280 };
            tip.Children.Add(new TextBlock { Text = r.Title, FontWeight = FontWeights.Bold });
            tip.Children.Add(new TextBlock { Text = owned ? Loc.T("rw_unlocked") : Loc.T("rw_locked", r.Hint), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return Tile(r.Id, !owned, tip);
        }));
        Mark();
        return new ScrollViewer { Content = all, MaxHeight = 230, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 8, 0) };
    }

    private void PfAvatar_Click(object sender, MouseButtonEventArgs e) { if (IsMe(_pfName)) SpAvatar_Click(this, new RoutedEventArgs()); }

    /// <summary>Knopf im Titelbild: Auswahl öffnen, ein Klick speichert sofort.</summary>
    private async void PfBanner_Click(object sender, RoutedEventArgs e)
    {
        if (_pfProfile == null || !IsMe(_pfName)) return;
        await RewardService.PrepareBannersAsync(_cfg.SupportUrl);
        if (_pfProfile is not { } src || !IsMe(_pfName)) return;
        CloseProfileEditor();
        var status = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xA0, 0x4D)), FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        var picker = BannerPicker(() => src.Banner, async id =>
        {
            if (RmWho is not { } who || id == src.Banner) return;
            var old = src.Banner;
            src.Banner = id;
            RenderProfileHead(_pfName, src);
            var err = await ProfileService.SaveAsync(_cfg.SupportUrl!, who, src);
            if (err != "") { src.Banner = old; RenderProfileHead(_pfName, src); status.Text = err == "limit" ? Loc.T("mbx_err_limit") : Loc.T(err is "banner" or "owner" ? "prf_err_" + err : "prf_offline"); }
            else status.Text = "";
        }, 3);
        picker.MaxHeight = 540;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var close = new Button { Content = new TextBlock { Text = "\uf00d", Style = (Style)FindResource("Icon"), Margin = new Thickness(0) }, Padding = new Thickness(10, 6, 10, 6), ToolTip = Loc.T("pfe_close") };
        close.Click += (_, _) => CloseProfileEditor();
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = Loc.T("prf_banner_change").ToUpper(UiCulture), FontSize = 18, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center });
        var card = new StackPanel();
        card.Children.Add(head); card.Children.Add(picker); card.Children.Add(status);
        ShowOverlay(card, Math.Min(960, Math.Max(600, ContentRoot.ActualWidth - 80)), false);
    }

    /// <summary>Dunkle Ebene über dem Inhalt mit einer Karte in der Mitte (Bearbeiten, Titelbild).</summary>
    private void ShowOverlay(UIElement content, double width, bool stretch)
    {
        var frame = new Border
        {
            Child = content, Width = width, Margin = new Thickness(0, 30, 0, 30), Padding = new Thickness(26, 22, 26, 22), CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("PanelBrush"), BorderBrush = (Brush)FindResource("ButtonLineBrush"), BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = stretch ? VerticalAlignment.Stretch : VerticalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black }
        };
        _pe = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)) };
        _pe.Children.Add(frame);
        _pe.MouseLeftButtonDown += (s, ev) => { if (ev.OriginalSource == _pe) CloseProfileEditor(); };
        _pe.KeyDown += (_, ev) => { if (ev.Key == Key.Escape) CloseProfileEditor(); };
        Grid.SetRowSpan(_pe, 2);
        Panel.SetZIndex(_pe, 30);
        ContentRoot.Children.Add(_pe);
    }

    private void CloseProfileEditor()
    {
        if (_pe == null) return;
        ContentRoot.Children.Remove(_pe);
        _pe = null;
    }

    // ---------- Postfach ----------

    private async Task OpenMailAsync(string? composeTo)
    {
        if (!ProfileOn) { Dlg.Show(this, Loc.T("prf_need_account"), Loc.T("mbx_title"), MessageBoxButton.OK, MessageBoxImage.Information); return; }
        ShowPage("mail");
        if (composeTo != null)
        {
            _mailPeer = composeTo;
            MailTo.Text = composeTo;
            MailStatus.Text = "";
            MailBody.Focus();
        }
        await LoadMailAsync();
    }

    private static bool SamePeer(string a, string? b) => b != null && a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private async Task LoadMailAsync()
    {
        if (RmWho is not { } who) return;
        var items = await ProfileService.InboxAsync(_cfg.SupportUrl!, who);
        if (RmWho != who) return;   // inzwischen anderes Konto
        if (items == null) { MailEmpty.Text = Loc.T("prf_offline"); MailEmpty.Visibility = Visibility.Visible; return; }
        var blocks = await ProfileService.BlocksAsync(_cfg.SupportUrl!, who);
        if (RmWho != who) return;
        _mailBlocks = blocks;
        // „Nur Freunde“: empfangene Nachrichten anderer ausblenden (der Server kennt die Freundesliste nicht)
        var hidden = 0;
        if (_myProfile?.Mail == "friends" && _friends != null)
        {
            hidden = items.Count(m => !m.Out && !IsFriend(m.From));
            items = items.Where(m => m.Out || IsFriend(m.From)).ToList();
        }
        _mailItems = items;
        MailSub.Text = hidden > 0 ? Loc.T("mbx_intro") + "  " + Loc.T("mbx_hidden", hidden) : Loc.T("mbx_intro");
        await MarkThreadReadAsync();
        if (RmWho != who) return;
        RenderMailList();
        RenderMailReader();
    }

    /// <summary>Gespräche: je Partner die neueste Nachricht, neueste zuerst.</summary>
    private List<(string Peer, MailItem Last, int Unread)> MailThreads() =>
        _mailItems.Where(m => m.Peer != "")
            .GroupBy(m => m.Peer, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var last = g.OrderByDescending(m => m.At).ThenByDescending(m => m.Id).First();
                // Anzeigename bevorzugt aus einer empfangenen Nachricht (richtige Schreibweise)
                var name = g.FirstOrDefault(m => !m.Out)?.From ?? last.Peer;
                return (name, last, g.Count(m => !m.Out && !m.Read));
            })
            .OrderByDescending(t => t.last.At).ToList();

    private void RenderMailList()
    {
        MailList.Children.Clear();
        var threads = MailThreads();
        MailEmpty.Text = Loc.T("mbx_empty");
        MailEmpty.Visibility = threads.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var muted = (Brush)FindResource("MutedBrush");
        foreach (var (peer, m, unread) in threads)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var av = new Rectangle { Width = 36, Height = 36, RadiusX = 7, RadiusY = 7, Fill = new ImageBrush(_avatars.For(AvServer, peer)) { Stretch = Stretch.UniformToFill }, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(av);
            var text = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = peer, FontWeight = unread == 0 ? FontWeights.SemiBold : FontWeights.Black, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis });
            var preview = (m.Out ? Loc.T("mbx_you") + ": " : "") + m.Body.Replace('\n', ' ');
            text.Children.Add(new TextBlock { Text = preview, FontSize = 14, Foreground = unread == 0 ? muted : new SolidColorBrush(Color.FromRgb(0xC2, 0xC8, 0xD0)), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(text, 1); g.Children.Add(text);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(new TextBlock { Text = Ago(m.At), FontSize = 12.5, Foreground = muted, HorizontalAlignment = HorizontalAlignment.Right });
            if (unread > 0)
            {
                var badge = new Border { Background = (Brush)FindResource("OrangeBrush"), CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(4, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 5, 0, 0) };
                badge.Child = new TextBlock { Text = unread > 9 ? "9+" : unread.ToString(UiCulture), FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                right.Children.Add(badge);
            }
            Grid.SetColumn(right, 2); g.Children.Add(right);
            var b = new Button { Content = g, Style = (Style)FindResource("SpRow"), Margin = new Thickness(0, 0, 0, 4), Padding = new Thickness(10, 8, 10, 8) };
            if (SamePeer(peer, _mailPeer)) b.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0x99, 0x00));
            System.Windows.Automation.AutomationProperties.SetName(b, peer + ", " + Ago(m.At) + (unread > 0 ? ", " + Loc.T("trf_mail_new", unread) : ""));
            var name = peer;
            b.Click += async (_, _) => await SelectThreadAsync(name);
            MailList.Children.Add(b);
        }
    }

    private static string Ago(DateTimeOffset at)
    {
        var d = DateTimeOffset.UtcNow - at;
        if (d.TotalMinutes < 1) return Loc.T("mbx_now");
        if (d.TotalHours < 1) return Loc.T("mbx_min", (int)d.TotalMinutes);
        if (d.TotalDays < 1) return Loc.T("mbx_hours", (int)d.TotalHours);
        return Dates.Day(at);
    }

    private async Task SelectThreadAsync(string peer)
    {
        _mailPeer = peer;
        MailTo.Text = peer;
        MailStatus.Text = "";
        await MarkThreadReadAsync();
        RenderMailList();
        RenderMailReader();
        MailBody.Focus();
    }

    /// <summary>Ungelesene empfangene Nachrichten des offenen Gesprächs als gelesen markieren.</summary>
    private async Task MarkThreadReadAsync()
    {
        if (_mailPeer == null || RmWho is not { } who || MailPage.Visibility != Visibility.Visible) return;
        foreach (var m in _mailItems.Where(m => !m.Out && !m.Read && SamePeer(m.From, _mailPeer)).ToList())
        {
            var n = await ProfileService.MailActionAsync(_cfg.SupportUrl!, who, "read", m.Id);
            if (n < 0 || RmWho != who) break;
            var i = _mailItems.FindIndex(x => x.Id == m.Id && !x.Out);
            if (i >= 0) _mailItems[i] = m with { Read = true };
            _mailUnread = n; SetMailBadge(n);
        }
    }

    private void RenderMailReader()
    {
        var peer = _mailPeer;
        var msgs = peer == null ? new List<MailItem>() : _mailItems.Where(m => SamePeer(m.Peer, peer)).OrderBy(m => m.At).ThenBy(m => m.Id).ToList();
        var show = peer != null;
        MailReader.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        MailHint.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        MailThread.Children.Clear();
        if (!show) return;
        var display = msgs.FirstOrDefault(m => !m.Out)?.From ?? peer!;
        MailFrom.Text = display;
        MailWhen.Text = msgs.Count == 0 ? Loc.T("mbx_thread_new") : Loc.T("mbx_thread_count", msgs.Count);
        MailFromAvatar.Children.Clear();
        MailFromAvatar.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, Fill = new ImageBrush(_avatars.For(AvServer, display)) { Stretch = Stretch.UniformToFill } });
        var muted = (Brush)FindResource("MutedBrush");
        DateTime? day = null;
        foreach (var m in msgs)
        {
            var local = m.At.ToLocalTime();
            if (day != local.Date)
            {
                day = local.Date;
                MailThread.Children.Add(new TextBlock { Text = Dates.Weekday(local), FontSize = 12.5, Foreground = muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) });
            }
            var bubble = new Border
            {
                CornerRadius = m.Out ? new CornerRadius(12, 12, 3, 12) : new CornerRadius(12, 12, 12, 3),
                Background = m.Out ? new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0x99, 0x00)) : new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
                BorderBrush = m.Out ? new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x99, 0x00)) : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 6),
                Margin = m.Out ? new Thickness(60, 0, 0, 6) : new Thickness(0, 0, 60, 6),
                HorizontalAlignment = m.Out ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                MaxWidth = 520
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBox { Text = m.Body, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), FontSize = 15, Foreground = new SolidColorBrush(Color.FromRgb(0xE1, 0xE7, 0xEF)) });
            var meta = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
            meta.Children.Add(new TextBlock { Text = Dates.Time(local), FontSize = 12.5, Foreground = muted, VerticalAlignment = VerticalAlignment.Center });
            if (m.Out && m.Read)
            {
                meta.Children.Add(new TextBlock { Text = "", Style = (Style)FindResource("Icon"), FontSize = 11, Foreground = (Brush)FindResource("OrangeBrush"), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = Loc.T("mbx_seen") });
            }
            if (!m.Out)
            {
                if (m.Reported)
                    meta.Children.Add(new TextBlock { Text = " " + Loc.T("mbx_reported"), FontSize = 12.5, Foreground = muted, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
                else
                {
                    var rep = new Button { Content = new TextBlock { Text = "", Style = (Style)FindResource("Icon"), FontSize = 10, Margin = new Thickness(0) }, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(8, 0, 0, 0), Opacity = 0.6, ToolTip = Loc.T("mbx_report") };
                    System.Windows.Automation.AutomationProperties.SetName(rep, Loc.T("mbx_report"));
                    var item = m;
                    rep.Click += async (_, _) => await ReportMailAsync(item);
                    meta.Children.Add(rep);
                }
            }
            stack.Children.Add(meta);
            bubble.Child = stack;
            MailThread.Children.Add(bubble);
        }
        if (msgs.Count == 0)
            MailThread.Children.Add(new TextBlock { Text = Loc.T("mbx_thread_empty", display), Foreground = muted, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        Dispatcher.BeginInvoke(() => MailThreadScroll.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void MailProfile_Click(object sender, RoutedEventArgs e) { if (_mailPeer != null) _ = OpenProfileAsync(_mailPeer); }

    private async void MailBlock_Click(object sender, RoutedEventArgs e)
    {
        if (_mailPeer == null) return;
        if (Dlg.Show(this, Loc.T("mbx_block_q", _mailPeer), Loc.T("mbx_block"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await SetMailBlockAsync(_mailPeer, true);
    }

    private async Task SetMailBlockAsync(string name, bool on)
    {
        if (RmWho is not { } who) return;
        if (!await ProfileService.BlockAsync(_cfg.SupportUrl!, who, name, on)) { Dlg.Show(this, Loc.T("prf_offline"), Loc.T("mbx_title"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        _mailBlocks.RemoveAll(b => b.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (on) _mailBlocks.Add(name);
        AddLog(Loc.T(on ? "mbx_blocked" : "mbx_unblocked", name));
        if (on && SamePeer(name, _mailPeer)) _mailPeer = null;
        if (MailPage.Visibility == Visibility.Visible) await LoadMailAsync();
        await RefreshMailCountAsync(false);
    }

    private async Task ReportMailAsync(MailItem m)
    {
        if (RmWho is not { } who || m.Out) return;
        if (Dlg.Show(this, Loc.T("mbx_report_q", m.From), Loc.T("mbx_report"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await ProfileService.MailActionAsync(_cfg.SupportUrl!, who, "report", m.Id) < 0) { Dlg.Show(this, Loc.T("prf_offline"), Loc.T("mbx_title"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        MailStatus.Text = Loc.T("mbx_report_done");
        await LoadMailAsync();
    }

    private async void MailDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_mailPeer is not { } peer || RmWho is not { } who) return;
        if (Dlg.Show(this, Loc.T("mbx_delete_thread_q", peer), Loc.T("mbx_delete_thread"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var n = await ProfileService.DeleteThreadAsync(_cfg.SupportUrl!, who, peer);
        if (n < 0)
        {
            // Älterer Server ohne Gesprächsverlauf: empfangene Nachrichten einzeln löschen
            n = 0;
            foreach (var m in _mailItems.Where(m => !m.Out && SamePeer(m.From, peer)).ToList())
                if ((n = await ProfileService.MailActionAsync(_cfg.SupportUrl!, who, "delete", m.Id)) < 0) break;
            if (n < 0) { Dlg.Show(this, Loc.T("prf_offline"), Loc.T("mbx_title"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }
        _mailPeer = null;
        MailTo.Text = "";
        await LoadMailAsync();
        await RefreshMailCountAsync(false);
    }

    private void MailNew_Click(object sender, RoutedEventArgs e)
    {
        _mailPeer = null;
        RenderMailList(); RenderMailReader();
        MailTo.Text = ""; MailBody.Text = ""; MailStatus.Text = "";
        MailTo.Focus();
    }

    private async void MailRefresh_Click(object sender, RoutedEventArgs e) { await LoadMailAsync(); await RefreshMailCountAsync(false); }

    private void MailBlocks_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MailBlocksButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, MaxHeight = 360 };
        if (_mailBlocks.Count == 0) menu.Items.Add(MenuEntry("\uf05a", Loc.T("mbx_blocks_none"), null));
        foreach (var name in _mailBlocks)
        {
            var n = name;
            menu.Items.Add(MenuEntry("\uf05e", Loc.T("mbx_unblock", n), async () => await SetMailBlockAsync(n, false)));
        }
        menu.IsOpen = true;
    }

    private void MailBody_TextChanged(object sender, TextChangedEventArgs e) => MailCount.Text = $"{MailBody.Text.Length} / 500";

    private async void MailSend_Click(object sender, RoutedEventArgs e)
    {
        if (RmWho is not { } who) return;
        var to = MailTo.Text.Trim();
        var body = MailBody.Text.Trim();
        if (to == "") { MailStatus.Text = Loc.T("mbx_err_to"); MailTo.Focus(); return; }
        if (body == "") { MailStatus.Text = Loc.T("mbx_err_empty"); MailBody.Focus(); return; }
        if (IsMe(to)) { MailStatus.Text = Loc.T("mbx_err_to"); return; }
        MailSendButton.IsEnabled = false; MailStatus.Text = "";
        try
        {
            // „Nur Freunde“ prüft der Launcher (die Support-Seite kennt keine Freundeslisten)
            var p = await ProfileService.GetAsync(_cfg.SupportUrl!, who.Server, to);
            if (p is { Launcher: true, Mail: "friends" } && !IsFriend(p.Name)) { MailStatus.Text = Loc.T("prf_mail_friends", p.Name); return; }
            var err = await ProfileService.SendAsync(_cfg.SupportUrl!, who, p?.Name is { Length: > 0 } n ? n : to, body);
            if (err != "")
            {
                MailStatus.Text = err switch
                {
                    "no_launcher" => Loc.T("mbx_err_no_launcher", to),
                    "closed" => Loc.T("prf_mail_closed", to),
                    "banned" => Loc.T("mbx_err_banned"),
                    "limit" => Loc.T("mbx_err_limit"),
                    "empty" => Loc.T("mbx_err_empty"),
                    "to" => Loc.T("mbx_err_to"),
                    _ => Loc.T("prf_offline")
                };
                return;
            }
            MailBody.Text = "";
            var sentTo = p?.Name is { Length: > 0 } n2 ? n2 : to;
            MailStatus.Text = Loc.T("mbx_sent", sentTo);
            AddLog(MailStatus.Text);
            // Gespräch mit dem Empfänger öffnen, damit die gesendete Nachricht im Verlauf steht
            _mailPeer = sentTo;
            await LoadMailAsync();
        }
        finally { MailSendButton.IsEnabled = true; }
    }
}
