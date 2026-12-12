using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class GroupsPage : UserControl
{
    public LocalizationService I18n => LocalizationService.Current;
    public GroupsViewModel ViewModel { get; }
    private bool _loadedOnce;

    public GroupsPage(GroupsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_loadedOnce && ViewModel.Groups.Count > 0) return;
        _loadedOnce = true;
        if (ViewModel.IsConnected)
            await ViewModel.RefreshAsync();
    }

    private async void OnRefreshClicked(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnAddBlacklistClicked(object? sender, RoutedEventArgs e) => await ViewModel.AddBlacklistAsync();
    private async void OnRemoveBlacklistClicked(object? sender, RoutedEventArgs e) => await ViewModel.RemoveBlacklistAsync();
    private async void OnSimulateClicked(object? sender, RoutedEventArgs e) => await ViewModel.SimulateCommandAsync();

    private async void OnOpenSectionsClicked(object? sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is { } mainWindow)
            await mainWindow.NavigateAsync("sections");
    }
}
