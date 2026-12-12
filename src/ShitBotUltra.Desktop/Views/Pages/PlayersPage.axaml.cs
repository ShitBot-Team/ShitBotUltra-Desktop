using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class PlayersPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public PlayersViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty;

    public PlayersPage(PlayersViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncLocalizedTexts;
        SyncLocalizedTexts();
        if (ViewModel.IsConnected) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(PlayersViewModel.StatusMessage) or nameof(PlayersViewModel.PageText))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        PageBannerText.Text = I18n.Text(ViewModel.PageText);
    }

    private async void OnRefresh(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OnNetworkChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsBusy) await ViewModel.LoadAsync();
    }

    private async void OnOnlineChanged(object? sender, RoutedEventArgs e)
    {
        if (IsLoaded && !ViewModel.IsBusy) await ViewModel.ChangeOnlineAsync();
    }

    private async void OnPrevious(object? sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object? sender, RoutedEventArgs e) => await ViewModel.NextAsync();
    private async void OnInventory(object? sender, RoutedEventArgs e) => await ViewModel.ReadInventoryAsync();

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        try { await DesktopFilePicker.SaveTextAsync("players", ViewModel.ExportPlayers()); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }

    private async void OnExportInventory(object? sender, RoutedEventArgs e)
    {
        try { await DesktopFilePicker.SaveTextAsync("inventory", ViewModel.ExportInventory()); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }
}
