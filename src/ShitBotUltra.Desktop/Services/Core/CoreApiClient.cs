using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed partial class CoreApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = CoreJsonContext.Default.Options;

    private readonly HttpClient _httpClient;
    private readonly object _connectionLock = new();
    private Uri? _endpoint;
    private string? _adminToken;
    private long _connectionVersion;
    private CancellationTokenSource _sessionCancellation = new();

    public CoreApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public Uri? ConfiguredEndpoint
    {
        get
        {
            lock (_connectionLock)
            {
                return _endpoint;
            }
        }
    }

    // Changes on every connection attempt and disconnect, including reconnects
    // to the same address. Drafts are bound to the session that loaded them.
    public long ConnectionVersion
    {
        get { lock (_connectionLock) { return _connectionVersion; } }
    }

    public bool IsAuthenticated
    {
        get
        {
            lock (_connectionLock)
            {
                return _endpoint is not null && !string.IsNullOrEmpty(_adminToken);
            }
        }
    }

    public void Configure(Uri endpoint, string adminToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var normalizedEndpoint = CoreEndpoint.Parse(endpoint.AbsoluteUri);
        var normalizedToken = adminToken.Trim();
        var tokenBytes = Encoding.UTF8.GetByteCount(normalizedToken);
        if (tokenBytes is < 8 or > 4096
            || normalizedToken.Contains('\r')
            || normalizedToken.Contains('\n')
            || normalizedToken.Contains('\0'))
        {
            throw new ArgumentException("The admin token must contain 8-4096 UTF-8 bytes and no control separators.", nameof(adminToken));
        }

        CancellationTokenSource previous;
        lock (_connectionLock)
        {
            previous = _sessionCancellation;
            _sessionCancellation = new CancellationTokenSource();
            _endpoint = normalizedEndpoint;
            _adminToken = normalizedToken;
            _connectionVersion++;
        }
        previous.Cancel();
        previous.Dispose();
    }

    public void ClearCredentials()
    {
        CancellationTokenSource previous;
        lock (_connectionLock)
        {
            previous = _sessionCancellation;
            _sessionCancellation = new CancellationTokenSource();
            _adminToken = null;
            _connectionVersion++;
        }
        previous.Cancel();
        previous.Dispose();
    }

    public async Task<bool> ProbeAsync(Uri endpoint, CancellationToken cancellationToken = default)
    {
        var normalizedEndpoint = CoreEndpoint.Parse(endpoint.AbsoluteUri);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(normalizedEndpoint, "api/v1/status"));
        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            return response.IsSuccessStatusCode
                || response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                || (int)response.StatusCode >= 500;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public Task<CoreStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return SendJsonAsync<CoreStatus>(HttpMethod.Get, "api/v1/status", null, null, cancellationToken);
    }

    public async Task<DashboardSnapshot?> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await SendJsonAsync<DashboardSnapshot>(
                HttpMethod.Get,
                "api/v1/dashboard",
                null,
                null,
                cancellationToken);
        }
        catch (CoreApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            // Older Core builds expose status and connections before dashboard aggregation was added.
            return null;
        }
    }

    public Task<CoreConnectionsSnapshot> GetConnectionsAsync(CancellationToken cancellationToken = default)
    {
        return SendJsonAsync<CoreConnectionsSnapshot>(
            HttpMethod.Get,
            "api/v1/connections",
            null,
            null,
            cancellationToken);
    }

    public async Task SetWebUiEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(
            HttpMethod.Put,
            "api/v1/webui",
            new WebUiRequest(enabled),
            null,
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<string> ChangeAdminTokenAsync(string newToken, bool generate = false, CancellationToken cancellationToken = default)
    {
        Uri endpoint;
        lock (_connectionLock)
        {
            endpoint = _endpoint ?? throw new InvalidOperationException("Connect to a Core instance first.");
        }
        var result = await SendJsonAsync<AdminTokenChangeResult>(
            HttpMethod.Put,
            "api/v1/admin-token",
            new AdminTokenChangeRequest(newToken, generate),
            null,
            cancellationToken);
        if (string.IsNullOrWhiteSpace(result.Token))
            throw new InvalidDataException("Core did not return the updated admin token.");
        Configure(endpoint, result.Token);
        return result.Token;
    }

    public async Task<ConfigurationSnapshot> GetConfigurationAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/v1/config", null, null, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        var document = await response.Content.ReadFromJsonAsync(
            CoreJsonContext.Default.CoreConfigurationDocument,
            cancellationToken) ?? throw new InvalidDataException("Core returned an empty configuration document.");
        var etag = response.Headers.ETag?.ToString() ?? $"\"{document.Revision}\"";
        return new ConfigurationSnapshot(document, etag);
    }

    public async Task ValidateConfigurationAsync(string text, CancellationToken cancellationToken = default, long? expectedSession = null)
    {
        var result = await SendJsonAsync<ConfigurationValidationResult>(
            HttpMethod.Post, "api/v1/config/validate", new ConfigurationTextRequest(text), null, cancellationToken, expectedSession);
        if (!result.Valid) throw new InvalidDataException("Core did not confirm that the configuration is valid.");
    }

    public Task<CoreConfigurationSaveResult> SaveConfigurationAsync(
        string text,
        string etag,
        CancellationToken cancellationToken = default,
        long? expectedSession = null)
    {
        if (string.IsNullOrWhiteSpace(etag))
        {
            throw new ArgumentException("A configuration ETag is required.", nameof(etag));
        }

        return SendJsonAsync<CoreConfigurationSaveResult>(
            HttpMethod.Put,
            "api/v1/config",
            new ConfigurationTextRequest(text),
            etag,
            cancellationToken,
            expectedSession);
    }

    public async IAsyncEnumerable<CoreEvent> ReadEventsAsync(
        string? lastEventId,
        Action? onConnected = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        HttpRequestMessage request;
        CancellationTokenSource session;
        lock (_connectionLock)
        {
            request = CreateRequest(HttpMethod.Get, "api/v1/events", null, null);
            session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCancellation.Token);
        }
        using var ownedRequest = request;
        using var ownedSession = session;
        cancellationToken = session.Token;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (!string.IsNullOrWhiteSpace(lastEventId))
        {
            request.Headers.TryAddWithoutValidation("Last-Event-ID", lastEventId);
        }

        using var headers = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headers.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            headers.Token);
        headers.CancelAfter(Timeout.InfiniteTimeSpan);
        await EnsureSuccessAsync(response, cancellationToken);
        onConnected?.Invoke();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        string? eventId = null;
        var eventType = "message";
        var data = new StringBuilder();
        var hasData = false;
        var dataOverflow = false;

        await foreach (var line in ReadSseLinesAsync(reader, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.Length == 0)
            {
                if (hasData)
                {
                    yield return new CoreEvent(
                        eventId,
                        eventType,
                        dataOverflow ? "[event payload omitted: over 256 KiB]" : data.ToString(0, data.Length - 1),
                        DateTimeOffset.UtcNow);
                }

                eventId = null;
                eventType = "message";
                data.Clear();
                hasData = false;
                dataOverflow = false;
                continue;
            }

            if (line[0] == ':')
            {
                continue;
            }

            var separator = line.IndexOf(':');
            var field = separator < 0 ? line : line[..separator];
            var value = separator < 0 ? string.Empty : line[(separator + 1)..];
            if (value.StartsWith(' '))
            {
                value = value[1..];
            }

            switch (field)
            {
                case "id" when value.Length <= 20 &&
                    (value.Length == 0 || (value.All(char.IsAsciiDigit) && ulong.TryParse(value, out _))):
                    eventId = value;
                    break;
                case "event":
                    eventType = value.Length is > 0 and <= 128 &&
                        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') ? value : "message";
                    break;
                case "data":
                    hasData = true;
                    if (!dataOverflow && data.Length + value.Length + 1 <= 256 * 1024)
                    {
                        data.Append(value).Append('\n');
                    }
                    else
                    {
                        dataOverflow = true;
                    }
                    break;
            }
        }

        if (hasData)
        {
            yield return new CoreEvent(
                eventId,
                eventType,
                dataOverflow ? "[event payload omitted: over 256 KiB]" : data.ToString(0, data.Length - 1),
                DateTimeOffset.UtcNow);
        }
    }

    private static async IAsyncEnumerable<string> ReadSseLinesAsync(
        StreamReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        var skipLineFeed = false;
        int count;
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            idle.CancelAfter(TimeSpan.FromSeconds(45));
            count = await reader.ReadAsync(buffer.AsMemory(), idle.Token);
            if (count == 0) break;
            for (var index = 0; index < count; index++)
            {
                var character = buffer[index];
                if (skipLineFeed && character == '\n') { skipLineFeed = false; continue; }
                skipLineFeed = false;
                if (character is '\r' or '\n')
                {
                    var complete = line.ToString();
                    line.Clear();
                    skipLineFeed = character == '\r';
                    yield return complete;
                }
                else
                {
                    if (line.Length >= 256 * 1024) throw new InvalidDataException("A Core event stream line exceeded 256 KiB.");
                    line.Append(character);
                }
            }
        }
        if (line.Length != 0) yield return line.ToString();
    }

    private async Task<T> SendJsonAsync<T>(
        HttpMethod method,
        string path,
        object? body,
        string? ifMatch,
        CancellationToken cancellationToken,
        long? expectedSession = null)
    {
        var version = expectedSession ?? ConnectionVersion;
        using var response = await SendAsync(method, path, body, ifMatch, cancellationToken, version);
        await EnsureSuccessAsync(response, cancellationToken);
        var result = (T?)await response.Content.ReadFromJsonAsync(typeof(T), CoreJsonContext.Default, cancellationToken)
            ?? throw new InvalidDataException($"Core returned an empty response for {path}.");
        if (version != ConnectionVersion)
            throw new OperationCanceledException("The Core connection changed while reading the response.");
        return result;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        string? ifMatch,
        CancellationToken cancellationToken,
        long? expectedSession = null)
    {
        HttpRequestMessage request;
        CancellationTokenSource timeout;
        long version;
        lock (_connectionLock)
        {
            version = _connectionVersion;
            if (expectedSession is not null && expectedSession != version)
                throw new InvalidOperationException("The Core connection changed. Reload before continuing.");
            request = CreateRequest(method, path, body, ifMatch);
            timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCancellation.Token);
        }
        using var ownedRequest = request;
        using var ownedTimeout = timeout;
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseContentRead,
            timeout.Token);
        if (version != ConnectionVersion)
        {
            response.Dispose();
            throw new OperationCanceledException("The Core connection changed while the request was in progress.");
        }
        return response;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body, string? ifMatch)
    {
        Uri endpoint;
        string token;
        lock (_connectionLock)
        {
            endpoint = _endpoint ?? throw new InvalidOperationException("Connect to a Core instance first.");
            token = _adminToken ?? throw new InvalidOperationException("An admin token is required.");
        }

        var request = new HttpRequestMessage(method, new Uri(endpoint, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(ifMatch))
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (body is not null)
        {
            var typeInfo = CoreJsonContext.Default.GetTypeInfo(body.GetType())
                ?? throw new InvalidOperationException($"Missing CoreJsonContext registration for {body.GetType().FullName}.");
            request.Content = JsonContent.Create(body, typeInfo);
        }

        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        await LoadIntoBufferBoundedAsync(response.Content, 64 * 1024, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var code = "HTTP_ERROR";
        var message = response.ReasonPhrase ?? "Core request failed.";
        try
        {
            var envelope = JsonSerializer.Deserialize(body, CoreJsonContext.Default.CoreErrorEnvelope);
            if (envelope?.Error is not null)
            {
                if (!string.IsNullOrWhiteSpace(envelope.Error.Code)) code = envelope.Error.Code;
                var diagnostic = envelope.Error.Message;
                if (!string.IsNullOrWhiteSpace(diagnostic))
                    message = diagnostic.Length <= 2048 ? diagnostic : diagnostic[..2048];
            }
        }
        catch (JsonException)
        {
            // A proxy response is not a Core diagnostic and can contain private
            // request details. Keep its status without exposing the raw body.
        }

        throw new CoreApiException(response.StatusCode, code, message);
    }

    internal static Task LoadIntoBufferBoundedAsync(HttpContent content, long maxBufferSize, CancellationToken cancellationToken) =>
        content.LoadIntoBufferAsync(maxBufferSize).WaitAsync(cancellationToken);

    public Task<ServerGroupsResponse> GetGroupsAsync(CancellationToken cancellationToken = default) =>
        SendJsonAsync<ServerGroupsResponse>(HttpMethod.Get, "api/v1/groups", null, null, cancellationToken);

    public Task<BlacklistResponse> ListBlacklistAsync(string groupId, int limit = 100, int offset = 0, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BlacklistResponse>(HttpMethod.Get, $"api/v1/groups/{ManagementSegment(groupId)}/blacklist?limit={limit}&offset={offset}", null, null, cancellationToken);

    public Task<BlacklistEntry> AddBlacklistAsync(string groupId, BlacklistAddRequest body, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BlacklistEntry>(HttpMethod.Post, $"api/v1/groups/{ManagementSegment(groupId)}/blacklist", body, null, cancellationToken);

    public async Task RemoveBlacklistAsync(string groupId, string playerName, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"api/v1/groups/{ManagementSegment(groupId)}/blacklist/{ManagementSegment(playerName)}", null, null, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public Task<CommandDiagnosticsResponse> DiagnoseGroupCommandsAsync(string groupId, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CommandDiagnosticsResponse>(HttpMethod.Get, $"api/v1/groups/{ManagementSegment(groupId)}/commands/diagnose", null, null, cancellationToken);

    public Task<CommandSimulationResult> SimulateGroupCommandAsync(string groupId, CommandSimulationRequest body, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CommandSimulationResult>(HttpMethod.Post, $"api/v1/groups/{ManagementSegment(groupId)}/commands/simulate", body, null, cancellationToken);

    public Task<DatabaseStatus> GetDatabaseStatusAsync(CancellationToken cancellationToken = default) =>
        SendJsonAsync<DatabaseStatus>(HttpMethod.Get, "api/v1/database", null, null, cancellationToken);

    public Task<DatabaseTestResult> TestDatabaseConnectionAsync(DatabaseConfigPayload body, CancellationToken cancellationToken = default) =>
        SendJsonAsync<DatabaseTestResult>(HttpMethod.Post, "api/v1/database/test", body, null, cancellationToken);
}
