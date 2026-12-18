using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly DesktopSettingsStore _settingsStore;
    private readonly MainViewModel _mainViewModel;
    private int _savedCorePort = DesktopSettings.DefaultCorePort;
    private string _savedEndpoint = string.Empty;
    private string _savedCliExecutablePath = string.Empty;
    private string _savedCliArguments = DesktopSettings.DefaultCliArguments;
    private bool _savedStartCoreOnLaunch;
    private bool _savedMinimizeToTrayOnClose;
    private string _savedLanguage = "system";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FixedHttpUrl))]
    [NotifyPropertyChangedFor(nameof(FixedWebSocketUrl))]
    private string portText = DesktopSettings.DefaultCorePort.ToString();

    [ObservableProperty]
    private string endpoint = "http://127.0.0.1:17880/";

    [ObservableProperty]
    private string cliExecutablePath = DesktopPaths.BundledCoreHostPath;

    [ObservableProperty]
    private string cliArguments = DesktopSettings.DefaultCliArguments;

    [ObservableProperty]
    private bool startCoreOnLaunch;

    [ObservableProperty]
    private bool minimizeToTrayOnClose;

    [ObservableProperty]
    private string language = "system";

    [ObservableProperty]
    private string tokenInput = string.Empty;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool isSaving;

    [ObservableProperty]
    private bool hasLoaded;

    public string ConfigDirectory => CorePaths.GetDefaultConfigDirectory();
    public MainViewModel Main => _mainViewModel;
    public bool CanChangeCoreToken => _mainViewModel.IsConnected;

    public string FixedHttpUrl => CoreEndpoint.TryParsePort(PortText, out var p)
        ? CoreEndpoint.FixedLocal(p).AbsoluteUri
        : _mainViewModel.FixedEndpointUrl;

    public string FixedWebSocketUrl => CoreEndpoint.TryParsePort(PortText, out var p)
        ? CoreEndpoint.BuildWebSocketUri(CoreEndpoint.FixedLocal(p)).AbsoluteUri
        : _mainViewModel.FixedWebSocketUrl;

    public bool IsDirty => HasLoaded
        && (!string.Equals(PortText.Trim(), _savedCorePort.ToString(), StringComparison.Ordinal)
            || !string.Equals(Endpoint, _savedEndpoint, StringComparison.Ordinal)
            || !string.Equals(CliExecutablePath, _savedCliExecutablePath, StringComparison.Ordinal)
            || !string.Equals(CliArguments, _savedCliArguments, StringComparison.Ordinal)
            || StartCoreOnLaunch != _savedStartCoreOnLaunch
            || MinimizeToTrayOnClose != _savedMinimizeToTrayOnClose
            || !string.Equals(Language, _savedLanguage, StringComparison.Ordinal));

    public event Action<DesktopSettings>? SettingsApplied;

    public SettingsViewModel(DesktopSettingsStore settingsStore, MainViewModel mainViewModel)
    {
        _settingsStore = settingsStore;
        _mainViewModel = mainViewModel;
        _mainViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsConnected) or nameof(MainViewModel.Status))
                OnPropertyChanged(nameof(CanChangeCoreToken));
        };
    }

    partial void OnPortTextChanged(string value)
    {
        if (CoreEndpoint.TryParsePort(value, out var p))
            Endpoint = CoreEndpoint.FixedLocal(p).AbsoluteUri;
        OnPropertyChanged(nameof(IsDirty));
    }

    partial void OnEndpointChanged(string value) => OnPropertyChanged(nameof(IsDirty));

    partial void OnCliExecutablePathChanged(string value) => OnPropertyChanged(nameof(IsDirty));

    partial void OnCliArgumentsChanged(string value) => OnPropertyChanged(nameof(IsDirty));

    partial void OnStartCoreOnLaunchChanged(bool value) => OnPropertyChanged(nameof(IsDirty));

    partial void OnMinimizeToTrayOnCloseChanged(bool value) => OnPropertyChanged(nameof(IsDirty));

    partial void OnLanguageChanged(string value)
    {
        LocalizationService.Current.SetPreference(value);
        OnPropertyChanged(nameof(IsDirty));
    }

    partial void OnHasLoadedChanged(bool value) => OnPropertyChanged(nameof(IsDirty));

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsDirty)
        {
            StatusMessage = "Unsaved preferences are open. Save them or explicitly discard them before reloading.";
            return;
        }

        await LoadCoreAsync(cancellationToken);
    }

    public async Task ReloadDiscardAsync(CancellationToken cancellationToken = default)
    {
        await LoadCoreAsync(cancellationToken);
    }

    private async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var settings = await _settingsStore.LoadAsync(cancellationToken);
            ApplySavedSettings(settings);
            StatusMessage = "Credentials are never written to Desktop settings.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsSaving = true;
        try
        {
            var settings = CreateSettings();
            await _settingsStore.SaveAsync(settings);
            ApplySavedSettings(settings);
            StatusMessage = "Desktop preferences saved.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
        finally
        {
            IsSaving = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplyPortAndReconnectAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        IsSaving = true;
        try
        {
            if (!CoreEndpoint.TryParsePort(PortText, out var parsedPort))
                throw new ArgumentException("Port must be a number between 1 and 65535.");
            var settings = CreateSettings() with
            {
                CorePort = parsedPort,
                CoreEndpoint = CoreEndpoint.FixedLocal(parsedPort).AbsoluteUri
            };
            await _settingsStore.SaveAsync(settings);
            ApplySavedSettings(settings);
            await _mainViewModel.ApplyPortAsync(parsedPort);
            StatusMessage = $"Connected to Core on port {parsedPort}.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
        finally
        {
            IsSaving = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsSaving = true;
        try
        {
            var settings = CreateSettings();
            await _settingsStore.SaveAsync(settings);
            ApplySavedSettings(settings);

            if (string.IsNullOrWhiteSpace(TokenInput))
                await _mainViewModel.ConnectLocalAsync(settings.CoreEndpoint);
            else
                await _mainViewModel.ConnectAsync(settings.CoreEndpoint, TokenInput);
            TokenInput = string.Empty;
            StatusMessage = "Connected. The token is held in memory for this session only.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
        finally
        {
            IsSaving = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenConfigDirectory()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = ConfigDirectory,
                UseShellExecute = true
            });
            StatusMessage = "Opened the Core configuration directory.";
        }
        catch (Exception exception)
        {
            StatusMessage = exception.Message;
        }
    }

    private DesktopSettings CreateSettings()
    {
        if (!CoreEndpoint.TryParsePort(PortText, out var parsedPort))
            throw new ArgumentException("Port must be a number between 1 and 65535.");

        if (string.IsNullOrWhiteSpace(CliExecutablePath))
        {
            throw new ArgumentException("The Core host executable path is required.");
        }

        if (CliArguments.Length > 2048 || CliArguments.Contains('\0'))
        {
            throw new ArgumentException("Core host arguments must be 2048 characters or fewer and cannot contain NUL.");
        }

        return new DesktopSettings
        {
            CorePort = parsedPort,
            CoreEndpoint = CoreEndpoint.Normalize(Endpoint),
            CliExecutablePath = Path.GetFullPath(CliExecutablePath.Trim()),
            CliArguments = string.IsNullOrWhiteSpace(CliArguments)
                ? DesktopSettings.DefaultCliArguments
                : CliArguments.Trim(),
            StartCoreOnLaunch = StartCoreOnLaunch,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            Language = LocalizationService.NormalizePreference(Language)
        };
    }

    private void ApplySavedSettings(DesktopSettings settings)
    {
        var effectivePort = settings.EffectivePort(CoreEndpoint.LaunchPortOverride);
        PortText = effectivePort.ToString();
        Endpoint = settings.CoreEndpoint;
        CliExecutablePath = settings.CliExecutablePath;
        CliArguments = settings.CliArguments;
        StartCoreOnLaunch = settings.StartCoreOnLaunch;
        MinimizeToTrayOnClose = settings.MinimizeToTrayOnClose;
        Language = LocalizationService.NormalizePreference(settings.Language);
        LocalizationService.Current.SetPreference(Language);
        _savedCorePort = effectivePort;
        _savedEndpoint = Endpoint;
        _savedCliExecutablePath = CliExecutablePath;
        _savedCliArguments = CliArguments;
        _savedStartCoreOnLaunch = StartCoreOnLaunch;
        _savedMinimizeToTrayOnClose = MinimizeToTrayOnClose;
        _savedLanguage = Language;
        HasLoaded = true;
        OnPropertyChanged(nameof(IsDirty));
        SettingsApplied?.Invoke(settings);
    }
}
