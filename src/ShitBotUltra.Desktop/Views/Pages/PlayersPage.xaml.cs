using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class PlayersPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public PlayersViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsBusy;
    public PlayersPage(PlayersViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); Loaded += OnLoaded; }
    private async void OnLoaded(object sender, RoutedEventArgs e) { if (ViewModel.IsConnected) await ViewModel.RefreshAsync(); }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnNetworkChanged(object sender, SelectionChangedEventArgs e) { if (!ViewModel.IsBusy) await ViewModel.LoadAsync(); }
    private async void OnOnlineChanged(object sender, RoutedEventArgs e) => await ViewModel.ChangeOnlineAsync();
    private async void OnPrevious(object sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object sender, RoutedEventArgs e) => await ViewModel.NextAsync();
    private async void OnInventory(object sender, RoutedEventArgs e) => await ViewModel.ReadInventoryAsync();
    private async void OnExport(object sender, RoutedEventArgs e)
    { try { await ManagementPageFiles.SaveTextAsync("players", ViewModel.ExportPlayers()); } catch (Exception ex) { ViewModel.StatusMessage = ex.Message; } }
    private async void OnExportInventory(object sender, RoutedEventArgs e)
    { try { await ManagementPageFiles.SaveTextAsync("inventory", ViewModel.ExportInventory()); } catch (Exception ex) { ViewModel.StatusMessage = ex.Message; } }
}
