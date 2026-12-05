using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class BindingsPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public BindingsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsBusy;
    public BindingsPage(BindingsViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); Loaded += OnLoaded; }
    private async void OnLoaded(object sender, RoutedEventArgs e) { if (ViewModel.IsConnected && !ViewModel.IsDirty) await ViewModel.RefreshAsync(); }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnNetworkChanged(object sender, SelectionChangedEventArgs e) { if (!ViewModel.IsBusy) await ViewModel.LoadAsync(); }
    private async void OnPrevious(object sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object sender, RoutedEventArgs e) => await ViewModel.NextAsync();
    private async void OnAdd(object sender, RoutedEventArgs e) => await ViewModel.AddAsync();
    private void OnClear(object sender, RoutedEventArgs e) => ViewModel.ClearDraft();
    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedBinding is null) return;
        var dialog = new ContentDialog { Title = I18n.Text("Revoke this record?"), Content = ViewModel.SelectedBinding.Name + "\n" + I18n.Text("Core may kick the player when kick-on-unbind is enabled."), PrimaryButtonText = I18n.Text("Revoke"), CloseButtonText = I18n.Text("Cancel"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.RemoveAsync();
    }
    private async void OnExport(object sender, RoutedEventArgs e)
    { try { await ManagementPageFiles.SaveTextAsync("bindings", ViewModel.ExportBindings()); } catch (Exception ex) { ViewModel.StatusMessage = ex.Message; } }
}
