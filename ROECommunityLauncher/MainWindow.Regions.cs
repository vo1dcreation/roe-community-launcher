using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Regionszeilen auf der Spielen-Seite: Marke für laufende Custom-Lobbys und zum Aufklappen die Live-Daten der Region
/// (Räume und Suchen zum Mitspielen, laufende Matches, Custom und Training als Sammelzeile). Daten von der öffentlichen
/// Schnittstelle des Servers; aufgeklappt wird alle 10 s statt alle 30 s nachgeladen.
/// </summary>
public partial class MainWindow
{
    private readonly HashSet<string> _openRegions = new();

    private static string RegionKey(string title) =>
        Regex.Match(title ?? "", "[A-Za-z]+").Value.ToLowerInvariant();

    private LiveRegion? LiveFor(string key) =>
        key == "" ? null : _liveState?.Regions.FirstOrDefault(r => r.Code == key || RegionKey(r.Name) == key);

    private RegionVm WithLive(RegionVm vm)
    {
        var live = LiveFor(vm.Key);
        if (live == null) return vm with { ChevronVisibility = Visibility.Collapsed, DetailVisibility = Visibility.Collapsed, TopSearchVisibility = Visibility.Collapsed };
        var open = _openRegions.Contains(vm.Key);
        int customs = live.CustomCount;
        var orange = (Brush)FindResource("OrangeBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var groups = new List<RegionGroup>();
        var summaries = new List<RegionSummary>();
        int hidden = 0;
        if (open)
        {
            static Visibility Vis(string s) => s != "" ? Visibility.Visible : Visibility.Collapsed;
            static string Join(params string[] p) => string.Join(" · ", p.Where(x => x != ""));
            var d = live.Digest();
            hidden = d.Hidden;
            var join = d.Rooms.Select(r => new RegionEntry("\uf0c0", r.Title, r.Info, $"{r.Fill} · {r.State}", r.StateBrush, Vis(r.Info)))
                .Concat(d.Queues.Select(q => new RegionEntry("\uf002", q.Title, q.WaitText, q.SearchingText, muted, Vis(q.WaitText)))).ToList();
            var running = d.Running.Select(m => new RegionEntry("\uf05b", m.Title, Join(m.Tags, m.ElapsedText), m.AliveText, orange, Vis(Join(m.Tags, m.ElapsedText)))).ToList();
            if (join.Count > 0) groups.Add(new RegionGroup(Loc.T("live_cat_join"), join));
            if (running.Count > 0) groups.Add(new RegionGroup(Loc.T("live_sec_running"), running));
            var arrow = Loc.I.Flow == FlowDirection.RightToLeft ? "\uf053" : "\uf054";
            if (d.CustomOpen + d.CustomRunning > 0)
                summaries.Add(new RegionSummary(vm.Key, "customs", "\uf013", Loc.T("live_cat_customs"), Loc.T("reg_custom_sum", d.CustomOpen, d.CustomRunning), arrow));
            if (d.Training > 0)
                summaries.Add(new RegionSummary(vm.Key, "running", "\uf544", Loc.T("live_training"), Loc.T("reg_training_sum", d.Training), arrow));
        }
        return vm with
        {
            CustomBadge = Loc.T("reg_custom_badge", customs),
            CustomBadgeVisibility = customs > 0 ? Visibility.Visible : Visibility.Collapsed,
            TopSearchVisibility = LiveRegion.TopSearching(_liveState!.Regions) == live ? Visibility.Visible : Visibility.Collapsed,
            Chevron = open ? "\uf077" : "\uf078",
            ChevronVisibility = Visibility.Visible,
            DetailVisibility = open ? Visibility.Visible : Visibility.Collapsed,
            Groups = groups,
            Summaries = summaries,
            DetailEmpty = live.Up ? Loc.T("reg_detail_empty") : Loc.T("stat_offline"),
            DetailEmptyVisibility = groups.Count == 0 && summaries.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
            ShowAll = hidden > 0 ? Loc.T("reg_show_all_more", hidden) : Loc.T("reg_show_all"),
        };
    }

    /// <summary>Regionszeilen mit den neuesten Live-Daten neu aufbauen (Zahlen aus der Serverstatistik bleiben).</summary>
    private void RefreshRegionRows()
    {
        if (RegionList.ItemsSource is not IEnumerable<RegionVm> rows) return;
        RegionList.ItemsSource = rows.Select(WithLive).ToList();
    }

    private async void Region_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && FindParent<System.Windows.Controls.Button>(d) != null) return;
        if ((sender as FrameworkElement)?.DataContext is not RegionVm vm || LiveFor(vm.Key) == null) return;
        if (!_openRegions.Remove(vm.Key)) _openRegions.Add(vm.Key);
        RefreshRegionRows();
        if (_openRegions.Contains(vm.Key)) await RefreshLiveAsync(true);
    }

    private async void RegionAll_Click(object sender, RoutedEventArgs e) =>
        await OpenLiveAsync((sender as FrameworkElement)?.DataContext is RegionVm vm ? vm.Key : "", null);

    private async void RegionSummary_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is RegionSummary s) await OpenLiveAsync(s.Key, s.Tab);
    }

    /// <summary>Matches-Seite mit dieser Region öffnen; tab null = erster Reiter mit Inhalt.</summary>
    private async Task OpenLiveAsync(string regionKey, string? tab)
    {
        ShowPage("live");
        if (LiveFor(regionKey) is { } live)
        {
            _liveRegion = live.Name;
            _liveTab = tab ?? live.DefaultTab;
            RenderLive();
        }
        await RefreshLiveAsync(true);
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = d; p != null; p = p is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(p) : LogicalTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }
}
