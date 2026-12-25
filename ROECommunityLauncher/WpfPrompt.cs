using System.Windows;
using ROECommunityLauncher.Roe;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher;

/// <summary>Rückfragen des Beitritts als Windows-Dialoge.</summary>
public sealed class WpfPrompt : IPrompt
{
    private readonly Window _owner;
    public WpfPrompt(Window owner) => _owner = owner;

    public Task<string?> AskNameAsync(string? problem) =>
        _owner.Dispatcher.InvokeAsync(() => InputDialog.Ask(_owner,
            Loc.T("ask_name"), problem)).Task;

    public Task<bool> ConfirmAsync(string title, string text, string yes, string no) =>
        _owner.Dispatcher.InvokeAsync(() =>
            Dlg.Show(_owner, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, yes, no) == MessageBoxResult.Yes).Task;

    public Task<RepairChoice> AskRepairAsync(string title, string text, string repair, string startAnyway) =>
        _owner.Dispatcher.InvokeAsync(() =>
            Dlg.Show(_owner, text, title, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel, repair, startAnyway) switch
            {
                MessageBoxResult.Yes => RepairChoice.Repair,
                MessageBoxResult.No => RepairChoice.StartAnyway,
                _ => RepairChoice.Cancel
            }).Task;
}
