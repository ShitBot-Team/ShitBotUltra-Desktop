using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly CoreApiClient _apiClient;
    private readonly DesktopSettingsStore _settingsStore;
    private readonly CoreProcessManager _processManager;
    private readonly CoreEventStreamService _eventStream;
    private readonly IUiDispatcher _dispatcher;
    private readonly CoreLogService _logService;
    private readonly CancellationTokenSource _lifetime = new();
    private Task? _activeOperation;
    private Task? _eventRefresh;
    private Task? _reconnectLoop;
    private bool _refreshRequested;
    private bool _initialized;
    private bool _exiting;
    private bool _disposed;
    private bool _allowAutoReconnect;
    private int _consecutiveTelemetryFailures;
    private DesktopSettings _settings = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    [NotifyPropertyChangedFor(nameof(CoreStateText))]
    [NotifyPropertyChangedFor(nameof(UptimeText))]
    [NotifyPropertyChangedFor(nameof(ManagementUrlText))]
    [NotifyPropertyChangedFor(nameof(FixedWebSocketUrl))]
    [NotifyPropertyChangedFor(nameof(HeaderBadgeText))]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    [NotifyPropertyChangedFor(nameof(IsDisconnected))]
    [NotifyPropertyChangedFor(nameof(IsOfflineIndicator))]
    [NotifyPropertyChangedFor(nameof(CanToggleWebUi))]
    [NotifyPropertyChangedFor(nameof(CanOpenWebUi))]
    [NotifyPropertyChangedFor(nameof(NeedsPublicTokenChange))]
    [NotifyPropertyChangedFor(nameof(HostMetrics))]
    [NotifyPropertyChangedFor(nameof(HasHostMetrics))]
    [NotifyPropertyChangedFor(nameof(HostCpuText))]
    [NotifyPropertyChangedFor(nameof(HostMemoryText))]
    [NotifyPropertyChangedFor(nameof(HostHeapText))]
    [NotifyPropertyChangedFor(nameof(HostGoroutinesText))]
    [NotifyPropertyChangedFor(nameof(HostPlatformText))]
    [NotifyPropertyChangedFor(nameof(HostDatabaseText))]
    [NotifyPropertyChangedFor(nameof(ConnectionModeText))]
    [NotifyPropertyChangedFor(nameof(NodeSummary))]
    [NotifyPropertyChangedFor(nameof(AdapterSummary))]
    [NotifyPropertyChangedFor(nameof(ServerMetricValue))]
    [NotifyPropertyChangedFor(nameof(AdapterMetricValue))]
    [NotifyPropertyChangedFor(nameof(NodeConnectedCountText))]
    [NotifyPropertyChangedFor(nameof(NodeTotalSubText))]
    [NotifyPropertyChangedFor(nameof(AdapterConnectedCountText))]
    [NotifyPropertyChangedFor(nameof(AdapterTotalSubText))]
    [NotifyPropertyChangedFor(nameof(PlayerGaugeSweep))]
    [NotifyPropertyChangedFor(nameof(NodeGaugeSweep))]
    [NotifyPropertyChangedFor(nameof(AdapterGaugeSweep))]
    private CoreStatus? status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayerSummary))]
    [NotifyPropertyChangedFor(nameof(OnlinePlayerCountText))]
    [NotifyPropertyChangedFor(nameof(OnlinePlayerTotalText))]
    [NotifyPropertyChangedFor(nameof(PlayerMetricDetail))]
    [NotifyPropertyChangedFor(nameof(BoundPlayerCountText))]
    [NotifyPropertyChangedFor(nameof(BoundTotalSubText))]
    [NotifyPropertyChangedFor(nameof(BoundMetricDetail))]
    [NotifyPropertyChangedFor(nameof(NodeSummary))]
    [NotifyPropertyChangedFor(nameof(AdapterSummary))]
    [NotifyPropertyChangedFor(nameof(ServerMetricValue))]
    [NotifyPropertyChangedFor(nameof(ServerMetricDetail))]
    [NotifyPropertyChangedFor(nameof(AdapterMetricValue))]
    [NotifyPropertyChangedFor(nameof(AdapterMetricDetail))]
    [NotifyPropertyChangedFor(nameof(NodeConnectedCountText))]
    [NotifyPropertyChangedFor(nameof(NodeTotalSubText))]
    [NotifyPropertyChangedFor(nameof(AdapterConnectedCountText))]
    [NotifyPropertyChangedFor(nameof(AdapterTotalSubText))]
    [NotifyPropertyChangedFor(nameof(RoutesAndCommandsSummary))]
    [NotifyPropertyChangedFor(nameof(HostMetrics))]
    [NotifyPropertyChangedFor(nameof(HasHostMetrics))]
    [NotifyPropertyChangedFor(nameof(HostCpuText))]
    [NotifyPropertyChangedFor(nameof(HostMemoryText))]
    [NotifyPropertyChangedFor(nameof(HostHeapText))]
    [NotifyPropertyChangedFor(nameof(HostGoroutinesText))]
    [NotifyPropertyChangedFor(nameof(HostPlatformText))]
    [NotifyPropertyChangedFor(nameof(HostDatabaseText))]
    [NotifyPropertyChangedFor(nameof(PlayerGaugeSweep))]
    [NotifyPropertyChangedFor(nameof(NodeGaugeSweep))]
    [NotifyPropertyChangedFor(nameof(AdapterGaugeSweep))]
    private DashboardSnapshot? dashboard;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderBadgeText))]
    private string connectionState = "Not connected";

    [ObservableProperty] private string errorMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReconnecting))]
    [NotifyPropertyChangedFor(nameof(IsOfflineIndicator))]
    [NotifyPropertyChangedFor(nameof(HeaderBadgeText))]
    private string eventStreamState = "Disconnected";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionModeText))]
    private bool isManagedProcess;

    [ObservableProperty] private bool webUiEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggleWebUi))]
    [NotifyPropertyChangedFor(nameof(CanOpenWebUi))]
    private bool isWebUiBusy;

    [ObservableProperty] private string webUiMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FixedEndpointUrl))]
    [NotifyPropertyChangedFor(nameof(FixedWebSocketUrl))]
    [NotifyPropertyChangedFor(nameof(ActivePortLabel))]
    [NotifyPropertyChangedFor(nameof(HeaderBadgeText))]
    private int activePort = DesktopSettings.DefaultCorePort;

    private CoreConnectionsSnapshot? _lastConnections;
    private CoreHostMetrics? _liveHostMetrics;
    public ObservableCollection<ConnectionRow> ConnectionRows { get; } = [];
    public ObservableCollection<ConnectionRow> NodeRows { get; } = [];
    public ObservableCollection<ConnectionRow> AdapterRows { get; } = [];
    public ObservableCollection<DashboardNetworkRow> NetworkRows { get; } = [];
    public ObservableCollection<NodeTelemetryRow> VisibleServerTelemetryRows { get; } = [];
    public ObservableCollection<string> HiddenTelemetryNodeIds { get; } = [];
    public event Action? ConnectionsUpdated;

    public ConnectionRow? FindLiveNode(string id) =>
        NodeRows.FirstOrDefault(row => string.Equals(row.RawId, id, StringComparison.Ordinal));

    public ConnectionRow? FindLiveAdapter(string id) =>
        AdapterRows.FirstOrDefault(row => string.Equals(row.RawId, id, StringComparison.Ordinal));

    public NodeTelemetryRow? FindNodeTelemetry(string id) =>
        VisibleServerTelemetryRows.FirstOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal));
    public bool IsConnected => Status is not null && _apiClient.IsAuthenticated;
    public bool IsDisconnected => !IsConnected;
    public bool IsReconnecting => !IsConnected && (EventStreamState == "Reconnecting" || ConnectionState == "Reconnecting");
    public bool IsOfflineIndicator => !IsConnected && !IsReconnecting;
    public bool IsNotBusy => !IsBusy;
    public bool NeedsCoreShutdownOnExit => !_disposed && (_processManager.IsManagedProcessRunning || _activeOperation is { IsCompleted: false });
    public bool CanToggleWebUi => IsConnected && !IsWebUiBusy;
    public bool CanOpenWebUi => IsConnected && !IsWebUiBusy;
    public bool NeedsPublicTokenChange => IsConnected && Status?.DefaultAdminToken == true && Status?.PublicListener == true;
    public bool HasNetworks => NetworkRows.Count > 0;
    public bool NoNetworks => NetworkRows.Count == 0;
    public bool HasNodes => NodeRows.Count > 0;
    public bool NoNodes => NodeRows.Count == 0;
    public bool HasAdapters => AdapterRows.Count > 0;
    public bool NoAdapters => AdapterRows.Count == 0;
    public bool HasVisibleServerTelemetry => VisibleServerTelemetryRows.Count > 0;
    public bool NoVisibleServerTelemetry => VisibleServerTelemetryRows.Count == 0;
    public bool HasHiddenTelemetryNodes => HiddenTelemetryNodeIds.Count > 0;
    public bool ShowHostTelemetry => _settings.ShowHostTelemetry;
    public bool ShowServerTelemetry => _settings.ShowServerTelemetry;
    public bool TelemetryAutoRefresh => _settings.TelemetryAutoRefresh;
    public CoreHostMetrics? HostMetrics => _liveHostMetrics ?? Dashboard?.HostMetrics ?? Status?.HostMetrics;
    public bool HasHostMetrics => HostMetrics is not null;
    public string HostCpuText => HostMetrics?.CpuPercent is { } cpu ? $"{cpu:0.#}% ({HostMetrics.NumCpu}C)" : (HostMetrics is not null ? $"— ({HostMetrics.NumCpu}C)" : "—");
    public string HostMemoryText => HostMetrics is not null && HostMetrics.MemoryRssBytes > 0 ? DisplayFormatters.FormatByteSize((long)HostMetrics.MemoryRssBytes) : "—";
    public string HostHeapText => HostMetrics is not null ? $"{DisplayFormatters.FormatByteSize((long)HostMetrics.HeapAllocBytes)} / {DisplayFormatters.FormatByteSize((long)HostMetrics.SysBytes)}" : "—";
    public string HostGoroutinesText => HostMetrics is not null ? HostMetrics.Goroutines.ToString() : "—";
    public string HostPlatformText => HostMetrics is not null ? $"{HostMetrics.Os}/{HostMetrics.Arch}" : "—";
    public string HostDatabaseText => HostMetrics is not null ? HostMetrics.DatabaseDriver.ToUpperInvariant() : "—";
    public bool HasWebUiMessage => !string.IsNullOrWhiteSpace(WebUiMessage);
    public bool HasErrorMessage => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string FixedEndpointUrl => CoreEndpoint.FixedLocal(ActivePort).AbsoluteUri;
    public string FixedWebSocketUrl => CoreEndpoint.BuildWebSocketUri(_apiClient.ConfiguredEndpoint ?? CoreEndpoint.FixedLocal(ActivePort)).AbsoluteUri;
    public string ActivePortLabel => $":{ActivePort}";

    public string HeaderBadgeText
    {
        get
        {
            var i18n = LocalizationService.Current;
            if (IsConnected)
            {
                var port = _apiClient.ConfiguredEndpoint?.Port is > 0 and var p ? p : ActivePort;
                return i18n.IsChinese ? $"Core 在线 · :{port}" : $"Core Online · :{port}";
            }
            if (IsReconnecting)
            {
                return i18n.IsChinese ? $"正在自动重连 · :{ActivePort}" : $"Reconnecting · :{ActivePort}";
            }
            return i18n.Text(ConnectionState);
        }
    }

    public string ConnectionModeText => IsManagedProcess
        ? "Core started by this Desktop session."
        : IsConnected ? "Attached Core. Its process remains under its own host's control."
        : "Local Core connects automatically via fixed port with WebSocket auto-reconnect.";
    public string VersionText => DisplayFormatters.FormatVersion(Status?.Version);
    public string CoreStateText => Status is null ? LocalizationService.Current.Text("Not connected") : DisplayFormatters.ConnectionStateLabel(Status.State);
    public string UptimeText => Status is null ? "—" : DisplayFormatters.FormatUptime(Status.StartedAt);
    public string ManagementUrlText => _apiClient.ConfiguredEndpoint?.AbsoluteUri ?? FixedEndpointUrl;

    public string PlayerSummary => Dashboard is null ? "-" : $"{Dashboard.Counts.Online} online / {Dashboard.Counts.Players} known";
    public string OnlinePlayerCountText => Dashboard is null ? "0" : Dashboard.Counts.Online.ToString();
    public string OnlinePlayerTotalText => Dashboard is null ? "/ 0" : $"/ {Dashboard.Counts.Players}";
    public string PlayerMetricDetail => Dashboard is null
        ? LocalizationService.Current.Text("Live sessions and saved player records")
        : (LocalizationService.Current.IsChinese
            ? $"已知 {Dashboard.Counts.Players} 名玩家 · 未入名单 {Dashboard.Counts.Unlisted}"
            : $"{Dashboard.Counts.Players} known · {Dashboard.Counts.Unlisted} unlisted");

    public string BoundPlayerCountText => Dashboard is null ? "0" : Dashboard.Counts.Bound.ToString();
    public string BoundTotalSubText => Dashboard is null ? "/ 0" : $"/ {Dashboard.Counts.Bound + Dashboard.Counts.WhitelistOnly}";
    public string BoundMetricDetail => Dashboard is null
        ? LocalizationService.Current.Text("Manage access for every game network")
        : (LocalizationService.Current.IsChinese
            ? $"另有 {Dashboard.Counts.WhitelistOnly} 名无账号白名单"
            : $"{Dashboard.Counts.WhitelistOnly} whitelist-only");

    public string ServerMetricValue => Dashboard is null ? $"{Status?.Nodes.Count ?? 0}" : $"{Dashboard.ConnectedNodes} / {Dashboard.Nodes}";
    public string NodeConnectedCountText => Dashboard is null ? $"{Status?.Nodes.Count ?? 0}" : Dashboard.ConnectedNodes.ToString();
    public string NodeTotalSubText => Dashboard is null ? $"/ {Status?.Nodes.Count ?? 0}" : $"/ {Dashboard.Nodes}";
    public string ServerMetricDetail => LocalizationService.Current.Text("Connected nodes in the running configuration");

    public string AdapterMetricValue => Dashboard is null ? $"{Status?.Adapters.Count ?? 0}" : $"{Dashboard.ConnectedAdapters} / {Dashboard.Adapters}";
    public string AdapterConnectedCountText => Dashboard is null ? $"{Status?.Adapters.Count ?? 0}" : Dashboard.ConnectedAdapters.ToString();
    public string AdapterTotalSubText => Dashboard is null ? $"/ {Status?.Adapters.Count ?? 0}" : $"/ {Dashboard.Adapters}";
    public string AdapterMetricDetail => LocalizationService.Current.Text("OneBot, official QQ and registered adapters");

    public double PlayerGaugeSweep => !IsConnected || Dashboard is null
        ? 0
        : Math.Clamp((Dashboard.Counts.Players > 0 ? (double)Dashboard.Counts.Online / Dashboard.Counts.Players : (Dashboard.Counts.Online > 0 ? 1.0 : 0.12)) * 240.0, 18.0, 240.0);

    public double NodeGaugeSweep => !IsConnected || Dashboard is null
        ? 0
        : Math.Clamp((Dashboard.Nodes > 0 ? (double)Dashboard.ConnectedNodes / Dashboard.Nodes : 0.12) * 240.0, 18.0, 240.0);

    public double AdapterGaugeSweep => !IsConnected || Dashboard is null
        ? 0
        : Math.Clamp((Dashboard.Adapters > 0 ? (double)Dashboard.ConnectedAdapters / Dashboard.Adapters : 0.12) * 240.0, 18.0, 240.0);

    public string RoutesAndCommandsSummary => Dashboard is null
        ? "—"
        : (LocalizationService.Current.IsChinese
            ? $"{Dashboard.Routes} 条消息路由 · {Dashboard.Commands} 条群命令"
            : $"{Dashboard.Routes} routes · {Dashboard.Commands} commands");
    public string NodeSummary => Dashboard is null ? $"{Status?.Nodes.Count ?? 0} reported" : $"{Dashboard.ConnectedNodes} connected / {Dashboard.Nodes} configured";
    public string AdapterSummary => Dashboard is null ? $"{Status?.Adapters.Count ?? 0} reported" : $"{Dashboard.ConnectedAdapters} connected / {Dashboard.Adapters} configured";

    public MainViewModel(CoreApiClient apiClient, DesktopSettingsStore settingsStore,
        CoreProcessManager processManager, CoreEventStreamService eventStream,
        IUiDispatcher dispatcher, CoreLogService logService)
    {
        _apiClient = apiClient;
        _settingsStore = settingsStore;
        _processManager = processManager;
        _eventStream = eventStream;
        _dispatcher = dispatcher;
        _logService = logService;
        _eventStream.EventReceived += OnEventReceived;
        _eventStream.TelemetryReceived += OnTelemetryReceived;
        _eventStream.StateChanged += OnEventStreamServiceStateChanged;
        _eventStream.ConnectionDropped += OnEventStreamConnectionDropped;
        _processManager.ManagedProcessExited += OnManagedProcessExited;
        LocalizationService.Current.LanguageChanged += OnLanguageChanged;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized || _disposed) return Task.CompletedTask;
        _initialized = true;
        return RunOperationAsync(async token =>
        {
            _settings = await _settingsStore.LoadAsync(token);
            ActivePort = _settings.EffectivePort(CoreEndpoint.LaunchPortOverride);
            NotifyTelemetrySettingsChanged();
            _logService.Info("Desktop", $"Desktop session initialized (fixed port {ActivePort}).");

            if (_settings.StartCoreOnLaunch || CoreEndpoint.LaunchPortOverride.HasValue)
            {
                _allowAutoReconnect = true;
                try
                {
                    await StartAndConnectAsync(_settings, token);
                }
                catch (Exception) when (!_disposed && !_exiting && _allowAutoReconnect)
                {
                    ScheduleAutoReconnect();
                    throw;
                }
                return;
            }

            var endpoint = ResolveEffectiveEndpoint(_settings);
            if (endpoint.IsLoopback && await _apiClient.ProbeAsync(endpoint, token))
            {
                _allowAutoReconnect = true;
                await ConnectFixedLocalAsync(endpoint, null, token);
            }
            else
            {
                ConnectionState = "Automatic startup is disabled. Reconnect or use advanced connection settings.";
            }
        }, cancellationToken: cancellationToken);
    }

    private Uri ResolveEffectiveEndpoint(DesktopSettings settings)
    {
        var effectivePort = settings.EffectivePort(CoreEndpoint.LaunchPortOverride);
        ActivePort = effectivePort;
        if (CoreEndpoint.LaunchPortOverride.HasValue || string.IsNullOrWhiteSpace(settings.CoreEndpoint))
            return CoreEndpoint.FixedLocal(effectivePort);
        var parsed = CoreEndpoint.Parse(settings.CoreEndpoint);
        return parsed.IsLoopback ? CoreEndpoint.FixedLocal(effectivePort) : parsed;
    }

    public Task ConnectAsync(string endpointText, string? adminToken, CancellationToken cancellationToken = default)
    {
        _allowAutoReconnect = true;
        var parsed = CoreEndpoint.Parse(endpointText);
        if (!parsed.IsLoopback && string.IsNullOrWhiteSpace(adminToken))
            throw new InvalidOperationException("Enter the external Core admin token explicitly.");
        if (parsed.Port is >= 1 and <= 65535) ActivePort = parsed.Port;
        return RunOperationAsync(token => ConnectCoreAsync(parsed, adminToken, null, allowLocalTokenReload: false, token),
            propagate: true, cancellationToken: cancellationToken);
    }

    public Task ConnectLocalAsync(string endpointText, CancellationToken cancellationToken = default) =>
        RunOperationAsync(async token =>
        {
            _allowAutoReconnect = true;
            var requested = CoreEndpoint.Parse(endpointText);
            if (!requested.IsLoopback)
                throw new InvalidOperationException("Enter the external Core admin token explicitly.");
            ActivePort = requested.Port > 0 ? requested.Port : DesktopSettings.DefaultCorePort;
            await ConnectFixedLocalAsync(CoreEndpoint.FixedLocal(ActivePort), null, token);
        }, propagate: true, cancellationToken: cancellationToken);

    public Task ApplyPortAsync(int newPort, CancellationToken cancellationToken = default) =>
        RunOperationAsync(async token =>
        {
            if (newPort is < 1 or > 65535)
                throw new ArgumentOutOfRangeException(nameof(newPort), "Port must be between 1 and 65535.");
            _allowAutoReconnect = true;
            CoreEndpoint.LaunchPortOverride = null;
            var current = await _settingsStore.LoadAsync(token);
            var updated = current with
            {
                CorePort = newPort,
                CoreEndpoint = CoreEndpoint.FixedLocal(newPort).AbsoluteUri
            };
            await _settingsStore.SaveAsync(updated, token);
            _settings = updated;
            ActivePort = newPort;
            if (_processManager.IsManagedProcessRunning)
                await StopOwnedCoreAsync(token);
            await StartAndConnectAsync(updated, token);
        }, propagate: true, cancellationToken: cancellationToken);

    private async Task StartAndConnectAsync(DesktopSettings settings, CancellationToken token)
    {
        ConnectionState = "Starting Core";
        var endpoint = ResolveEffectiveEndpoint(settings);
        var result = await _processManager.StartOrAttachAsync(
            settings.CliExecutablePath,
            settings.CliArguments,
            endpoint,
            token);
        _logService.Info("Process", result.Disposition == CoreStartDisposition.StartedByDesktop
            ? $"Started the local Core host process on port {result.Endpoint.Port}."
            : $"Connected to Core host on port {result.Endpoint.Port}.");

        if (result.Endpoint.IsLoopback)
        {
            if (Status is null) IsManagedProcess = _processManager.IsManagedProcessFor(result.Endpoint);
            await ConnectFixedLocalAsync(result.Endpoint, result.Instance, result.DesktopToken, token);
        }
        else if (IsConnected && Equals(_apiClient.ConfiguredEndpoint, result.Endpoint))
        {
            await RefreshCoreAsync(token);
        }
        else
        {
            throw new InvalidOperationException("This endpoint is external to the local Core configuration. Enter its admin token in advanced connection settings.");
        }
    }

    private async Task ConnectFixedLocalAsync(Uri endpoint, CoreInstanceInfo? instance, string? desktopToken, CancellationToken token)
    {
        var credential = desktopToken;
        if (string.IsNullOrWhiteSpace(credential))
        {
            var directory = CorePaths.GetDefaultConfigDirectory();
            for (var attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    credential = await CoreCredentialReader.TryReadAdminTokenAsync(directory, token);
                }
                catch (InvalidDataException)
                {
                    credential = null;
                    break;
                }
                if (!string.IsNullOrEmpty(credential)) break;
                if (instance is null) break;
                await Task.Delay(150, token);
            }
        }
        await ConnectCoreAsync(endpoint, credential, instance, allowLocalTokenReload: true, token);
    }

    private Task ConnectFixedLocalAsync(Uri endpoint, CoreInstanceInfo? instance, CancellationToken token) =>
        ConnectFixedLocalAsync(endpoint, instance, null, token);

    private async Task ConnectCoreAsync(Uri endpoint, string? credential, CoreInstanceInfo? expected, bool allowLocalTokenReload, CancellationToken token)
    {
        await _eventStream.StopAsync();
        ClearSnapshot();
        _apiClient.Configure(endpoint, credential, allowLocalTokenReload);
        var session = _apiClient.ConnectionVersion;
        try
        {
            var coreStatus = await _apiClient.GetStatusAsync(token);
            ValidateCoreContract(coreStatus);
            if (expected is not null && !string.Equals(expected.InstanceId, coreStatus.InstanceId, StringComparison.Ordinal))
                throw new InvalidDataException("The Core instance identity did not match its local ready information.");
            var snapshot = await _apiClient.GetDashboardAsync(token);
            var connections = await _apiClient.GetConnectionsAsync(token);
            token.ThrowIfCancellationRequested();
            if (session != _apiClient.ConnectionVersion)
                throw new OperationCanceledException("The Core connection changed while connecting.");
            Status = coreStatus;
            Dashboard = snapshot;
            _liveHostMetrics = snapshot?.HostMetrics ?? coreStatus.HostMetrics;
            ReplaceNetworks(snapshot);
            ReplaceTelemetry(snapshot);
            ReplaceConnections(connections);
            IsManagedProcess = _processManager.IsManagedProcessFor(endpoint);
            WebUiEnabled = coreStatus.WebUiEnabled;
            _consecutiveTelemetryFailures = 0;
            if (endpoint.Port is >= 1 and <= 65535) ActivePort = endpoint.Port;
            await _eventStream.StartAsync();
            ConnectionState = "Connected";
            _logService.Info("Core", $"Connected to Core at {endpoint}.");
        }
        catch
        {
            if (session == _apiClient.ConnectionVersion)
            {
                _apiClient.ClearCredentials();
                ClearSnapshot();
                IsManagedProcess = _processManager.IsManagedProcessFor(endpoint);
                ConnectionState = _allowAutoReconnect ? "Reconnecting" : "Connection failed";
            }
            throw;
        }
    }

    [RelayCommand]
    private Task StartCoreAsync()
    {
        _allowAutoReconnect = true;
        return RunOperationAsync(async token =>
            await StartAndConnectAsync(await _settingsStore.LoadAsync(token), token));
    }

    [RelayCommand]
    public Task RestartCoreAsync()
    {
        _allowAutoReconnect = true;
        return RunOperationAsync(async token =>
        {
            var settings = await _settingsStore.LoadAsync(token);
            if (IsManagedProcess)
                await StopOwnedCoreAsync(token);
            await StartAndConnectAsync(settings, token);
        });
    }

    [RelayCommand]
    private Task StopCoreAsync()
    {
        _allowAutoReconnect = false;
        return RunOperationAsync(StopOwnedCoreAsync);
    }

    private async Task StopOwnedCoreAsync(CancellationToken token)
    {
        if (!IsManagedProcess)
            throw new InvalidOperationException("This Core instance was not started by this Desktop session. It will not be stopped here.");
        if (!await _processManager.StopManagedAsync(cancellationToken: token))
            throw new InvalidOperationException("Core did not exit after the graceful stop request. It is still running; use Force Stop only if necessary.");
        await DisconnectAsync();
        IsManagedProcess = false;
        ConnectionState = "Managed Core stopped.";
        _logService.Info("Process", "Gracefully stopped the Core process started by this Desktop session.");
    }

    public Task ForceStopCoreAsync(CancellationToken cancellationToken = default)
    {
        _allowAutoReconnect = false;
        return RunOperationAsync(async token =>
        {
            if (!IsManagedProcess)
                throw new InvalidOperationException("Only a process started by this Desktop session can be force-stopped.");
            await _processManager.ForceStopManagedAsync(token);
            await DisconnectAsync();
            IsManagedProcess = false;
            ConnectionState = "Managed Core was force-stopped.";
            _logService.Warning("Process", "Force-stopped the Core process tree after explicit user confirmation.");
        }, propagate: true, cancellationToken: cancellationToken);
    }

    [RelayCommand]
    private Task RefreshAsync() => !_apiClient.IsAuthenticated ? Task.CompletedTask : RunOperationAsync(RefreshCoreAsync);

    private async Task RefreshCoreAsync(CancellationToken token)
    {
        var session = _apiClient.ConnectionVersion;
        var coreStatus = await _apiClient.GetStatusAsync(token);
        ValidateCoreContract(coreStatus);
        var snapshot = await _apiClient.GetDashboardAsync(token);
        var connections = await _apiClient.GetConnectionsAsync(token);
        token.ThrowIfCancellationRequested();
        if (session != _apiClient.ConnectionVersion || _disposed) return;
        if (Status is not null && !string.Equals(Status.InstanceId, coreStatus.InstanceId, StringComparison.Ordinal))
            throw new InvalidDataException("The Core instance changed. Reconnect before continuing.");
        Status = coreStatus;
        Dashboard = snapshot;
        _liveHostMetrics = snapshot?.HostMetrics ?? coreStatus.HostMetrics;
        ReplaceNetworks(snapshot);
        ReplaceTelemetry(snapshot);
        ReplaceConnections(connections);
        WebUiEnabled = coreStatus.WebUiEnabled;
        _consecutiveTelemetryFailures = 0;
        ConnectionState = "Connected";
    }

    public async Task SilentTelemetryTickAsync()
    {
        if (_disposed || _exiting || IsBusy || !IsConnected || !TelemetryAutoRefresh || EventStreamState == "Connected") return;
        var session = _apiClient.ConnectionVersion;
        try
        {
            var snapshot = await _apiClient.GetDashboardAsync(_lifetime.Token);
            if (snapshot is not null && !_disposed && !_exiting && session == _apiClient.ConnectionVersion && _apiClient.IsAuthenticated && _settings.TelemetryAutoRefresh)
            {
                _consecutiveTelemetryFailures = 0;
                Dashboard = snapshot;
                _liveHostMetrics = snapshot.HostMetrics ?? Status?.HostMetrics;
                ReplaceNetworks(snapshot);
                ReplaceTelemetry(snapshot);
            }
        }
        catch
        {
            _consecutiveTelemetryFailures++;
            if (_consecutiveTelemetryFailures >= 2 && _allowAutoReconnect && !_disposed && !_exiting && session == _apiClient.ConnectionVersion)
            {
                await DisconnectAsync();
                ConnectionState = "Reconnecting";
                ScheduleAutoReconnect();
            }
        }
    }

    public Task SetHostTelemetryVisibleAsync(bool visible) => UpdateTelemetryPrefsAsync(s => s with { ShowHostTelemetry = visible });
    public Task SetServerTelemetryVisibleAsync(bool visible) => UpdateTelemetryPrefsAsync(s => s with { ShowServerTelemetry = visible });
    public Task SetTelemetryAutoRefreshAsync(bool enabled) => UpdateTelemetryPrefsAsync(s => s with { TelemetryAutoRefresh = enabled });
    public Task HideTelemetryNodeAsync(string nodeId) => UpdateTelemetryPrefsAsync(s =>
        s with { HiddenTelemetryNodes = s.HiddenTelemetryNodes.Append(nodeId).Distinct(StringComparer.Ordinal).ToArray() });
    public Task UnhideTelemetryNodeAsync(string nodeId) => UpdateTelemetryPrefsAsync(s =>
        s with { HiddenTelemetryNodes = s.HiddenTelemetryNodes.Where(id => !string.Equals(id, nodeId, StringComparison.Ordinal)).ToArray() });
    public Task ResetHiddenTelemetryNodesAsync() => UpdateTelemetryPrefsAsync(s => s with { HiddenTelemetryNodes = [] });

    private async Task UpdateTelemetryPrefsAsync(Func<DesktopSettings, DesktopSettings> mutate)
    {
        var current = await _settingsStore.LoadAsync(_lifetime.Token);
        _settings = mutate(current);
        await _settingsStore.SaveAsync(_settings, _lifetime.Token);
        NotifyTelemetrySettingsChanged();
        ReplaceTelemetry(Dashboard);
    }

    private void NotifyTelemetrySettingsChanged()
    {
        OnPropertyChanged(nameof(ShowHostTelemetry));
        OnPropertyChanged(nameof(ShowServerTelemetry));
        OnPropertyChanged(nameof(TelemetryAutoRefresh));
    }

    partial void OnWebUiMessageChanged(string value) => OnPropertyChanged(nameof(HasWebUiMessage));
    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasErrorMessage));

    private Task RunOperationAsync(Func<CancellationToken, Task> action, bool propagate = false,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_exiting) return Task.CompletedTask;
        return RunOperationCoreAsync(action, propagate, cancellationToken);
    }

    private async Task RunOperationCoreAsync(Func<CancellationToken, Task> action, bool propagate,
        CancellationToken cancellationToken)
    {
        if (IsBusy)
        {
            if (propagate) throw new InvalidOperationException("A Core operation is already in progress.");
            return;
        }
        IsBusy = true;
        ErrorMessage = string.Empty;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        Task? pending = null;
        try
        {
            pending = action(operation.Token);
            _activeOperation = pending;
            await pending;
        }
        catch (Exception exception)
        {
            if (exception is CoreApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden })
            {
                await DisconnectAsync();
                if (_allowAutoReconnect && (_apiClient.ConfiguredEndpoint?.IsLoopback ?? true))
                    ScheduleAutoReconnect();
            }
            if (!_disposed && exception is not OperationCanceledException)
            {
                ErrorMessage = exception.Message;
                if (!IsConnected) ConnectionState = _allowAutoReconnect ? "Reconnecting" : "Core is unavailable. Reconnect to try again.";
                if (Status is null) IsManagedProcess = _processManager.IsManagedProcessRunning;
                _logService.Warning("Core", $"Core operation failed ({exception.GetType().Name}).");
            }
            if (propagate) throw;
        }
        finally
        {
            if (ReferenceEquals(_activeOperation, pending)) _activeOperation = null;
            IsBusy = false;
        }
    }

    private void ScheduleAutoReconnect()
    {
        if (_disposed || _exiting || !_allowAutoReconnect) return;
        if (_reconnectLoop is { IsCompleted: false }) return;
        _reconnectLoop = AutoReconnectLoopAsync();
    }

    private async Task AutoReconnectLoopAsync()
    {
        var delaySeconds = 1.5;
        while (!_disposed && !_exiting && _allowAutoReconnect && !_lifetime.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), _lifetime.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (_disposed || _exiting || !_allowAutoReconnect) break;
            if (IsConnected && EventStreamState == "Connected") break;
            if (IsBusy) continue;

            try
            {
                var settings = await _settingsStore.LoadAsync(_lifetime.Token);
                _settings = settings;
                var endpoint = ResolveEffectiveEndpoint(settings);

                if (endpoint.IsLoopback)
                {
                    await RunOperationAsync(token => StartAndConnectAsync(settings, token), propagate: true, cancellationToken: _lifetime.Token);
                }
                else
                {
                    // Remote Core: probe endpoint and refresh when back online.
                    if (await _apiClient.ProbeAsync(endpoint, _lifetime.Token))
                        await RefreshAsync();
                }

                if (IsConnected)
                {
                    _dispatcher.Enqueue(() => ErrorMessage = string.Empty);
                    _logService.Info("Core", $"Auto-reconnected to Core on port {ActivePort}.");
                    break;
                }
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                delaySeconds = Math.Min(delaySeconds * 1.5, 10.0);
            }
        }
    }

    private async Task DisconnectAsync()
    {
        await _eventStream.StopAsync();
        _apiClient.ClearCredentials();
        ClearSnapshot();
    }

    private void ClearSnapshot()
    {
        Status = null;
        Dashboard = null;
        _liveHostMetrics = null;
        WebUiEnabled = false;
        _lastConnections = null;
        ConnectionRows.Clear();
        NodeRows.Clear();
        AdapterRows.Clear();
        NetworkRows.Clear();
        VisibleServerTelemetryRows.Clear();
        HiddenTelemetryNodeIds.Clear();
        OnPropertyChanged(nameof(HasNetworks));
        OnPropertyChanged(nameof(NoNetworks));
        OnPropertyChanged(nameof(HasNodes));
        OnPropertyChanged(nameof(NoNodes));
        OnPropertyChanged(nameof(HasAdapters));
        OnPropertyChanged(nameof(NoAdapters));
        OnPropertyChanged(nameof(HasVisibleServerTelemetry));
        OnPropertyChanged(nameof(NoVisibleServerTelemetry));
        OnPropertyChanged(nameof(HasHiddenTelemetryNodes));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsDisconnected));
        OnPropertyChanged(nameof(IsReconnecting));
        OnPropertyChanged(nameof(IsOfflineIndicator));
        OnPropertyChanged(nameof(CanToggleWebUi));
        OnPropertyChanged(nameof(CanOpenWebUi));
        OnPropertyChanged(nameof(NeedsPublicTokenChange));
        OnPropertyChanged(nameof(ConnectionModeText));
        OnPropertyChanged(nameof(ManagementUrlText));
        OnPropertyChanged(nameof(HeaderBadgeText));
    }

    internal static CoreHostMetrics? MergeHostMetrics(CoreHostMetrics? previous, CoreHostMetrics? next)
    {
        if (next is null) return previous;
        if (previous is null) return next;
        return next.CpuPercent is null && previous.CpuPercent is not null
            ? next with { CpuPercent = previous.CpuPercent }
            : next;
    }

    private void ReplaceTelemetry(DashboardSnapshot? snapshot)
    {
        var nextVisible = new List<NodeTelemetryRow>();
        var nextHidden = new List<string>();
        var hiddenSet = new HashSet<string>(_settings.HiddenTelemetryNodes ?? [], StringComparer.Ordinal);
        if (snapshot is not null)
        {
            foreach (var node in snapshot.NodeStatuses)
            {
                if (hiddenSet.Contains(node.Id))
                {
                    nextHidden.Add(node.Id);
                    continue;
                }
                nextVisible.Add(NodeTelemetryRow.From(node));
            }
        }

        if (!nextVisible.SequenceEqual(VisibleServerTelemetryRows))
        {
            VisibleServerTelemetryRows.Clear();
            foreach (var row in nextVisible) VisibleServerTelemetryRows.Add(row);
            OnPropertyChanged(nameof(HasVisibleServerTelemetry));
            OnPropertyChanged(nameof(NoVisibleServerTelemetry));
        }

        if (!nextHidden.SequenceEqual(HiddenTelemetryNodeIds, StringComparer.Ordinal))
        {
            HiddenTelemetryNodeIds.Clear();
            foreach (var id in nextHidden) HiddenTelemetryNodeIds.Add(id);
            OnPropertyChanged(nameof(HasHiddenTelemetryNodes));
        }
    }

    private void ReplaceNetworks(DashboardSnapshot? snapshot)
    {
        NetworkRows.Clear();
        if (snapshot is not null)
        {
            foreach (var item in snapshot.Networks)
            {
                if (item.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
                var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                var mode = item.TryGetProperty("identity_mode", out var modeProp) ? modeProp.GetString() ?? "" : "";
                var nodes = item.TryGetProperty("nodes", out var nProp) && nProp.TryGetInt32(out var nv) ? nv : 0;
                var connected = item.TryGetProperty("connected", out var cProp) && cProp.TryGetInt32(out var cv) ? cv : 0;
                var players = 0; var online = 0; var bound = 0; var whitelistOnly = 0;
                if (item.TryGetProperty("counts", out var counts) && counts.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    if (counts.TryGetProperty("players", out var p) && p.TryGetInt32(out var pv)) players = pv;
                    if (counts.TryGetProperty("online", out var o) && o.TryGetInt32(out var ov)) online = ov;
                    if (counts.TryGetProperty("bound", out var b) && b.TryGetInt32(out var bv)) bound = bv;
                    if (counts.TryGetProperty("whitelist_only", out var w) && w.TryGetInt32(out var wv)) whitelistOnly = wv;
                }
                NetworkRows.Add(new DashboardNetworkRow(id, mode, nodes, connected, players, online, bound, whitelistOnly));
            }
        }
        OnPropertyChanged(nameof(HasNetworks));
        OnPropertyChanged(nameof(NoNetworks));
    }

    private void ReplaceConnections(CoreConnectionsSnapshot snapshot)
    {
        _lastConnections = snapshot;
        ConnectionRows.Clear();
        NodeRows.Clear();
        AdapterRows.Clear();
        foreach (var node in snapshot.Nodes)
        {
            var row = ConnectionRow.FromNode(node);
            ConnectionRows.Add(row);
            NodeRows.Add(row);
        }
        foreach (var adapter in snapshot.Adapters)
        {
            var row = ConnectionRow.FromAdapter(adapter);
            ConnectionRows.Add(row);
            AdapterRows.Add(row);
        }
        OnPropertyChanged(nameof(HasNodes));
        OnPropertyChanged(nameof(NoNodes));
        OnPropertyChanged(nameof(HasAdapters));
        OnPropertyChanged(nameof(NoAdapters));
        ConnectionsUpdated?.Invoke();
    }

    private void OnLanguageChanged()
    {
        _dispatcher.Enqueue(() =>
        {
            if (_disposed) return;
            ReplaceNetworks(Dashboard);
            ReplaceTelemetry(Dashboard);
            if (_lastConnections is not null) ReplaceConnections(_lastConnections);
            OnPropertyChanged(nameof(CoreStateText));
            OnPropertyChanged(nameof(UptimeText));
            OnPropertyChanged(nameof(PlayerMetricDetail));
            OnPropertyChanged(nameof(BoundMetricDetail));
            OnPropertyChanged(nameof(ServerMetricDetail));
            OnPropertyChanged(nameof(AdapterMetricDetail));
            OnPropertyChanged(nameof(RoutesAndCommandsSummary));
            OnPropertyChanged(nameof(HeaderBadgeText));
        });
    }

    private static void ValidateCoreContract(CoreStatus value)
    {
        if (!string.Equals(value.Component, "shitbotteam.ultra.core", StringComparison.Ordinal))
            throw new InvalidDataException("The endpoint did not identify itself as ShitBotUltra Core.");
        if (value.AdminApiVersion != 1)
            throw new InvalidDataException($"Unsupported Core Admin API version: {value.AdminApiVersion}.");
        if (value.BridgeProtocolVersion != 1)
            throw new InvalidDataException($"Unsupported Core Bridge protocol version: {value.BridgeProtocolVersion}.");
    }

    private void OnTelemetryReceived(string dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return;
        CoreTelemetryPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize(dataJson, CoreJsonContext.Default.CoreTelemetryPayload);
        }
        catch (JsonException)
        {
            return;
        }
        if (payload is null) return;

        var session = _apiClient.ConnectionVersion;
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || _exiting || session != _apiClient.ConnectionVersion || !_settings.TelemetryAutoRefresh || !IsConnected)
                return;

            var mergedHost = MergeHostMetrics(HostMetrics, payload.HostMetrics);
            var hostChanged = mergedHost != HostMetrics;
            if (hostChanged)
            {
                _liveHostMetrics = mergedHost;
                if (Status is not null)
                    Status = Status with { HostMetrics = mergedHost };
            }

            List<ConnectionRow>? nextNodes = null;
            List<ConnectionRow>? nextAdapters = null;
            if (payload.Nodes is not null)
                nextNodes = payload.Nodes.Select(ConnectionRow.FromNodeStatus).ToList();
            if (payload.Adapters is not null)
                nextAdapters = payload.Adapters.Select(ConnectionRow.FromAdapter).ToList();

            var nodesChanged = nextNodes is not null && !nextNodes.SequenceEqual(NodeRows);
            var adaptersChanged = nextAdapters is not null && !nextAdapters.SequenceEqual(AdapterRows);

            if (Dashboard is not null)
            {
                var updatedNodes = payload.Nodes ?? Dashboard.NodeStatuses;
                var nodeStatusesChanged = payload.Nodes is not null
                    && !updatedNodes.Select(NodeTelemetryRow.From).SequenceEqual(Dashboard.NodeStatuses.Select(NodeTelemetryRow.From));
                var nextNodeCount = payload.Nodes?.Count ?? Dashboard.Nodes;
                var connectedNodes = payload.Nodes is not null
                    ? payload.Nodes.Count(n => n.Connected)
                    : Dashboard.ConnectedNodes;
                var nextEnabledAdapters = payload.Adapters?.Count ?? Dashboard.EnabledAdapters;
                var connectedAdapters = nextAdapters is not null
                    ? nextAdapters.Count(a => a.IsOnline)
                    : Dashboard.ConnectedAdapters;

                var dashboardStructureChanged = nodesChanged
                    || adaptersChanged
                    || nodeStatusesChanged
                    || nextNodeCount != Dashboard.Nodes
                    || connectedNodes != Dashboard.ConnectedNodes
                    || nextEnabledAdapters != Dashboard.EnabledAdapters
                    || connectedAdapters != Dashboard.ConnectedAdapters;

                if (dashboardStructureChanged)
                {
                    Dashboard = Dashboard with
                    {
                        HostMetrics = mergedHost,
                        NodeStatuses = updatedNodes,
                        Nodes = nextNodeCount,
                        ConnectedNodes = connectedNodes,
                        EnabledAdapters = nextEnabledAdapters,
                        ConnectedAdapters = connectedAdapters
                    };
                    ReplaceTelemetry(Dashboard);
                }
                else if (hostChanged && Status is null)
                {
                    OnPropertyChanged(nameof(HostMetrics));
                    OnPropertyChanged(nameof(HasHostMetrics));
                    OnPropertyChanged(nameof(HostCpuText));
                    OnPropertyChanged(nameof(HostMemoryText));
                    OnPropertyChanged(nameof(HostHeapText));
                    OnPropertyChanged(nameof(HostGoroutinesText));
                    OnPropertyChanged(nameof(HostPlatformText));
                    OnPropertyChanged(nameof(HostDatabaseText));
                }
            }
            OnPropertyChanged(nameof(UptimeText));

            if (nodesChanged || adaptersChanged)
            {
                ConnectionRows.Clear();
                if (nodesChanged && nextNodes is not null)
                {
                    NodeRows.Clear();
                    foreach (var row in nextNodes) NodeRows.Add(row);
                }
                if (adaptersChanged && nextAdapters is not null)
                {
                    AdapterRows.Clear();
                    foreach (var row in nextAdapters) AdapterRows.Add(row);
                }
                foreach (var row in NodeRows) ConnectionRows.Add(row);
                foreach (var row in AdapterRows) ConnectionRows.Add(row);
                if (_lastConnections is not null)
                {
                    List<JsonElement>? rawNodes = null;
                    if (nodesChanged)
                    {
                        using var doc = JsonDocument.Parse(dataJson);
                        if (doc.RootElement.TryGetProperty("nodes", out var nEl) && nEl.ValueKind == JsonValueKind.Array)
                            rawNodes = nEl.EnumerateArray().Select(e => e.Clone()).ToList();
                    }
                    _lastConnections = _lastConnections with
                    {
                        Nodes = rawNodes ?? _lastConnections.Nodes,
                        Adapters = adaptersChanged && payload.Adapters is not null ? payload.Adapters : _lastConnections.Adapters
                    };
                }
                OnPropertyChanged(nameof(HasNodes));
                OnPropertyChanged(nameof(NoNodes));
                OnPropertyChanged(nameof(HasAdapters));
                OnPropertyChanged(nameof(NoAdapters));
                ConnectionsUpdated?.Invoke();
            }
        });
    }

    private void OnEventReceived(CoreEvent value)
    {
        _logService.Info("Core event", $"{value.Type} (event id: {value.Id ?? "unavailable"}).");
        var session = _apiClient.ConnectionVersion;
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || _exiting || session != _apiClient.ConnectionVersion) return;
            if (value.Type is "reset" or "config.saved" or "tasks.reloaded" or "webui.changed" or "admin_token.changed" or "connections" or "node.connected" or "node.disconnected" or "adapter.error" or "players.changed" or "bindings.changed")
                ScheduleRefresh();
        });
    }

    private void ScheduleRefresh()
    {
        if (_disposed || _exiting || !_apiClient.IsAuthenticated) return;
        _refreshRequested = true;
        if (_eventRefresh is null || _eventRefresh.IsCompleted) _eventRefresh = RefreshFromEventsAsync();
    }

    private async Task RefreshFromEventsAsync()
    {
        try
        {
            while (_refreshRequested && !_lifetime.IsCancellationRequested)
            {
                _refreshRequested = false;
                await Task.Delay(300, _lifetime.Token);
                if (IsBusy) { _refreshRequested = true; continue; }
                await RefreshAsync();
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
    }

    private void OnEventStreamServiceStateChanged(string value)
    {
        _logService.Info("Event stream", value);
        var session = _apiClient.ConnectionVersion;
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || _exiting || session != _apiClient.ConnectionVersion) return;
            EventStreamState = value;
            if (value == "Connected") ScheduleRefresh();
            if (value == "Authentication expired")
            {
                _apiClient.ClearCredentials();
                ClearSnapshot();
                if (_allowAutoReconnect)
                {
                    ConnectionState = "Reconnecting";
                    ScheduleAutoReconnect();
                }
                else
                {
                    ConnectionState = "Core authentication expired. Reconnect to sign in again.";
                }
            }
        });
    }

    private void OnEventStreamConnectionDropped()
    {
        if (_disposed || _exiting || !_allowAutoReconnect) return;
        _ = Task.Run(async () =>
        {
            var endpoint = _apiClient.ConfiguredEndpoint ?? CoreEndpoint.FixedLocal(ActivePort);
            var reachable = await _apiClient.ProbeAsync(endpoint, _lifetime.Token);
            if (!reachable && _allowAutoReconnect && !_disposed && !_exiting)
            {
                _dispatcher.Enqueue(() =>
                {
                    if (_disposed || _exiting) return;
                    _apiClient.ClearCredentials();
                    ClearSnapshot();
                    ConnectionState = "Reconnecting";
                    ScheduleAutoReconnect();
                });
            }
        }, _lifetime.Token);
    }

    private void OnManagedProcessExited(int exitCode)
    {
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || _exiting || _processManager.IsManagedProcessRunning) return;
            var wasCurrent = IsManagedProcess;
            IsManagedProcess = false;
            _logService.Warning("Process", $"Managed Core process exited with code {exitCode}.");
            if (!wasCurrent) return;
            _apiClient.ClearCredentials();
            ClearSnapshot();
            _ = _eventStream.StopAsync();
            if (_allowAutoReconnect)
            {
                ConnectionState = "Reconnecting";
                ScheduleAutoReconnect();
            }
            else
            {
                ConnectionState = $"Managed Core exited (code {exitCode}).";
            }
        });
    }

    [RelayCommand]
    private async Task ToggleWebUiAsync()
    {
        if (!_apiClient.IsAuthenticated || IsWebUiBusy || _disposed) return;
        IsWebUiBusy = true;
        WebUiMessage = string.Empty;
        var session = _apiClient.ConnectionVersion;
        try
        {
            var requested = !WebUiEnabled;
            await _apiClient.SetWebUiEnabledAsync(requested, _lifetime.Token);
            if (session != _apiClient.ConnectionVersion) return;
            WebUiEnabled = requested;
            WebUiMessage = requested ? "WebUI is enabled for this Core session." : "WebUI is disabled for this Core session. The management API remains available.";
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception exception) { WebUiMessage = exception.Message; }
        finally { IsWebUiBusy = false; }
    }

    [RelayCommand]
    private async Task OpenWebUiAsync()
    {
        var endpoint = _apiClient.ConfiguredEndpoint;
        if (endpoint is null || !IsConnected || !_apiClient.IsAuthenticated)
        {
            WebUiMessage = "Connect to Core before opening WebUI.";
            return;
        }
        if (IsWebUiBusy || _disposed) return;
        IsWebUiBusy = true;
        WebUiMessage = string.Empty;
        var session = _apiClient.ConnectionVersion;
        try
        {
            if (!WebUiEnabled)
            {
                await _apiClient.SetWebUiEnabledAsync(true, _lifetime.Token);
                if (session != _apiClient.ConnectionVersion) return;
                WebUiEnabled = true;
            }
            using var process = Process.Start(new ProcessStartInfo { FileName = endpoint.AbsoluteUri, UseShellExecute = true });
            WebUiMessage = "WebUI opened in your default browser.";
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception exception) { WebUiMessage = exception.Message; }
        finally { IsWebUiBusy = false; }
    }

    public async Task<string> ChangeAdminTokenAsync(string newToken, bool generate = false, CancellationToken cancellationToken = default)
    {
        var updated = await _apiClient.ChangeAdminTokenAsync(newToken, generate, cancellationToken);
        await _eventStream.StartAsync();
        await RefreshCoreAsync(cancellationToken);
        _logService.Info("Security", "Core admin token updated.");
        return updated;
    }

    public async Task PrepareForExitAsync()
    {
        if (_disposed || _exiting) return;
        _exiting = true;
        _allowAutoReconnect = false;
        await StopSessionAndOwnedCoreAsync();
    }

    private async Task StopSessionAndOwnedCoreAsync()
    {
        _lifetime.Cancel();
        if (_reconnectLoop is { } reconnect)
        {
            try { await reconnect; }
            catch (Exception) { }
        }
        if (_activeOperation is { } operation)
        {
            try { await operation; }
            catch (Exception) { /* Startup cleanup already retained or terminated its owned process. */ }
        }
        if (_eventRefresh is { } refresh)
        {
            try { await refresh; }
            catch (OperationCanceledException) { }
        }
        await _eventStream.StopAsync();
        if (_processManager.IsManagedProcessRunning)
        {
            IsManagedProcess = false;
            ConnectionState = "Stopping managed Core...";
            await _processManager.ShutdownManagedAsync(TimeSpan.FromSeconds(5));
            _logService.Info("Process", "Stopped the Core process started by this Desktop session on exit.");
        }
        await DisconnectAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        if (!_exiting)
        {
            _exiting = true;
            _allowAutoReconnect = false;
            await StopSessionAndOwnedCoreAsync();
        }
        _disposed = true;
        LocalizationService.Current.LanguageChanged -= OnLanguageChanged;
        _eventStream.EventReceived -= OnEventReceived;
        _eventStream.TelemetryReceived -= OnTelemetryReceived;
        _eventStream.StateChanged -= OnEventStreamServiceStateChanged;
        _eventStream.ConnectionDropped -= OnEventStreamConnectionDropped;
        _processManager.ManagedProcessExited -= OnManagedProcessExited;
        await _eventStream.DisposeAsync();
        _apiClient.ClearCredentials();
        _processManager.Dispose();
        _lifetime.Dispose();
    }
}
