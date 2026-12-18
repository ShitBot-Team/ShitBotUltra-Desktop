using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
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
    private readonly IServiceProvider _services;
    private readonly MainViewModel _viewModel;
    private readonly SettingsViewModel _settingsViewModel;
    private readonly LogsViewModel _logsViewModel;
    private readonly CoreLogService _logService;
    private readonly DesktopUpdateService _desktopUpdates;
    private readonly Dictionary<string, UserControl> _pages = new(StringComparer.Ordinal);
    private readonly List<Button> _navButtons = [];
    private TrayIconService? _trayIcon;
    private string _currentPageId = "overview";
    private bool _selecting;
    private bool _navigating;
    private bool _initialized;
    private bool _allowClose;
    private bool _closePromptOpen;

    public LocalizationService I18n => LocalizationService.Current;
    public MainViewModel ViewModel => _viewModel;

    public MainWindow(IServiceProvider services)
    {
        _services = services;
        _viewModel = services.GetRequiredService<MainViewModel>();
        _settingsViewModel = services.GetRequiredService<SettingsViewModel>();
        _logsViewModel = services.GetRequiredService<LogsViewModel>();
        _logService = services.GetRequiredService<CoreLogService>();
        _desktopUpdates = services.GetRequiredService<DesktopUpdateService>();
        DataContext = _viewModel;

        InitializeComponent();

        var windowIconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(windowIconPath)) Icon = new WindowIcon(windowIconPath);

        var logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.png");
        if (File.Exists(logoPath)) BrandLogoImage.Source = new Bitmap(logoPath);

        _navButtons.AddRange(PrimaryNavStack.Children.OfType<Button>());
        _navButtons.AddRange(FooterNavStack.Children.OfType<Button>());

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
        I18n.LanguageChanged += OnLanguageChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _desktopUpdates.ConfirmExitRequested += OnConfirmUpdateExitAsync;
        _desktopUpdates.ExitRequested += OnUpdateExitRequested;

        ShowPage("overview");
        SelectNavigation("overview");
        UpdateConnectionText();
        UpdateThemeLabel();

        Opened += OnOpened;
        Closing += OnWindowClosing;
        Closed += OnClosed;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        await _settingsViewModel.LoadAsync();
        await _viewModel.InitializeAsync();
    }

    private async void OnNavButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_selecting || sender is not Button { Tag: string pageId }) return;
        await NavigateAsync(pageId);
    }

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
            if (HasDraft() && !await ConfirmDiscardAsync("Leave this page?", "This page has unsaved changes. Leave it and keep the draft in this Desktop session?"))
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
                "connections" => _services.GetRequiredService<ConnectionsPage>(),
                "groups" => _services.GetRequiredService<GroupsPage>(),
                "players" => _services.GetRequiredService<PlayersPage>(),
                "bindings" => _services.GetRequiredService<BindingsPage>(),
                "actions" => _services.GetRequiredService<ActionsPage>(),
                "sections" => _services.GetRequiredService<SectionsPage>(),
                "tasks" => _services.GetRequiredService<TasksPage>(),
                "imports" => _services.GetRequiredService<ImportsPage>(),
                "templates" => _services.GetRequiredService<TemplatesPage>(),
                "plugins" => _services.GetRequiredService<PluginsPage>(),
                "events" => _services.GetRequiredService<EventsPage>(),
                "logs" => _services.GetRequiredService<LogsPage>(),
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
        UpdateThemeLabel();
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

    private void UpdateHeading()
    {
        var (title, group) = _currentPageId switch
        {
            "connections" => ("Connections", "Workspace"),
            "groups" => ("Server groups", "Workspace"),
            "players" => ("Players", "Players and data"),
            "bindings" => ("Bindings and whitelist", "Players and data"),
            "imports" => ("Whitelist import", "Players and data"),
            "sections" => ("Connection and routing setup", "Configuration and automation"),
            "tasks" => ("Tasks", "Configuration and automation"),
            "actions" => ("Remote actions", "Configuration and automation"),
            "templates" => ("Templates", "Configuration and automation"),
            "plugins" => ("Plugins", "Configuration and automation"),
            "events" => ("Events", "Core settings"),
            "logs" => ("Activity logs", "Core settings"),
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
        ThemeToggleText.Text = I18n.Text(isDark ? "Light theme" : "Dark theme");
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
        I18n.LanguageChanged -= OnLanguageChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _desktopUpdates.ConfirmExitRequested -= OnConfirmUpdateExitAsync;
        _desktopUpdates.ExitRequested -= OnUpdateExitRequested;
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
