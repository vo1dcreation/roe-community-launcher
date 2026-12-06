using System.Windows;
using System.Windows.Controls;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Einstellungen in Reitern: Allgemein, Spiel, Benachrichtigungen und Chat, Updates, Konten und Hilfe.</summary>
public partial class MainWindow
{
    private string _setTab = "general";

    private void RenderSettingsTabs()
    {
        FillChips(SettingsTabs, "setTab", new[]
        {
            ("general", "", Loc.T("set_tab_general")),
            ("game", "", Loc.T("set_tab_game")),
            ("social", "", Loc.T("set_tab_social")),
            ("updates", "", Loc.T("set_tab_updates")),
            ("help", "", Loc.T("set_tab_help")),
        }, _setTab, id => { _setTab = id; ApplySettingsTab(); });
        ApplySettingsTab();
    }

    private void ApplySettingsTab()
    {
        foreach (var child in SettingsStack.Children)
            if (child is FrameworkElement { Tag: string tab } el)
                el.Visibility = tab == _setTab ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.ScrollToTop();
    }

    /// <summary>Einstellungen direkt auf einem Reiter öffnen (z. B. „Updates“ aus dem Menü im Infobereich).</summary>
    private void ShowSettingsTab(string tab)
    {
        _setTab = tab;
        ShowPage("settings");
    }
}
