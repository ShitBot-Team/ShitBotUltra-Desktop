using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed class CoreEventStreamService : IAsyncDisposable
{
    private readonly CoreApiClient _apiClient;
    private const int MaximumBufferedEvents = 500;
    private readonly object _sync = new();
    private readonly Queue<CoreEvent> _history = new();
    private CancellationTokenSource? _cancellation;
    private Task? _runner;

    public CoreEventStreamService(CoreApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public event Action<CoreEvent>? EventReceived;
    public event Action<string>? TelemetryReceived;
    public event Action<string>? StateChanged;
    public event Action? HistoryCleared;
    public event Action? ConnectionDropped;

    public IReadOnlyList<CoreEvent> Snapshot()
    {
        lock (_sync)
        {
            return _history.ToArray();
        }
    }

    public async Task StartAsync()
    {
        await StopAsync();
        var cancellation = new CancellationTokenSource();
        StateChanged?.Invoke("Connecting");
        lock (_sync)
        {
            _history.Clear();
            _cancellation = cancellation;
            _runner = RunAsync(cancellation.Token);
        }

        HistoryCleared?.Invoke();
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cancellation;
        Task? runner;
        lock (_sync)
        {
            cancellation = _cancellation;
            runner = _runner;
            _cancellation = null;
            _runner = null;
        }

        if (cancellation is null)
        {
            return;
        }

        cancellation.Cancel();
        if (runner is not null)
        {
            try
            {
                await runner;
            }
            catch (OperationCanceledException)
            {
                // Expected when a session is disconnected.
            }
        }

        cancellation.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        string? lastEventId = null;
        var retryDelay = TimeSpan.FromSeconds(1);
        var session = _apiClient.ConnectionVersion;
        var authenticationExpired = false;
        var preferWebSocket = true;

        while (!cancellationToken.IsCancellationRequested && session == _apiClient.ConnectionVersion)
        {
            try
            {
                var stream = preferWebSocket
                    ? _apiClient.ReadEventsWebSocketAsync(
                        lastEventId,
                        () => { if (session == _apiClient.ConnectionVersion) StateChanged?.Invoke("Connected"); },
                        cancellationToken)
                    : _apiClient.ReadEventsAsync(
                        lastEventId,
                        () => { if (session == _apiClient.ConnectionVersion) StateChanged?.Invoke("Connected"); },
                        cancellationToken);

                await foreach (var value in stream)
                {
                    if (session != _apiClient.ConnectionVersion) break;
                    if (string.Equals(value.Type, "telemetry", StringComparison.Ordinal))
                    {
                        try { TelemetryReceived?.Invoke(value.Data); }
                        catch { /* Subscriber errors must not tear down the event stream. */ }
                        continue;
                    }
                    if (!string.IsNullOrWhiteSpace(value.Id))
                    {
                        lastEventId = value.Id;
                    }

                    var displayValue = value with
                    {
                        Data = value.Data.Length > 4096 ? string.Concat(value.Data[..4093], "...") : value.Data
                    };
                    lock (_sync)
                    {
                        _history.Enqueue(displayValue);
                        while (_history.Count > MaximumBufferedEvents)
                        {
                            _history.Dequeue();
                        }
                    }

                    // History is display-bounded; state consumers still need the
                    // original bounded event (for example a large connection list).
                    EventReceived?.Invoke(value);
                    retryDelay = TimeSpan.FromSeconds(1);
                }

                if (session != _apiClient.ConnectionVersion) break;
                throw new IOException("The Core event stream closed unexpectedly.");
            }
            catch (NotSupportedException) when (preferWebSocket)
            {
                preferWebSocket = false;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException) when (session != _apiClient.ConnectionVersion)
            {
                break;
            }
            catch (CoreApiException exception) when (
                exception.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                StateChanged?.Invoke("Authentication expired");
                authenticationExpired = true;
                break;
            }
            catch (Exception)
            {
                if (session != _apiClient.ConnectionVersion) break;
                StateChanged?.Invoke("Reconnecting");
                ConnectionDropped?.Invoke();
                await Task.Delay(retryDelay, cancellationToken);
                retryDelay = TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 1.5, 10));
            }
        }

        if (!authenticationExpired && session == _apiClient.ConnectionVersion)
            StateChanged?.Invoke("Disconnected");
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }
}
