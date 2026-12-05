using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class DashboardPage : Page
{
    public shitbotteam.ultra.desktop.Services.LocalizationService I18n => shitbotteam.ultra.desktop.Services.LocalizationService.Current;
    public MainViewModel ViewModel { get; }
    public event Action<string>? NavigationRequested;
    private bool _syncingWebUiToggle;

    public bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);
    public Visibility HasTextVisibility(string? value) => !string.IsNullOrWhiteSpace(value) ? Visibility.Visible : Visibility.Collapsed;

    private void OnNavigateClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id }) NavigationRequested?.Invoke(id);
    }

    public DashboardPage(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        SyncWebUiToggle();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.WebUiEnabled) or nameof(MainViewModel.IsConnected))
        {
            SyncWebUiToggle();
        }
    }

    private void SyncWebUiToggle()
    {
        _syncingWebUiToggle = true;
        try
        {
            if (WebUiToggle.IsOn != ViewModel.WebUiEnabled)
            {
                WebUiToggle.IsOn = ViewModel.WebUiEnabled;
            }
        }
        finally
        {
            _syncingWebUiToggle = false;
        }
    }

    private async void OnWebUiToggled(object sender, RoutedEventArgs e)
    {
        if (_syncingWebUiToggle || sender is not ToggleSwitch toggle) return;
        if (toggle.IsOn == ViewModel.WebUiEnabled) return;
        await ViewModel.ToggleWebUiCommand.ExecuteAsync(null);
        SyncWebUiToggle();
    }

    private async void OnForceStopClicked(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            Title = I18n.Text("Force stop Core?"),
            Content = I18n.Text("This terminates the Core process tree without waiting for normal shutdown. Use this only when graceful stop fails."),
            PrimaryButtonText = I18n.Text("Force Stop"),
            CloseButtonText = I18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                await ViewModel.ForceStopCoreAsync();
            }
            catch (Exception exception)
            {
                ViewModel.ErrorMessage = exception.Message;
            }
        }
    }

    private async void OnChangeTokenClicked(object sender, RoutedEventArgs e)
    {
        var updated = await Views.Dialogs.AdminTokenDialog.ShowAsync(XamlRoot, ViewModel);
        if (!string.IsNullOrEmpty(updated))
        {
            ViewModel.WebUiMessage = I18n.IsChinese
                ? $"管理 Token 已修改并写入 secrets/admin.token：{updated}"
                : $"Admin token updated and saved to secrets/admin.token: {updated}";
        }
    }
}
