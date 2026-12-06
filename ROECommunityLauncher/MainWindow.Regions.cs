using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>
/// Regionszeilen auf der Spielen-Seite: Marke für laufende Custom-Lobbys und zum Aufklappen die Live-Daten der Region
/// (laufende Matches, Custom-Lobbys mit Modus, Räume, die sich füllen, und wer sucht). Daten von der öffentlichen
/// Schnittstelle des Servers; aufgeklappt wird alle 10 s statt alle 30 s nachgeladen.
/// </summary>
public partial class MainWindow
{
    private readonly HashSet<string> _openRegions = new();
    private const int RegionEntryMax = 6;

    private static string RegionKey(string title) =>
        Regex.Match(title ?? "", "[A-Za-z]+").Value.ToLowerInvariant();

    private LiveRegion? LiveFor(string key) =>
        key == "" ? null : _liveState?.Regions.FirstOrDefault(r => r.Code == key || RegionKey(r.Name) == key);

    private RegionVm WithLive(RegionVm vm)
    {
        var live = LiveFor(vm.Key);
        if (live == null) return vm with { ChevronVisibility = Visibility.Collapsed, DetailVisibility = Visibility.Collapsed };
        var open = _openRegions.Contains(vm.Key);
        int customs = live.Customs.Count + live.Matches.Count(m => m.Custom);
        var orange = (Brush)FindResource("OrangeBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var entries = new List<RegionEntry>();
        if (open)
        {
            static Visibility Vis(string s) => s != "" ? Visibility.Visible : Visibility.Collapsed;
            static string Join(params string[] p) => string.Join(" · ", p.Where(x => x != ""));
            foreach (var m in live.Matches.OrderByDescending(m => m.Custom))
                entries.Add(new RegionEntry(m.Custom ? "" : "", m.Title, Join(m.Tags, m.ElapsedText), m.AliveText, orange, Vis(Join(m.Tags, m.ElapsedText))));
            foreach (var c in live.Customs)
                entries.Add(new RegionEntry("", c.Title, Join(Loc.T("reg_lobby_open"), c.Tags), $"{c.Fill} · {c.State}", c.StateBrush, Visibility.Visible));
            foreach (var r in live.Rooms)
                entries.Add(new RegionEntry("", r.Title, r.Tags, $"{r.Fill} · {r.State}", r.StateBrush, Vis(r.Tags)));
            foreach (var q in live.Queues)
                entries.Add(new RegionEntry("", q.Title, q.WaitText, q.SearchingText, muted, Vis(q.WaitText)));
        }
        int more = entries.Count - RegionEntryMax;
        return vm with
        {
            CustomBadge = Loc.T("reg_custom_badge", customs),
            CustomBadgeVisibility = customs > 0 ? Visibility.Visible : Visibility.Collapsed,
            Chevron = open ? "" : "",
            ChevronVisibility = Visibility.Visible,
            DetailVisibility = open ? Visibility.Visible : Visibility.Collapsed,
            Entries = entries.Take(RegionEntryMax).ToList(),
            DetailEmpty = live.Up ? Loc.T("reg_detail_empty") : Loc.T("stat_offline"),
            DetailEmptyVisibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
            ShowAll = more > 0 ? Loc.T("reg_show_all_more", more) : Loc.T("reg_show_all"),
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

    private async void RegionAll_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is RegionVm vm && LiveFor(vm.Key) is { } live)
        {
            _liveRegion = live.Name;
            _liveCategory = live.Matches.Count == 0 && live.Customs.Count > 0 ? "customs" : "matches";
        }
        ShowPage("live");
        await RefreshLiveAsync(true);
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = d; p != null; p = p is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(p) : LogicalTreeHelper.GetParent(p))
            if (p is T t) return t;
        return null;
    }
}
