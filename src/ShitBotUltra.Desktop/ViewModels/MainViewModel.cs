using System.Collections.ObjectModel;
using System.Diagnostics;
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
    private bool _refreshRequested;
    private bool _initialized;
    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    [NotifyPropertyChangedFor(nameof(CoreStateText))]
    [NotifyPropertyChangedFor(nameof(InstanceIdText))]
    [NotifyPropertyChangedFor(nameof(ManagementUrlText))]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    [NotifyPropertyChangedFor(nameof(ConnectionModeText))]
    [NotifyPropertyChangedFor(nameof(NodeSummary))]
    [NotifyPropertyChangedFor(nameof(AdapterSummary))]
    private CoreStatus? status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayerSummary))]
    [NotifyPropertyChangedFor(nameof(NodeSummary))]
    [NotifyPropertyChangedFor(nameof(AdapterSummary))]
    private DashboardSnapshot? dashboard;

    [ObservableProperty] private string connectionState = "Not connected";
    [ObservableProperty] private string errorMessage = string.Empty;
    [ObservableProperty] private string eventStreamState = "Disconnected";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    private bool isBusy;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionModeText))]
    private bool isManagedProcess;
    [ObservableProperty] private bool webUiEnabled;
    [ObservableProperty] private bool isWebUiBusy;
    [ObservableProperty] private string webUiMessage = string.Empty;

    public ObservableCollection<ConnectionRow> ConnectionRows { get; } = [];
    public bool IsConnected => Status is not null && _apiClient.IsAuthenticated;
    public bool IsNotBusy => !IsBusy;
    public string ConnectionModeText => IsManagedProcess
        ? "Core started by this Desktop session."
        : IsConnected ? "Attached Core. Its process remains under its own host's control."
        : "Local Core connects automatically. External connections are available in advanced settings.";
    public string VersionText => Status?.Version ?? "-";
    public string CoreStateText => Status?.State ?? "Unknown";
    public string InstanceIdText => Status is null ? "No Core instance connected." : $"Instance: {Status.InstanceId}";
    public string ManagementUrlText => _apiClient.ConfiguredEndpoint?.AbsoluteUri ?? "Management API URL unavailable.";
    public string PlayerSummary => Dashboard is null ? "-" : $"{Dashboard.Counts.Online} online / {Dashboard.Counts.Players} known";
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
        _eventStream.StateChanged += OnEventStreamServiceStateChanged;
        _processManager.ManagedProcessExited += OnManagedProcessExited;
    }

    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized || _disposed) return Task.CompletedTask;
        _initialized = true;
        return RunOperationAsync(async token =>
        {
            var settings = await _settingsStore.LoadAsync(token);
            _logService.Info("Desktop", "Desktop session initialized.");
            if (settings.StartCoreOnLaunch)
            {
                await StartAndConnectAsync(settings, token);
                return;
            }
            // Opting out of process startup does not require a second login for
            // an already running instance belonging to this configuration directory.
            var requested = CoreEndpoint.Parse(settings.CoreEndpoint);
            var local = requested.IsLoopback
                ? await CoreInstanceDiscovery.TryReadAsync(CorePaths.GetDefaultConfigDirectory(), cancellationToken: token)
                : null;
            if (local is not null) await ConnectDiscoveredAsync(local, token);
            else ConnectionState = "Automatic startup is disabled. Reconnect or use advanced connection settings.";
        }, cancellationToken: cancellationToken);
    }

    public Task ConnectAsync(string endpointText, string adminToken, CancellationToken cancellationToken = default) =>
        RunOperationAsync(token => ConnectCoreAsync(CoreEndpoint.Parse(endpointText), adminToken, null, token),
            propagate: true, cancellationToken: cancellationToken);

    // An empty advanced token may use only the exact local configuration's
    // discovered address. A reachable loopback port alone is never sufficient.
    public Task ConnectLocalAsync(string endpointText, CancellationToken cancellationToken = default) =>
        RunOperationAsync(async token =>
        {
            var requested = CoreEndpoint.Parse(endpointText);
            if (!requested.IsLoopback)
                throw new InvalidOperationException("Enter the external Core admin token explicitly.");
            var local = await CoreInstanceDiscovery.TryReadAsync(CorePaths.GetDefaultConfigDirectory(), cancellationToken: token)
                ?? throw new InvalidOperationException("No verified local Core instance was found. Start Core or enter its token explicitly.");
            if (requested.Port != local.Endpoint.Port || requested.Scheme != local.Endpoint.Scheme)
                throw new InvalidOperationException("The entered address does not match this configuration directory's Core instance. Enter its token explicitly.");
            await ConnectDiscoveredAsync(local, token);
        }, propagate: true, cancellationToken: cancellationToken);

    private async Task StartAndConnectAsync(DesktopSettings settings, CancellationToken token)
    {
        ConnectionState = "Starting or locating Core...";
        var result = await _processManager.StartOrAttachAsync(settings.CliExecutablePath,
            settings.CliArguments, CoreEndpoint.Parse(settings.CoreEndpoint), token);
        _logService.Info("Process", result.Disposition == CoreStartDisposition.StartedByDesktop
            ? "Started the local Core host process." : "Located an existing Core instance.");
        if (result.Instance is not null)
        {
            if (Status is null) IsManagedProcess = _processManager.IsManagedProcessFor(result.Endpoint);
            await ConnectDiscoveredAsync(result.Instance, token);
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

    private async Task ConnectDiscoveredAsync(CoreInstanceInfo instance, CancellationToken token)
    {
        var directory = CorePaths.GetDefaultConfigDirectory();
        var current = await CoreInstanceDiscovery.TryReadAsync(directory, instance.ProcessId, token);
        if (current is null || current.InstanceId != instance.InstanceId || current.Endpoint != instance.Endpoint)
            throw new InvalidOperationException("The local Core instance changed during discovery. Reconnect to refresh its identity.");
        var credential = await CoreCredentialReader.TryReadAdminTokenAsync(directory, token)
            ?? throw new InvalidOperationException("The verified Core has not created its local admin credential yet.");
        await ConnectCoreAsync(current.Endpoint, credential, current, token);
    }

    private async Task ConnectCoreAsync(Uri endpoint, string credential, CoreInstanceInfo? expected, CancellationToken token)
    {
        await _eventStream.StopAsync();
        ClearSnapshot();
        _apiClient.Configure(endpoint, credential);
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
            ReplaceConnections(connections);
            IsManagedProcess = _processManager.IsManagedProcessFor(endpoint);
            WebUiEnabled = coreStatus.WebUiEnabled;
            await _eventStream.StartAsync();
            ConnectionState = $"Connected to Core {coreStatus.Version}";
            _logService.Info("Core", $"Connected to Core {coreStatus.Version} at {endpoint}.");
        }
        catch
        {
            // Never tear down a later connection because an older attempt failed.
            if (session == _apiClient.ConnectionVersion)
            {
                _apiClient.ClearCredentials();
                ClearSnapshot();
                IsManagedProcess = _processManager.IsManagedProcessFor(endpoint);
                ConnectionState = "Connection failed";
            }
            throw;
        }
    }

    [RelayCommand]
    private Task StartCoreAsync() => RunOperationAsync(async token =>
        await StartAndConnectAsync(await _settingsStore.LoadAsync(token), token));

    [RelayCommand]
    private Task RestartCoreAsync() => RunOperationAsync(async token =>
    {
        if (!IsManagedProcess) throw new InvalidOperationException("Only a Core process started by this Desktop session can be restarted here.");
        var settings = await _settingsStore.LoadAsync(token);
        await StopOwnedCoreAsync(token);
        await StartAndConnectAsync(settings, token);
    });

    [RelayCommand]
    private Task StopCoreAsync() => RunOperationAsync(StopOwnedCoreAsync);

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

    public Task ForceStopCoreAsync(CancellationToken cancellationToken = default) => RunOperationAsync(async token =>
    {
        if (!IsManagedProcess)
            throw new InvalidOperationException("Only a process started by this Desktop session can be force-stopped.");
        await _processManager.ForceStopManagedAsync(token);
        await DisconnectAsync();
        IsManagedProcess = false;
        ConnectionState = "Managed Core was force-stopped.";
        _logService.Warning("Process", "Force-stopped the Core process tree after explicit user confirmation.");
    }, propagate: true, cancellationToken: cancellationToken);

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
        ReplaceConnections(connections);
        WebUiEnabled = coreStatus.WebUiEnabled;
        ConnectionState = $"Connected to Core {coreStatus.Version}";
    }

    private async Task RunOperationAsync(Func<CancellationToken, Task> action, bool propagate = false,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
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
            }
            if (!_disposed && exception is not OperationCanceledException)
            {
                ErrorMessage = exception.Message;
                if (!IsConnected) ConnectionState = "Core is unavailable. Reconnect to try again.";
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
        WebUiEnabled = false;
        ConnectionRows.Clear();
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(ConnectionModeText));
        OnPropertyChanged(nameof(ManagementUrlText));
    }

    private void ReplaceConnections(CoreConnectionsSnapshot snapshot)
    {
        ConnectionRows.Clear();
        foreach (var node in snapshot.Nodes) ConnectionRows.Add(ConnectionRow.FromNode(node));
        foreach (var adapter in snapshot.Adapters) ConnectionRows.Add(ConnectionRow.FromAdapter(adapter));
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

    private void OnEventReceived(CoreEvent value)
    {
        _logService.Info("Core event", $"{value.Type} (event id: {value.Id ?? "unavailable"}).");
        var session = _apiClient.ConnectionVersion;
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || session != _apiClient.ConnectionVersion) return;
            if (value.Type is "reset" or "webui.changed" or "connections" or "node.connected" or "node.disconnected" or "adapter.error" or "players.changed" or "bindings.changed")
                ScheduleRefresh();
        });
    }

    private void ScheduleRefresh()
    {
        if (_disposed || !_apiClient.IsAuthenticated) return;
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
            if (_disposed || session != _apiClient.ConnectionVersion) return;
            EventStreamState = value;
            if (value == "Connected") ScheduleRefresh();
            if (value == "Authentication expired")
            {
                _apiClient.ClearCredentials();
                ClearSnapshot();
                ConnectionState = "Core authentication expired. Reconnect to sign in again.";
            }
        });
    }

    private void OnManagedProcessExited(int exitCode)
    {
        _dispatcher.Enqueue(() =>
        {
            if (_disposed || _processManager.IsManagedProcessRunning) return;
            var wasCurrent = IsManagedProcess;
            IsManagedProcess = false;
            _logService.Warning("Process", $"Managed Core process exited with code {exitCode}.");
            if (!wasCurrent) return;
            _apiClient.ClearCredentials();
            ClearSnapshot();
            ConnectionState = $"Managed Core exited (code {exitCode}).";
            _ = _eventStream.StopAsync();
        });
    }

    [RelayCommand]
    private async Task ToggleWebUiAsync()
    {
        if (!_apiClient.IsAuthenticated || IsWebUiBusy || IsBusy || _disposed) return;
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
    private void OpenWebUi()
    {
        if (!WebUiEnabled) { WebUiMessage = "Enable WebUI before opening it."; return; }
        var endpoint = _apiClient.ConfiguredEndpoint;
        if (endpoint is null || !IsConnected) { WebUiMessage = "Connect to Core before opening WebUI."; return; }
        try { using var process = Process.Start(new ProcessStartInfo { FileName = endpoint.AbsoluteUri, UseShellExecute = true }); }
        catch (Exception exception) { WebUiMessage = exception.Message; }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        _eventStream.EventReceived -= OnEventReceived;
        _eventStream.StateChanged -= OnEventStreamServiceStateChanged;
        _processManager.ManagedProcessExited -= OnManagedProcessExited;
        if (_activeOperation is { } operation)
        {
            try { await operation; }
            catch (Exception) { /* Startup cleanup already retained or terminated its owned process. */ }
        }
        if (_eventRefresh is { } refresh) await refresh;
        await _eventStream.DisposeAsync();
        _apiClient.ClearCredentials();
        _processManager.Dispose();
        _lifetime.Dispose();
    }
}
