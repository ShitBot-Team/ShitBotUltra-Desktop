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
    private readonly CoreApiClient _apiClient;
    private DesktopSettings _savedSettings = new();
    private int _savedCorePort = DesktopSettings.DefaultCorePort;
    private string _savedEndpoint = string.Empty;
    private string _savedCliExecutablePath = string.Empty;
    private string _savedCliArguments = DesktopSettings.DefaultCliArguments;
    private bool _savedStartCoreOnLaunch;
    private bool _savedMinimizeToTrayOnClose;
    private string _savedLanguage = "system";
    private double _savedGlassBlurRadius = DesktopSettings.DefaultGlassBlurRadius;
    private double _savedGlassSurfaceOpacity = DesktopSettings.DefaultGlassSurfaceOpacity;
    private string _networkEtag = string.Empty;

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
    [NotifyPropertyChangedFor(nameof(GlassBlurRadiusText))]
    private double glassBlurRadius = DesktopSettings.DefaultGlassBlurRadius;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GlassSurfaceOpacityText))]
    private double glassSurfaceOpacity = DesktopSettings.DefaultGlassSurfaceOpacity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRemoteNetworkMode))]
    [NotifyPropertyChangedFor(nameof(IsLanMode))]
    [NotifyPropertyChangedFor(nameof(IsPublicMode))]
    private string networkMode = "loopback";

    [ObservableProperty]
    private string networkListen = "127.0.0.1:17880";

    [ObservableProperty]
    private string allowedHostsText = string.Empty;

    [ObservableProperty]
    private bool allowInsecureRemote;

    [ObservableProperty]
    private bool networkTlsConfigured;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsCustomAdminTokenForRemote))]
    private bool networkHasCustomAdminToken;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNetworkWarning))]
    private bool networkRestartRequired;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNetworkWarning))]
    private string networkAccessWarning = string.Empty;

    [ObservableProperty]
    private string networkAccessStatus = "Connect to Core to manage network access.";

    [ObservableProperty]
    private bool hasNetworkAccessLoaded;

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
    public bool CanManageNetworkAccess => _mainViewModel.IsConnected;
    public bool IsRemoteNetworkMode => NetworkMode is "lan" or "public";
    public bool IsLanMode => NetworkMode == "lan";
    public bool IsPublicMode => NetworkMode == "public";
    public bool HasNetworkWarning => !string.IsNullOrWhiteSpace(NetworkAccessWarning) || NetworkRestartRequired;
    public bool NeedsCustomAdminTokenForRemote => _mainViewModel.IsConnected
        && (_mainViewModel.Status?.DefaultAdminToken == true
            || _mainViewModel.Status?.HasCustomAdminToken != true
            || (HasNetworkAccessLoaded && !NetworkHasCustomAdminToken));
    public string GlassBlurRadiusText => $"{Math.Round(GlassBlurRadius):0} px";
    public string GlassSurfaceOpacityText => $"{Math.Round(GlassSurfaceOpacity * 100d):0}%";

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
            || !string.Equals(Language, _savedLanguage, StringComparison.Ordinal)
            || Math.Abs(GlassBlurRadius - _savedGlassBlurRadius) > 0.05
            || Math.Abs(GlassSurfaceOpacity - _savedGlassSurfaceOpacity) > 0.005);

    public event Action<DesktopSettings>? SettingsApplied;
    public event Action<double, double>? GlassAppearanceChanged;

    public SettingsViewModel(DesktopSettingsStore settingsStore, MainViewModel mainViewModel, CoreApiClient apiClient)
    {
        _settingsStore = settingsStore;
        _mainViewModel = mainViewModel;
        _apiClient = apiClient;
        _mainViewModel.PropertyChanged += async (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsConnected) or nameof(MainViewModel.Status))
            {
                OnPropertyChanged(nameof(CanChangeCoreToken));
                OnPropertyChanged(nameof(CanManageNetworkAccess));
                OnPropertyChanged(nameof(NeedsCustomAdminTokenForRemote));
                if (args.PropertyName == nameof(MainViewModel.IsConnected))
                {
                    if (_mainViewModel.IsConnected)
                        await RefreshNetworkAccessSilentAsync();
                    else
                        ResetNetworkAccessState();
                }
            }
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

    partial void OnGlassBlurRadiusChanged(double value)
    {
        OnPropertyChanged(nameof(IsDirty));
        GlassAppearanceChanged?.Invoke(value, GlassSurfaceOpacity);
    }

    partial void OnGlassSurfaceOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(IsDirty));
        GlassAppearanceChanged?.Invoke(GlassBlurRadius, value);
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
            var latest = await _settingsStore.LoadAsync();
            var settings = CreateSettings(latest);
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
            var latest = await _settingsStore.LoadAsync();
            var settings = CreateSettings(latest) with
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
            var latest = await _settingsStore.LoadAsync();
            var settings = CreateSettings(latest);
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

    [RelayCommand]
    private void ResetGlassDefaults()
    {
        GlassBlurRadius = DesktopSettings.DefaultGlassBlurRadius;
        GlassSurfaceOpacity = DesktopSettings.DefaultGlassSurfaceOpacity;
        StatusMessage = "Restored default frosted glass blur and opacity. Save preferences to keep.";
    }

    public async Task SetSidebarCollapsedAsync(bool collapsed, CancellationToken cancellationToken = default)
    {
        var latest = await _settingsStore.LoadAsync(cancellationToken);
        if (latest.SidebarCollapsed == collapsed) return;
        var updated = latest with { SidebarCollapsed = collapsed };
        await _settingsStore.SaveAsync(updated, cancellationToken);
        _savedSettings = updated;
    }

    public async Task RecordLastSeenAppVersionAsync(string version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(version)) return;
        var latest = await _settingsStore.LoadAsync(cancellationToken);
        if (string.Equals(latest.LastSeenAppVersion, version, StringComparison.Ordinal)) return;
        var updated = latest with { LastSeenAppVersion = version };
        await _settingsStore.SaveAsync(updated, cancellationToken);
        _savedSettings = updated;
    }

    public async Task SetQuickStartDismissedAsync(bool dismissed, CancellationToken cancellationToken = default)
    {
        var latest = await _settingsStore.LoadAsync(cancellationToken);
        if (latest.QuickStartDismissed == dismissed) return;
        var updated = latest with { QuickStartDismissed = dismissed };
        await _settingsStore.SaveAsync(updated, cancellationToken);
        _savedSettings = updated;
    }

    public async Task<bool> CheckHasCustomAdminTokenAsync(CancellationToken cancellationToken = default)
    {
        if (_mainViewModel.IsConnected && _mainViewModel.Status is { } status)
        {
            if (status.DefaultAdminToken || !status.HasCustomAdminToken)
                return false;
            if (HasNetworkAccessLoaded && !NetworkHasCustomAdminToken)
                return false;
            return true;
        }

        try
        {
            var localToken = await CoreCredentialReader.TryReadAdminTokenAsync(ConfigDirectory, cancellationToken);
            return !string.IsNullOrWhiteSpace(localToken)
                && !string.Equals(localToken, "admin123", StringComparison.Ordinal);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    public void MarkCustomTokenConfigured()
    {
        NetworkHasCustomAdminToken = true;
        OnPropertyChanged(nameof(NeedsCustomAdminTokenForRemote));
    }

    public void ApplyNetworkModeSelection(string mode)
    {
        var normalized = mode?.Trim().ToLowerInvariant() switch
        {
            "lan" => "lan",
            "public" => "public",
            _ => "loopback"
        };
        NetworkMode = normalized;
        var port = ExtractPortOrDefault(NetworkListen, _mainViewModel.ActivePort);
        if (normalized == "loopback")
        {
            if (!IsLoopbackListenText(NetworkListen))
                NetworkListen = $"127.0.0.1:{port}";
            AllowInsecureRemote = false;
            NetworkAccessWarning = NetworkRestartRequired
                ? "Network listener configuration has pending changes. Restart Core to activate the new bind address."
                : string.Empty;
        }
        else
        {
            if (IsLoopbackListenText(NetworkListen))
                NetworkListen = $"0.0.0.0:{port}";
            if (normalized == "lan" && !NetworkTlsConfigured)
                AllowInsecureRemote = true;
        }
    }

    public void RevertNetworkModeToLoopback(string warningMessage)
    {
        NetworkMode = "loopback";
        var port = ExtractPortOrDefault(NetworkListen, _mainViewModel.ActivePort);
        if (!IsLoopbackListenText(NetworkListen))
            NetworkListen = $"127.0.0.1:{port}";
        AllowInsecureRemote = false;
        NetworkAccessWarning = warningMessage;
        StatusMessage = warningMessage;
    }

    [RelayCommand]
    public async Task RefreshNetworkAccessAsync()
    {
        if (!_mainViewModel.IsConnected)
        {
            ResetNetworkAccessState();
            return;
        }
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await RefreshNetworkAccessCoreAsync();
        }
        catch (Exception exception)
        {
            NetworkAccessStatus = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshNetworkAccessSilentAsync()
    {
        try
        {
            if (_mainViewModel.IsConnected)
                await RefreshNetworkAccessCoreAsync();
        }
        catch (Exception)
        {
        }
    }

    private async Task RefreshNetworkAccessCoreAsync()
    {
        var snapshot = await _apiClient.GetNetworkAccessAsync();
        ApplyNetworkAccessSnapshot(snapshot);
    }

    public async Task ApplyNetworkAccessAsync()
    {
        if (!_mainViewModel.IsConnected)
            throw new InvalidOperationException("Connect to Core before changing network access.");
        if (IsBusy) return;

        IsBusy = true;
        IsSaving = true;
        try
        {
            var mode = NetworkMode is "lan" or "public" ? NetworkMode : "loopback";
            if (mode != "loopback" && !await CheckHasCustomAdminTokenAsync())
                throw new InvalidOperationException("Opening LAN or Public access requires setting a custom non-default Admin Token first.");

            var hosts = ParseAllowedHosts(AllowedHostsText);
            if (mode == "public" && hosts.Length == 0)
                throw new InvalidOperationException("Public access requires at least one allowed_hosts entry (e.g. your public IP:port or domain:port).");

            var listen = string.IsNullOrWhiteSpace(NetworkListen) ? null : NetworkListen.Trim();
            var request = new NetworkAccessUpdateRequest
            {
                Mode = mode,
                Listen = listen,
                AllowedHosts = hosts,
                AllowInsecureRemote = AllowInsecureRemote
            };

            var snapshot = await _apiClient.UpdateNetworkAccessAsync(
                request,
                string.IsNullOrWhiteSpace(_networkEtag) ? null : _networkEtag);
            ApplyNetworkAccessSnapshot(snapshot);
            await _mainViewModel.RefreshCommand.ExecuteAsync(null);
            StatusMessage = snapshot.State.RestartRequired
                ? "Network access configuration saved. Restart Core to bind the new listener address."
                : "Network access configuration saved.";
        }
        catch (Exception exception)
        {
            NetworkAccessWarning = exception.Message;
            StatusMessage = exception.Message;
            throw;
        }
        finally
        {
            IsSaving = false;
            IsBusy = false;
        }
    }

    private void ApplyNetworkAccessSnapshot(NetworkAccessSnapshot snapshot)
    {
        _networkEtag = snapshot.ETag;
        var state = snapshot.State;
        NetworkMode = state.Mode is "lan" or "public" ? state.Mode : "loopback";
        NetworkListen = string.IsNullOrWhiteSpace(state.Listen) ? $"127.0.0.1:{_mainViewModel.ActivePort}" : state.Listen;
        AllowedHostsText = state.AllowedHosts is { Length: > 0 } ? string.Join(", ", state.AllowedHosts) : string.Empty;
        AllowInsecureRemote = state.AllowInsecureRemote;
        NetworkTlsConfigured = state.TlsConfigured;
        NetworkHasCustomAdminToken = state.HasCustomAdminToken;
        NetworkRestartRequired = state.RestartRequired;
        HasNetworkAccessLoaded = true;
        NetworkAccessWarning = state.RestartRequired
            ? "Network listener configuration has pending changes. Restart Core to activate the new bind address."
            : string.Empty;

        var zh = LocalizationService.Current.IsChinese;
        var modeLabel = NetworkMode switch
        {
            "lan" => zh ? "局域网开放 (LAN)" : "LAN (0.0.0.0)",
            "public" => zh ? "公网开放 (Public)" : "Public (0.0.0.0)",
            _ => zh ? "仅本机 (Localhost)" : "Only Localhost (127.0.0.1)"
        };
        var tokenLabel = state.HasCustomAdminToken
            ? (zh ? "自定义管理员口令已启用" : "Custom admin token active")
            : (zh ? "当前使用默认/空口令" : "Default admin token in use");
        NetworkAccessStatus = zh
            ? $"当前模式：{modeLabel} · 监听：{NetworkListen} · {tokenLabel}"
            : $"Current mode: {modeLabel} · Listen: {NetworkListen} · {tokenLabel}";
        OnPropertyChanged(nameof(NeedsCustomAdminTokenForRemote));
    }

    private void ResetNetworkAccessState()
    {
        _networkEtag = string.Empty;
        HasNetworkAccessLoaded = false;
        NetworkHasCustomAdminToken = false;
        NetworkRestartRequired = false;
        NetworkAccessWarning = string.Empty;
        NetworkAccessStatus = "Connect to Core to manage network access.";
        OnPropertyChanged(nameof(NeedsCustomAdminTokenForRemote));
    }

    private static string[] ParseAllowedHosts(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return text
            .Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static int ExtractPortOrDefault(string? listen, int fallbackPort)
    {
        if (!string.IsNullOrWhiteSpace(listen))
        {
            var idx = listen.LastIndexOf(':');
            if (idx >= 0 && CoreEndpoint.TryParsePort(listen[(idx + 1)..], out var parsed))
                return parsed;
        }
        return fallbackPort is >= 1 and <= 65535 ? fallbackPort : DesktopSettings.DefaultCorePort;
    }

    private static bool IsLoopbackListenText(string? listen)
    {
        if (string.IsNullOrWhiteSpace(listen)) return true;
        var idx = listen.LastIndexOf(':');
        var host = (idx > 0 ? listen[..idx] : listen).Trim().Trim('[', ']');
        return host.Equals("127.0.0.1", StringComparison.Ordinal)
            || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("::1", StringComparison.Ordinal);
    }

    private DesktopSettings CreateSettings(DesktopSettings baseSettings)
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

        return (baseSettings with
        {
            CorePort = parsedPort,
            CoreEndpoint = CoreEndpoint.Normalize(Endpoint),
            CliExecutablePath = Path.GetFullPath(CliExecutablePath.Trim()),
            CliArguments = string.IsNullOrWhiteSpace(CliArguments)
                ? DesktopSettings.DefaultCliArguments
                : CliArguments.Trim(),
            StartCoreOnLaunch = StartCoreOnLaunch,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            Language = LocalizationService.NormalizePreference(Language),
            GlassBlurRadius = GlassBlurRadius,
            GlassSurfaceOpacity = GlassSurfaceOpacity
        }).NormalizeAppearance();
    }

    private void ApplySavedSettings(DesktopSettings settings)
    {
        var normalized = settings.NormalizeAppearance();
        _savedSettings = normalized;
        var effectivePort = normalized.EffectivePort(CoreEndpoint.LaunchPortOverride);
        PortText = effectivePort.ToString();
        Endpoint = normalized.CoreEndpoint;
        CliExecutablePath = normalized.CliExecutablePath;
        CliArguments = normalized.CliArguments;
        StartCoreOnLaunch = normalized.StartCoreOnLaunch;
        MinimizeToTrayOnClose = normalized.MinimizeToTrayOnClose;
        Language = LocalizationService.NormalizePreference(normalized.Language);
        LocalizationService.Current.SetPreference(Language);
        GlassBlurRadius = normalized.GlassBlurRadius;
        GlassSurfaceOpacity = normalized.GlassSurfaceOpacity;
        _savedCorePort = effectivePort;
        _savedEndpoint = Endpoint;
        _savedCliExecutablePath = CliExecutablePath;
        _savedCliArguments = CliArguments;
        _savedStartCoreOnLaunch = StartCoreOnLaunch;
        _savedMinimizeToTrayOnClose = MinimizeToTrayOnClose;
        _savedLanguage = Language;
        _savedGlassBlurRadius = GlassBlurRadius;
        _savedGlassSurfaceOpacity = GlassSurfaceOpacity;
        HasLoaded = true;
        OnPropertyChanged(nameof(IsDirty));
        SettingsApplied?.Invoke(normalized);
        GlassAppearanceChanged?.Invoke(GlassBlurRadius, GlassSurfaceOpacity);
    }
}
