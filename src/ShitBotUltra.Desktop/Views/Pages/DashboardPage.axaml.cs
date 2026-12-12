using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class DashboardPage : UserControl
{
    public LocalizationService I18n => LocalizationService.Current;
    public MainViewModel ViewModel { get; }
    public event Action<string>? NavigationRequested;

    private readonly DispatcherTimer _telemetryTimer;
    private bool _syncingToggles;

    public DashboardPage(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();

        _telemetryTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _telemetryTimer.Tick += OnTelemetryTimerTick;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += OnLanguageChanged;
        SyncToggles();
        SyncLocalizedTexts();
        _telemetryTimer.Start();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _telemetryTimer.Stop();
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
    }

    private async void OnTelemetryTimerTick(object? sender, EventArgs e)
    {
        if (!ViewModel.TelemetryAutoRefresh || !ViewModel.IsConnected || ViewModel.IsBusy)
            return;
        await ViewModel.SilentTelemetryTickAsync();
    }

    private void OnLanguageChanged() => SyncLocalizedTexts();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.WebUiEnabled):
            case nameof(MainViewModel.IsConnected):
            case nameof(MainViewModel.TelemetryAutoRefresh):
                SyncToggles();
                break;
            case nameof(MainViewModel.ErrorMessage):
            case nameof(MainViewModel.InstanceIdText):
            case nameof(MainViewModel.ConnectionModeText):
            case nameof(MainViewModel.WebUiMessage):
            case nameof(MainViewModel.ManagementUrlText):
                SyncLocalizedTexts();
                break;
            case null or "":
                SyncToggles();
                SyncLocalizedTexts();
                break;
        }
    }

    private void SyncToggles()
    {
        _syncingToggles = true;
        try
        {
            if (WebUiToggle.IsChecked != ViewModel.WebUiEnabled)
                WebUiToggle.IsChecked = ViewModel.WebUiEnabled;

            if (AutoRefreshCheck.IsChecked != ViewModel.TelemetryAutoRefresh)
                AutoRefreshCheck.IsChecked = ViewModel.TelemetryAutoRefresh;
        }
        finally
        {
            _syncingToggles = false;
        }
    }

    private void SyncLocalizedTexts()
    {
        ErrorBannerText.Text = I18n.Text(ViewModel.ErrorMessage);
        InstanceSummaryText.Text = I18n.Text(ViewModel.InstanceIdText);
        ConnectionModeBannerText.Text = I18n.Text(ViewModel.ConnectionModeText);
        WebUiStatusBannerText.Text = I18n.Text(ViewModel.WebUiMessage);
        ManagementUrlBannerText.Text = I18n.Text(ViewModel.ManagementUrlText);
    }

    private void OnNavigateClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string id })
            NavigationRequested?.Invoke(id);
    }

    private async void OnWebUiCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingToggles || sender is not ToggleSwitch toggle) return;
        var next = toggle.IsChecked == true;
        if (next == ViewModel.WebUiEnabled) return;
        await ViewModel.ToggleWebUiCommand.ExecuteAsync(null);
        SyncToggles();
    }

    private async void OnAutoRefreshCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingToggles || sender is not CheckBox check) return;
        var next = check.IsChecked == true;
        if (next == ViewModel.TelemetryAutoRefresh) return;
        await ViewModel.SetTelemetryAutoRefreshAsync(next);
        SyncToggles();
    }

    private async void OnHideNodeTelemetryClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { Tag: string nodeId } || string.IsNullOrWhiteSpace(nodeId)) return;
        await ViewModel.HideTelemetryNodeAsync(nodeId);
    }

    private async void OnRestoreHiddenTelemetryClicked(object? sender, RoutedEventArgs e)
    {
        await ViewModel.ResetHiddenTelemetryNodesAsync();
    }

    private async void OnTelemetrySettingsClicked(object? sender, RoutedEventArgs e)
    {
        var showHost = new CheckBox
        {
            Content = I18n.Text("Show Core host process resource card"),
            IsChecked = ViewModel.ShowHostTelemetry
        };
        var showServers = new CheckBox
        {
            Content = I18n.Text("Show per-server resource telemetry cards"),
            IsChecked = ViewModel.ShowServerTelemetry
        };
        var autoRefresh = new CheckBox
        {
            Content = I18n.Text("Auto-refresh telemetry every 15 seconds while connected"),
            IsChecked = ViewModel.TelemetryAutoRefresh
        };

        var hiddenList = new StackPanel { Spacing = 6 };
        void RebuildHiddenList()
        {
            hiddenList.Children.Clear();
            var hidden = ViewModel.HiddenTelemetryNodeIds.ToArray();
            if (hidden.Length == 0)
            {
                var empty = new TextBlock
                {
                    Text = I18n.Text("No server cards are hidden."),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                };
                empty.Classes.Add("ultra-muted");
                hiddenList.Children.Add(empty);
                return;
            }

            foreach (var nodeId in hidden)
            {
                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

                var idText = new TextBlock
                {
                    Text = nodeId,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeight.Medium
                };
                var showBtn = new Button
                {
                    Content = I18n.Text("Show"),
                    Padding = new Thickness(10, 4),
                    FontSize = 11
                };
                showBtn.Classes.Add("ultra-secondary");
                showBtn.Click += async (_, _) =>
                {
                    await ViewModel.UnhideTelemetryNodeAsync(nodeId);
                    RebuildHiddenList();
                };

                Grid.SetColumn(idText, 0);
                Grid.SetColumn(showBtn, 1);
                row.Children.Add(idText);
                row.Children.Add(showBtn);
                hiddenList.Children.Add(row);
            }
        }
        RebuildHiddenList();

        var restoreAllBtn = new Button
        {
            Content = I18n.Text("Restore all hidden servers"),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        restoreAllBtn.Classes.Add("ultra-secondary");
        restoreAllBtn.Click += async (_, _) =>
        {
            await ViewModel.ResetHiddenTelemetryNodesAsync();
            RebuildHiddenList();
        };

        var hiddenCard = new Border();
        hiddenCard.Classes.Add("ultra-subcard");
        var hiddenBody = new StackPanel { Spacing = 8 };
        hiddenBody.Children.Add(new TextBlock
        {
            Text = I18n.Text("Hidden server nodes"),
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        });
        hiddenBody.Children.Add(hiddenList);
        hiddenBody.Children.Add(restoreAllBtn);
        hiddenCard.Child = hiddenBody;

        var body = new StackPanel { Spacing = 12, MinWidth = 420 };
        body.Children.Add(showHost);
        body.Children.Add(showServers);
        body.Children.Add(autoRefresh);
        body.Children.Add(hiddenCard);

        await ModalDialog.ShowCustomAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Telemetry display settings"),
            body,
            I18n.Text("Apply"),
            null,
            I18n.Text("Cancel"),
            async _ =>
            {
                await ViewModel.SetHostTelemetryVisibleAsync(showHost.IsChecked == true);
                await ViewModel.SetServerTelemetryVisibleAsync(showServers.IsChecked == true);
                await ViewModel.SetTelemetryAutoRefreshAsync(autoRefresh.IsChecked == true);
                SyncToggles();
                return null;
            },
            minWidth: 460,
            maxWidth: 620);
    }

    private async void OnForceStopClicked(object? sender, RoutedEventArgs e)
    {
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Force stop Core?"),
            I18n.Text("This terminates the Core process tree without waiting for normal shutdown. Use this only when graceful stop fails."),
            I18n.Text("Force Stop"),
            I18n.Text("Cancel")))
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

    private async void OnChangeTokenClicked(object? sender, RoutedEventArgs e)
    {
        var updated = await AdminTokenDialog.ShowAsync(ModalDialog.RequireOwner(), ViewModel);
        if (!string.IsNullOrEmpty(updated))
        {
            ViewModel.WebUiMessage = I18n.IsChinese
                ? $"管理 Token 已修改并写入 secrets/admin.token：{updated}"
                : $"Admin token updated and saved to secrets/admin.token: {updated}";
        }
    }
}
