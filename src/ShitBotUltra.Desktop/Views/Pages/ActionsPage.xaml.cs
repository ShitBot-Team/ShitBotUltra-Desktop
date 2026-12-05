using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class ActionsPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public ActionsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsExecuting;
    public ActionsPage(ActionsViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); Loaded += OnLoaded; }
    private async void OnLoaded(object sender, RoutedEventArgs e) { if (ViewModel.IsConnected && !ViewModel.IsDirty) await ViewModel.RefreshAsync(); }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnExecute(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedAction is null || ViewModel.SelectedNode is null) return;
        if (ViewModel.SelectedAction.ChangesState)
        {
            var dialog = new ContentDialog { Title = I18n.Text("Send this game action?"), Content = ViewModel.SelectedNode.Id + " · " + I18n.Text(ViewModel.SelectedAction.Label), PrimaryButtonText = I18n.Text("Send once"), CloseButtonText = I18n.Text("Cancel"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        await ViewModel.ExecuteAsync();
    }
}
