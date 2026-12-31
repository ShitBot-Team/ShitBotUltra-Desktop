using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;
using shitbotteam.ultra.desktop.Views.Pages;

namespace shitbotteam.ultra.desktop;

public sealed partial class MainWindow : Window
{
    private sealed record NavGroupEntry(
        string Id,
        Button HeaderButton,
        StackPanel ItemsPanel,
        PathIcon Chevron,
        string[] PageIds);

    private readonly IServiceProvider _services;
    private readonly MainViewModel _viewModel;
    private readonly SettingsViewModel _settingsViewModel;
    private readonly LogsViewModel _logsViewModel;
    private readonly SectionsViewModel _sectionsViewModel;
    private readonly EventsViewModel _eventsViewModel;
    private readonly CoreLogService _logService;
    private readonly DesktopUpdateService _desktopUpdates;
    private readonly DesktopSettingsStore _settingsStore;
    private readonly Dictionary<string, UserControl> _pages = new(StringComparer.Ordinal);
    private readonly List<Button> _navButtons = [];
    private readonly List<NavGroupEntry> _navGroups = [];
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal);
    private Flyout? _activityFlyout;
    private TrayIconService? _trayIcon;
    private string _currentPageId = "overview";
    private bool _selecting;
    private bool _navigating;
    private bool _initialized;
    private bool _allowClose;
    private bool _closePromptOpen;
    private bool _sidebarCollapsed;
    // Windows controls the radius of native acrylic. Our slider controls the app backdrop.
    private static readonly IReadOnlyList<WindowTransparencyLevel> GlassTransparency =
        [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None];
    private static readonly IReadOnlyList<WindowTransparencyLevel> SolidTransparency =
        [WindowTransparencyLevel.None];
    private readonly BlurEffect _backdropBlurEffect = new() { Radius = DesktopSettings.DefaultGlassBlurRadius };
    private static readonly Geometry CollapseChevronGeometry = Geometry.Parse("M15.41 7.41L14 6l-6 6 6 6 1.41-1.41L10.83 12z");
    private static readonly Geometry ExpandChevronGeometry = Geometry.Parse("M10 6L8.59 7.41 13.17 12l-4.58 4.59L10 18l6-6z");
    private static readonly Geometry GroupExpandedGeometry = Geometry.Parse("M7.41 8.59L12 13.17l4.59-4.58L18 10l-6 6-6-6 1.41-1.41z");
    private static readonly Geometry GroupCollapsedGeometry = Geometry.Parse("M8.59 16.59L13.17 12 8.59 7.41 10 6l6 6-6 6-1.41-1.41z");
    private static readonly Geometry SunIconGeometry = Geometry.Parse("M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10zm0-5v2m0 16v2M4.93 4.93l1.41 1.41m11.32 11.32l1.41 1.41M2 12h2m16 0h2M4.93 19.07l1.41-1.41m11.32-11.32l1.41-1.41");
    private static readonly Geometry MoonIconGeometry = Geometry.Parse("M12 3a9 9 0 1 0 9 9c0-.46-.04-.92-.1-1.36a5.389 5.389 0 0 1-4.4 2.26 5.403 5.403 0 0 1-3.14-9.8c-.44-.06-.9-.1-1.36-.1z");

    public LocalizationService I18n => LocalizationService.Current;
    public MainViewModel ViewModel => _viewModel;

    public MainWindow(IServiceProvider services)
    {
        _services = services;
        _viewModel = services.GetRequiredService<MainViewModel>();
        _settingsViewModel = services.GetRequiredService<SettingsViewModel>();
        _logsViewModel = services.GetRequiredService<LogsViewModel>();
        _sectionsViewModel = services.GetRequiredService<SectionsViewModel>();
        _eventsViewModel = services.GetRequiredService<EventsViewModel>();
        _logService = services.GetRequiredService<CoreLogService>();
        _desktopUpdates = services.GetRequiredService<DesktopUpdateService>();
        _settingsStore = services.GetRequiredService<DesktopSettingsStore>();
        DataContext = _viewModel;

        InitializeComponent();

        var windowIconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(windowIconPath)) Icon = new WindowIcon(windowIconPath);

        var logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.png");
        if (File.Exists(logoPath)) BrandLogoImage.Source = new Bitmap(logoPath);

        _navGroups.AddRange([
            new("workspace", GroupHeader_workspace, GroupItems_workspace, GroupChevron_workspace, ["overview", "events", "logs"]),
            new("connections", GroupHeader_connections, GroupItems_connections, GroupChevron_connections, ["nodes", "adapters", "routes"]),
            new("data", GroupHeader_data, GroupItems_data, GroupChevron_data, ["players", "bindings", "imports"]),
            new("binding_security", GroupHeader_binding_security, GroupItems_binding_security, GroupChevron_binding_security, ["groups", "binding_rules", "password_reset"]),
            new("automation", GroupHeader_automation, GroupItems_automation, GroupChevron_automation, ["commands", "actions", "tasks"]),
            new("extensions", GroupHeader_extensions, GroupItems_extensions, GroupChevron_extensions, ["plugins", "templates", "rendering"]),
            new("system", GroupHeader_system, GroupItems_system, GroupChevron_system, ["database"])
        ]);

        foreach (var group in _navGroups)
            _navButtons.AddRange(group.ItemsPanel.Children.OfType<Button>());
        _navButtons.AddRange(FooterNavStack.Children.OfType<Button>().Where(b => !ReferenceEquals(b, SidebarCollapseButton)));

        try
        {
            _trayIcon = new TrayIconService(this);
            _trayIcon.ExitRequested += OnTrayExitRequested;
        }
        catch (Exception exception)
        {
            _logService.Warning("Tray", $"System tray integration is unavailable: {exception.Message}");
            _viewModel.ErrorMessage = "System tray integration is unavailable. The main window can still be closed normally.";
        }

        _settingsViewModel.SettingsApplied += OnSettingsApplied;
        _settingsViewModel.GlassAppearanceChanged += OnGlassAppearanceChanged;
        _sectionsViewModel.DraftChanged += UpdateHeaderDraftIndicator;
        _sectionsViewModel.ConfigurationSaved += OnConfigurationSaved;
        _sectionsViewModel.PropertyChanged += OnSectionsPropertyChanged;
        I18n.LanguageChanged += OnLanguageChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        PropertyChanged += OnWindowPropertyChanged;
        _desktopUpdates.ConfirmExitRequested += OnConfirmUpdateExitAsync;
        _desktopUpdates.ExitRequested += OnUpdateExitRequested;
        _activityFlyout = ConnectionBadgeButton.Flyout as Flyout;
        if (_activityFlyout is not null) _activityFlyout.Opening += OnActivityFlyoutOpening;

        ShowPage("overview");
        SelectNavigation("overview");
        UpdateConnectionText();
        UpdateHeaderDraftIndicator();
        UpdateThemeLabel();
        ApplyCurrentGlassAppearance();

        Opened += OnOpened;
        KeyDown += OnWindowKeyDown;
        Closing += OnWindowClosing;
        Closed += OnClosed;
    }

    private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control)
            && ContentHost.Content is IDraftPage { SharesConfigDraft: true }
            && _sectionsViewModel.HasDocument
            && _sectionsViewModel.IsDirty
            && !_sectionsViewModel.IsBusy)
        {
            e.Handled = true;
            await _sectionsViewModel.SaveAsync();
        }
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        await _settingsViewModel.LoadAsync();
        ApplyCurrentGlassAppearance();
        await _viewModel.InitializeAsync();
        if (await CheckStartupQuickStartAsync())
            return;
        await CheckStartupWhatsChangedAsync();
    }

    private async void OnQuickStartClicked(object? sender, RoutedEventArgs e)
    {
        var target = await QuickStartDialog.ShowAsync(
            this,
            _services.GetRequiredService<CoreApiClient>(),
            _sectionsViewModel,
            _settingsViewModel,
            startInWizard: true);
        if (!string.IsNullOrWhiteSpace(target))
            await NavigateAsync(target);
    }

    private async Task<bool> CheckStartupQuickStartAsync()
    {
        try
        {
            if (_viewModel.NeedsPublicTokenChange) return false;
            var settings = await _settingsStore.LoadAsync();
            if (settings.QuickStartDismissed) return false;
            await _sectionsViewModel.EnsureLoadedAsync();
            if (!_sectionsViewModel.HasDocument) return false;
            if (_sectionsViewModel.GetCollectionRows("nodes").Count > 0
                || _sectionsViewModel.GetCollectionRows("connections").Count > 0)
                return false;

            var target = await QuickStartDialog.ShowAsync(
                this,
                _services.GetRequiredService<CoreApiClient>(),
                _sectionsViewModel,
                _settingsViewModel,
                startInWizard: false);
            if (!string.IsNullOrWhiteSpace(target))
                await NavigateAsync(target);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OnGroupHeaderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string groupId }) return;
        if (!_collapsedGroups.Add(groupId))
            _collapsedGroups.Remove(groupId);
        SyncGroupStates();
    }

    private void SyncGroupStates()
    {
        foreach (var group in _navGroups)
        {
            var groupCollapsed = _collapsedGroups.Contains(group.Id);
            group.HeaderButton.IsVisible = !_sidebarCollapsed;
            group.ItemsPanel.IsVisible = _sidebarCollapsed || !groupCollapsed;
            group.Chevron.Data = groupCollapsed ? GroupCollapsedGeometry : GroupExpandedGeometry;
        }
    }

    private async void OnNavButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_selecting || sender is not Button { Tag: string pageId }) return;
        await NavigateAsync(pageId);
    }

    private static bool IsSharedConfigRoute(string pageId) => pageId is
        "nodes" or "adapters" or "routes" or "groups" or "binding_rules"
        or "password_reset" or "commands" or "rendering" or "database" or "tasks";

    public async Task NavigateAsync(string pageId)
    {
        if (_navigating || pageId == _currentPageId)
        {
            SelectNavigation(_currentPageId);
            return;
        }

        _navigating = true;
        try
        {
            var canShareDraft = ContentHost.Content is IDraftPage { SharesConfigDraft: true } && IsSharedConfigRoute(pageId);
            if (!canShareDraft && HasDraft() && !await ConfirmDiscardAsync("Leave this page?", "This page has unsaved changes. Leave it and keep the draft in this Desktop session?"))
            {
                SelectNavigation(_currentPageId);
                return;
            }
            ShowPage(pageId);
            SelectNavigation(pageId);
        }
        finally
        {
            _navigating = false;
        }
    }

    private void SelectNavigation(string id)
    {
        _selecting = true;
        try
        {
            var parentGroup = _navGroups.FirstOrDefault(g => g.PageIds.Contains(id));
            if (parentGroup is not null && _collapsedGroups.Remove(parentGroup.Id))
                SyncGroupStates();

            foreach (var button in _navButtons)
            {
                button.Classes.Set("ultra-nav-active", button.Tag as string == id);
            }
        }
        finally
        {
            _selecting = false;
        }
    }

    private void ShowPage(string pageId)
    {
        if (!_pages.TryGetValue(pageId, out var page))
        {
            page = pageId switch
            {
                "overview" => CreateDashboard(),
                "events" => _services.GetRequiredService<EventsPage>(),
                "logs" => _services.GetRequiredService<LogsPage>(),
                "nodes" => _services.GetRequiredService<NodesPage>(),
                "adapters" => _services.GetRequiredService<AdaptersPage>(),
                "routes" => _services.GetRequiredService<RoutesPage>(),
                "players" => _services.GetRequiredService<PlayersPage>(),
                "bindings" => _services.GetRequiredService<BindingsPage>(),
                "imports" => _services.GetRequiredService<ImportsPage>(),
                "groups" => _services.GetRequiredService<GroupsPage>(),
                "binding_rules" => _services.GetRequiredService<BindingRulesPage>(),
                "password_reset" => _services.GetRequiredService<PasswordResetPage>(),
                "commands" => _services.GetRequiredService<CommandsPage>(),
                "actions" => _services.GetRequiredService<ActionsPage>(),
                "tasks" => _services.GetRequiredService<TasksPage>(),
                "plugins" => _services.GetRequiredService<PluginsPage>(),
                "templates" => _services.GetRequiredService<TemplatesPage>(),
                "rendering" => _services.GetRequiredService<RenderingPage>(),
                "database" => _services.GetRequiredService<DatabasePage>(),
                "updates" => _services.GetRequiredService<UpdatesPage>(),
                "settings" => _services.GetRequiredService<SettingsPage>(),
                _ => throw new ArgumentException("Unknown Desktop page.", nameof(pageId))
            };
            _pages.Add(pageId, page);
        }
        ContentHost.Content = page;
        _currentPageId = pageId;
        UpdateHeading();
    }

    private DashboardPage CreateDashboard()
    {
        var page = _services.GetRequiredService<DashboardPage>();
        page.NavigationRequested += OnPageNavigationRequested;
        return page;
    }

    private async void OnPageNavigationRequested(string id) => await NavigateAsync(id);

    private void OnLanguageChanged()
    {
        UpdateHeading();
        UpdateConnectionText();
        UpdateHeaderDraftIndicator();
        UpdateThemeLabel();
        UpdateSidebarToggleCopy();
    }

    private void OnConfigurationSaved()
    {
        if (_viewModel.IsConnected && _viewModel.IsNotBusy)
            _ = _viewModel.RefreshCommand.ExecuteAsync(null);
    }

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.SectionsText)
                or nameof(SectionsViewModel.HasDocument)
                or nameof(SectionsViewModel.IsLiveHttpMode)
                or nameof(SectionsViewModel.RestartRequired))
        {
            UpdateHeaderDraftIndicator();
        }
    }

    private void UpdateHeaderDraftIndicator()
    {
        HeaderDraftDot.IsVisible = _sectionsViewModel.IsDirty;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(MainViewModel.HeaderBadgeText)
                or nameof(MainViewModel.ConnectionState)
                or nameof(MainViewModel.IsConnected)
                or nameof(MainViewModel.IsReconnecting)
                or nameof(MainViewModel.ActivePort))
        {
            UpdateConnectionText();
        }
    }

    private void UpdateConnectionText()
    {
        ConnectionBadgeText.Text = _viewModel.HeaderBadgeText;
    }

    private void OnActivityFlyoutOpening(object? sender, EventArgs e) => BuildActivityFlyoutContent();

    private void BuildActivityFlyoutContent()
    {
        ActivityFlyoutBody.Children.Clear();

        var headerGrid = new Grid { ColumnSpacing = 10 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var title = new TextBlock
        {
            Text = I18n.Text("Core status & activity"),
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(title, 0);
        headerGrid.Children.Add(title);

        var statusText = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        statusText.Bind(TextBlock.ForegroundProperty, statusText.GetResourceObservable(_viewModel.IsConnected ? "UltraSuccessBrush" : "UltraMutedBrush"));
        statusText.Text = _viewModel.CoreStateText;

        var portBadge = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(9, 3),
            Child = statusText
        };
        portBadge.Bind(Border.BackgroundProperty, portBadge.GetResourceObservable(_viewModel.IsConnected ? "UltraSuccessSoftBrush" : "UltraRaisedBrush"));
        Grid.SetColumn(portBadge, 1);
        headerGrid.Children.Add(portBadge);
        ActivityFlyoutBody.Children.Add(headerGrid);

        // Quick host actions card
        var hostStack = new StackPanel { Spacing = 8 };
        var endpointText = new TextBlock
        {
            Text = $"{_viewModel.FixedEndpointUrl} · {_viewModel.UptimeText}",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        endpointText.Classes.Add("ultra-muted");
        hostStack.Children.Add(endpointText);

        var hostButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var reconnectBtn = new Button
        {
            Content = I18n.Text("Reconnect"),
            IsEnabled = _viewModel.IsNotBusy
        };
        reconnectBtn.Classes.Add("ultra-secondary");
        reconnectBtn.Click += async (_, _) =>
        {
            _activityFlyout?.Hide();
            await _viewModel.StartCoreCommand.ExecuteAsync(null);
        };
        hostButtons.Children.Add(reconnectBtn);

        if (_viewModel.IsManagedProcess)
        {
            var restartBtn = new Button
            {
                Content = I18n.Text("Restart Core"),
                IsEnabled = _viewModel.IsNotBusy
            };
            restartBtn.Classes.Add("ultra-secondary");
            restartBtn.Click += async (_, _) =>
            {
                _activityFlyout?.Hide();
                await _viewModel.RestartCoreCommand.ExecuteAsync(null);
            };
            hostButtons.Children.Add(restartBtn);
        }
        hostStack.Children.Add(hostButtons);
        var hostCard = new Border { Child = hostStack };
        hostCard.Classes.Add("ultra-subcard");
        ActivityFlyoutBody.Children.Add(hostCard);

        // Shared configuration sync summary
        if (_sectionsViewModel.HasDocument)
        {
            var draftStack = new StackPanel { Spacing = 8 };
            var (statusKey, brushKey) = _sectionsViewModel.IsDirty
                ? ("Unsaved edits", "UltraWarningBrush")
                : _sectionsViewModel.RestartRequired
                    ? ("Restart required", "UltraWarningBrush")
                    : _sectionsViewModel.IsLiveHttpMode
                        ? ("Live · Cache & DB", "UltraSuccessBrush")
                        : ("Offline (config.yaml)", "UltraWarningBrush");
            var draftStatus = new TextBlock
            {
                Text = I18n.Text(statusKey),
                FontWeight = FontWeight.SemiBold,
                FontSize = 12
            };
            draftStatus.Bind(TextBlock.ForegroundProperty, draftStatus.GetResourceObservable(brushKey));
            draftStack.Children.Add(draftStatus);

            if (!string.IsNullOrWhiteSpace(_sectionsViewModel.StatusMessage))
            {
                var detailText = new TextBlock
                {
                    Text = I18n.Text(_sectionsViewModel.StatusMessage),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                };
                detailText.Classes.Add("ultra-muted");
                draftStack.Children.Add(detailText);
            }

            if (_sectionsViewModel.IsDirty)
            {
                var draftActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var saveBtn = new Button
                {
                    Content = I18n.Text("Save"),
                    IsEnabled = !_sectionsViewModel.IsBusy
                };
                saveBtn.Classes.Add("ultra-primary");
                saveBtn.Click += async (_, _) =>
                {
                    await _sectionsViewModel.SaveAsync();
                    BuildActivityFlyoutContent();
                };
                var discardBtn = new Button
                {
                    Content = I18n.Text("Undo changes"),
                    IsEnabled = !_sectionsViewModel.IsBusy
                };
                discardBtn.Classes.Add("ultra-secondary");
                discardBtn.Click += (_, _) =>
                {
                    _sectionsViewModel.DiscardDraftChanges();
                    BuildActivityFlyoutContent();
                };
                draftActions.Children.Add(saveBtn);
                draftActions.Children.Add(discardBtn);
                draftStack.Children.Add(draftActions);
            }
            var draftCard = new Border { Child = draftStack };
            draftCard.Classes.Add("ultra-subcard");
            ActivityFlyoutBody.Children.Add(draftCard);
        }

        // Recent Core events preview (EasyBot notification popover feel)
        var eventsHeader = new Grid { ColumnSpacing = 8 };
        eventsHeader.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        eventsHeader.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        eventsHeader.Children.Add(new TextBlock
        {
            Text = I18n.Text("Recent events"),
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        });
        var viewEventsBtn = new Button { Content = I18n.Text("View all") };
        viewEventsBtn.Classes.Add("ultra-chip");
        viewEventsBtn.Click += async (_, _) =>
        {
            _activityFlyout?.Hide();
            await NavigateAsync("events");
        };
        Grid.SetColumn(viewEventsBtn, 1);
        eventsHeader.Children.Add(viewEventsBtn);
        ActivityFlyoutBody.Children.Add(eventsHeader);

        var recentEvents = _eventsViewModel.Events
            .Where(ev => !string.Equals(ev.Type, "connections", StringComparison.Ordinal))
            .Take(4)
            .ToList();
        if (recentEvents.Count == 0)
            recentEvents = _eventsViewModel.Events.Take(4).ToList();

        if (recentEvents.Count == 0)
        {
            var emptyEv = new TextBlock
            {
                Text = I18n.Text("No recent events yet."),
                FontSize = 12
            };
            emptyEv.Classes.Add("ultra-muted");
            ActivityFlyoutBody.Children.Add(emptyEv);
        }
        else
        {
            var eventList = new StackPanel { Spacing = 6 };
            foreach (var ev in recentEvents)
            {
                var rowPanel = new StackPanel { Spacing = 2 };
                var topLine = new Grid { ColumnSpacing = 8 };
                topLine.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                topLine.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                var evTitle = new TextBlock { Text = ev.Title, FontWeight = FontWeight.SemiBold, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
                var evTime = new TextBlock { Text = ev.TimeDisplay, FontSize = 11 };
                evTime.Classes.Add("ultra-muted");
                Grid.SetColumn(evTitle, 0);
                Grid.SetColumn(evTime, 1);
                topLine.Children.Add(evTitle);
                topLine.Children.Add(evTime);
                rowPanel.Children.Add(topLine);
                if (!string.IsNullOrWhiteSpace(ev.Summary))
                {
                    var summaryText = new TextBlock
                    {
                        Text = ev.Summary,
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    summaryText.Classes.Add("ultra-muted");
                    rowPanel.Children.Add(summaryText);
                }
                var evBorder = new Border { Padding = new Thickness(10, 7), Child = rowPanel };
                evBorder.Classes.Add("ultra-subcard");
                eventList.Children.Add(evBorder);
            }
            ActivityFlyoutBody.Children.Add(eventList);
        }
    }

    private void UpdateHeading()
    {
        var (title, group) = _currentPageId switch
        {
            "events" => ("Events", "Workspace"),
            "logs" => ("Activity logs", "Workspace"),
            "nodes" => ("Game servers", "Connection management"),
            "adapters" => ("Bot adapters", "Connection management"),
            "routes" => ("Message routes", "Connection management"),
            "players" => ("Players", "Data management"),
            "bindings" => ("Bindings and whitelist", "Data management"),
            "imports" => ("Whitelist import", "Data management"),
            "groups" => ("Server groups", "Binding & security"),
            "binding_rules" => ("Binding rules", "Binding & security"),
            "password_reset" => ("Password reset", "Binding & security"),
            "commands" => ("Custom commands", "Commands & automation"),
            "actions" => ("Remote actions", "Commands & automation"),
            "tasks" => ("Tasks", "Commands & automation"),
            "plugins" => ("Plugins", "Extensions & rendering"),
            "templates" => ("Templates", "Extensions & rendering"),
            "rendering" => ("Renderer settings", "Extensions & rendering"),
            "database" => ("Database storage", "System settings"),
            "updates" => ("Updates", "Desktop"),
            "settings" => ("Settings", "Desktop"),
            _ => ("Overview", "Workspace")
        };
        PageTitleText.Text = I18n.Text(title);
        PageGroupText.Text = I18n.Text(group).ToUpperInvariant();
    }

    private void UpdateThemeLabel()
    {
        var isDark = (Application.Current?.ActualThemeVariant ?? ThemeVariant.Light) == ThemeVariant.Dark;
        ThemeToggleIcon.Data = isDark ? SunIconGeometry : MoonIconGeometry;
        ToolTip.SetTip(ThemeToggleButton, I18n.Text(isDark ? "Light theme" : "Dark theme"));
    }

    private static bool HasDraft(object? content) => content is IDraftPage { HasUnsavedChanges: true };
    private bool HasDraft() => HasDraft(ContentHost.Content);
    private bool HasAnyDraft() => _pages.Values.Any(HasDraft);

    private async Task<bool> ConfirmDiscardAsync(string title, string text)
    {
        try
        {
            return await ModalDialog.ShowConfirmAsync(
                this,
                I18n.Text(title),
                I18n.Text(text),
                I18n.Text("Continue"),
                I18n.Text("Keep changes"));
        }
        catch (Exception exception)
        {
            _logService.Warning("Desktop", $"Could not show confirmation ({exception.GetType().Name}).");
            return false;
        }
    }

    private void OnThemeClicked(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = Application.Current.ActualThemeVariant == ThemeVariant.Dark
            ? ThemeVariant.Light
            : ThemeVariant.Dark;
        UpdateThemeLabel();
    }

    private void OnSettingsApplied(DesktopSettings settings)
    {
        ApplySidebarCollapsed(settings.SidebarCollapsed);
        ApplyGlassAppearance(settings.GlassBlurRadius, settings.GlassSurfaceOpacity);
        if (_trayIcon is null) return;
        try
        {
            _trayIcon.MinimizeOnClose = settings.MinimizeToTrayOnClose;
        }
        catch (Exception exception)
        {
            _viewModel.ErrorMessage = $"Could not update the system tray: {exception.Message}";
            _logService.Warning("Tray", exception.Message);
        }
    }

    private void OnGlassAppearanceChanged(double blurRadius, double surfaceOpacity)
    {
        ApplyGlassAppearance(blurRadius, surfaceOpacity);
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ActualTransparencyLevelProperty)
            ApplyCurrentGlassAppearance();
    }

    private void ApplyCurrentGlassAppearance()
    {
        ApplyGlassAppearance(_settingsViewModel.GlassBlurRadius, _settingsViewModel.GlassSurfaceOpacity);
    }

    private void ApplyGlassAppearance(double blurRadius, double surfaceOpacity)
    {
        var clampedBlur = double.IsFinite(blurRadius)
            ? Math.Clamp(blurRadius, DesktopSettings.MinGlassBlurRadius, DesktopSettings.MaxGlassBlurRadius)
            : DesktopSettings.DefaultGlassBlurRadius;
        var glassEnabled = clampedBlur > 0;
        _backdropBlurEffect.Radius = clampedBlur;
        BackdropLayer.Effect = glassEnabled ? _backdropBlurEffect : null;
        BackdropLayer.IsVisible = glassEnabled;

        var target = glassEnabled ? GlassTransparency : SolidTransparency;
        if (!ReferenceEquals(TransparencyLevelHint, target))
            TransparencyLevelHint = target;

        var platformBlur = ActualTransparencyLevel == WindowTransparencyLevel.AcrylicBlur
            || ActualTransparencyLevel == WindowTransparencyLevel.Blur;
        if (Application.Current is App app)
            app.ApplyGlassAppearance(surfaceOpacity, glassEnabled, platformBlur);
    }

    private async void OnToggleSidebarClicked(object? sender, RoutedEventArgs e)
    {
        var next = !_sidebarCollapsed;
        ApplySidebarCollapsed(next);
        try
        {
            await _settingsViewModel.SetSidebarCollapsedAsync(next);
        }
        catch (Exception exception)
        {
            _logService.Warning("Desktop", $"Failed to persist sidebar state: {exception.Message}");
        }
    }

    private void ApplySidebarCollapsed(bool collapsed)
    {
        _sidebarCollapsed = collapsed;
        NavSidebar.Width = collapsed ? 66 : 224;

        BrandTextPanel.IsVisible = !collapsed;
        BrandHeaderGrid.ColumnSpacing = collapsed ? 0 : 12;
        BrandHeaderGrid.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        if (BrandHeaderGrid.ColumnDefinitions.Count >= 2)
            BrandHeaderGrid.ColumnDefinitions[1].Width = collapsed ? new GridLength(0) : GridLength.Star;
        BrandHeaderBorder.Padding = collapsed ? new Thickness(0, 12) : new Thickness(16, 12);

        SyncGroupStates();

        foreach (var button in _navButtons.Append(SidebarCollapseButton))
        {
            button.HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            button.Padding = collapsed ? new Thickness(0, 7) : new Thickness(11, 6);
            if (button.Content is StackPanel sp)
            {
                sp.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                sp.Spacing = collapsed ? 0 : 10;
                foreach (var label in sp.Children.OfType<TextBlock>())
                    label.IsVisible = !collapsed;
            }
            else if (button.Content is Grid grid)
            {
                grid.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                grid.ColumnSpacing = collapsed ? 0 : 10;
                if (grid.ColumnDefinitions.Count >= 2)
                    grid.ColumnDefinitions[1].Width = collapsed ? new GridLength(0) : GridLength.Star;
                foreach (var label in grid.Children.OfType<TextBlock>())
                    label.IsVisible = !collapsed;
            }
        }

        UpdateSidebarToggleCopy();
    }

    private void UpdateSidebarToggleCopy()
    {
        var label = I18n.Text(_sidebarCollapsed ? "Expand sidebar" : "Collapse sidebar");
        SidebarCollapseText.Text = label;
        SidebarCollapseIcon.Data = _sidebarCollapsed ? ExpandChevronGeometry : CollapseChevronGeometry;
        ToolTip.SetTip(SidebarCollapseButton, label);
    }

    private async Task CheckStartupWhatsChangedAsync()
    {
        try
        {
            var currentVersion = _desktopUpdates.CurrentVersion;
            if (!DesktopUpdateService.TryParseVersion(currentVersion, out _))
                return;

            var pending = await _desktopUpdates.TryReadPendingWhatsChangedAsync();
            var settings = await _settingsStore.LoadAsync();

            if (pending is not null)
            {
                var cmpPrev = DesktopUpdateService.CompareVersionStrings(currentVersion, pending.PreviousVersion);
                if (cmpPrev > 0)
                {
                    IReadOnlyList<ReleaseChangelogEntry> entries = pending.Entries;
                    if (entries.Count == 0 || DesktopUpdateService.CompareVersionStrings(currentVersion, pending.TargetVersion) != 0)
                    {
                        try
                        {
                            var fetched = await _desktopUpdates.FetchChangelogRangeAsync(pending.PreviousVersion, currentVersion);
                            if (fetched.Count > 0) entries = fetched;
                        }
                        catch (Exception)
                        {
                        }
                    }

                    await WhatsChangedDialog.ShowAsync(
                        this,
                        I18n.Text("What's Changed"),
                        pending.PreviousVersion,
                        currentVersion,
                        entries,
                        new Uri($"https://github.com/{GitHubReleaseClient.DesktopRepository}/releases"));
                    _desktopUpdates.ClearPendingWhatsChanged();
                    await _settingsViewModel.RecordLastSeenAppVersionAsync(currentVersion);
                    return;
                }

                _desktopUpdates.ClearPendingWhatsChanged();
            }

            if (!string.IsNullOrWhiteSpace(settings.LastSeenAppVersion)
                && DesktopUpdateService.CompareVersionStrings(currentVersion, settings.LastSeenAppVersion) > 0)
            {
                IReadOnlyList<ReleaseChangelogEntry> entries = [];
                try
                {
                    entries = await _desktopUpdates.FetchChangelogRangeAsync(settings.LastSeenAppVersion, currentVersion);
                }
                catch (Exception)
                {
                }

                if (entries.Count > 0)
                {
                    await WhatsChangedDialog.ShowAsync(
                        this,
                        I18n.Text("What's Changed"),
                        settings.LastSeenAppVersion,
                        currentVersion,
                        entries,
                        new Uri($"https://github.com/{GitHubReleaseClient.DesktopRepository}/releases"));
                }
                await _settingsViewModel.RecordLastSeenAppVersionAsync(currentVersion);
                return;
            }

            if (string.IsNullOrWhiteSpace(settings.LastSeenAppVersion))
                await _settingsViewModel.RecordLastSeenAppVersionAsync(currentVersion);
        }
        catch (Exception exception)
        {
            _logService.Warning("Updates", $"Startup changelog check failed: {exception.Message}");
        }
    }

    private async void OnTrayExitRequested()
    {
        await CompleteUserExitAsync(HasAnyDraft(), restoreIfHidden: true);
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose) return;

        if (_trayIcon is { MinimizeOnClose: true }
            && args.CloseReason is not (WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown))
        {
            args.Cancel = true;
            Hide();
            return;
        }

        if (_closePromptOpen)
        {
            args.Cancel = true;
            return;
        }

        var hasDraft = HasAnyDraft();
        if (!hasDraft && !_viewModel.NeedsCoreShutdownOnExit) return;

        args.Cancel = true;
        await CompleteUserExitAsync(hasDraft, restoreIfHidden: false);
    }

    private async Task CompleteUserExitAsync(bool hasDraft, bool restoreIfHidden)
    {
        if (_allowClose || _closePromptOpen || (_navigating && hasDraft)) return;
        _closePromptOpen = true;
        try
        {
            if (hasDraft)
            {
                if (restoreIfHidden) _trayIcon?.Restore();
                if (!await ConfirmDiscardAsync("Exit Desktop?", "Unsaved changes will be lost when Desktop exits.")) return;
            }

            NavSidebar.IsEnabled = false;
            await _viewModel.PrepareForExitAsync();
            _allowClose = true;
            Close();
        }
        finally
        {
            if (!_allowClose) NavSidebar.IsEnabled = true;
            _closePromptOpen = false;
        }
    }

    private async Task<bool> OnConfirmUpdateExitAsync()
    {
        if (_navigating || _closePromptOpen || _viewModel.IsBusy) return false;
        _closePromptOpen = true;
        try
        {
            var message = HasAnyDraft()
                ? "Installing closes Desktop and discards unsaved changes. Core started by this Desktop will be stopped first. Attached instances will keep running."
                : "Installing closes Desktop. Core started by this Desktop will be stopped first. Attached instances will keep running.";
            if (!await ConfirmDiscardAsync("Install Desktop update?", message)) return false;
            if (_viewModel.IsManagedProcess)
            {
                await _viewModel.StopCoreCommand.ExecuteAsync(null);
                if (_viewModel.IsManagedProcess) return false;
            }
            return true;
        }
        finally
        {
            _closePromptOpen = false;
        }
    }

    private void OnUpdateExitRequested()
    {
        _allowClose = true;
        Close();
    }

    private async void OnClosed(object? sender, EventArgs args)
    {
        _settingsViewModel.SettingsApplied -= OnSettingsApplied;
        _settingsViewModel.GlassAppearanceChanged -= OnGlassAppearanceChanged;
        _sectionsViewModel.DraftChanged -= UpdateHeaderDraftIndicator;
        _sectionsViewModel.ConfigurationSaved -= OnConfigurationSaved;
        _sectionsViewModel.PropertyChanged -= OnSectionsPropertyChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        PropertyChanged -= OnWindowPropertyChanged;
        _desktopUpdates.ConfirmExitRequested -= OnConfirmUpdateExitAsync;
        _desktopUpdates.ExitRequested -= OnUpdateExitRequested;
        if (_activityFlyout is not null) _activityFlyout.Opening -= OnActivityFlyoutOpening;
        KeyDown -= OnWindowKeyDown;
        Closing -= OnWindowClosing;

        foreach (var page in _pages.Values)
        {
            if (page is DashboardPage dashboard) dashboard.NavigationRequested -= OnPageNavigationRequested;
        }
        _pages.Clear();

        if (_trayIcon is not null)
        {
            _trayIcon.ExitRequested -= OnTrayExitRequested;
            _trayIcon.Dispose();
        }

        try
        {
            await _viewModel.DisposeAsync();
            _logsViewModel.Dispose();
            await _logService.DisposeAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine($"Desktop shutdown cleanup failed: {exception.Message}");
        }
    }
}
