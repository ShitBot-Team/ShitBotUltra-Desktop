using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed partial class CoreApiClient
{
    public const string ClientHeaderName = "X-SBU-Client";
    public const string ClientHeaderValue = "sbu-desktop";
    private static readonly JsonSerializerOptions JsonOptions = CoreJsonContext.Default.Options;

    private readonly HttpClient _httpClient;
    private readonly object _connectionLock = new();
    private readonly SemaphoreSlim _tokenRefreshLock = new(1, 1);
    private Uri? _endpoint;
    private string? _adminToken;
    private bool _sessionAuthorized;
    private bool _allowLocalTokenReload;
    private long _connectionVersion;
    private CancellationTokenSource _sessionCancellation = new();
    internal string? LocalConfigDirectoryOverride { get; set; }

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
                return _sessionAuthorized && _endpoint is not null
                    && (_endpoint.IsLoopback || !string.IsNullOrEmpty(_adminToken));
            }
        }
    }

    public void Configure(Uri endpoint, string? adminToken, bool allowLocalTokenReload = false)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var normalizedEndpoint = CoreEndpoint.Parse(endpoint.AbsoluteUri);
        var normalizedToken = string.IsNullOrWhiteSpace(adminToken) ? null : adminToken.Trim();
        if (normalizedToken is null)
        {
            if (!normalizedEndpoint.IsLoopback)
                throw new ArgumentException("An admin token is required.", nameof(adminToken));
        }
        else
        {
            var tokenBytes = Encoding.UTF8.GetByteCount(normalizedToken);
            if (tokenBytes is < 8 or > 4096
                || normalizedToken.Contains('\r')
                || normalizedToken.Contains('\n')
                || normalizedToken.Contains('\0'))
            {
                throw new ArgumentException("The admin token must contain 8-4096 UTF-8 bytes and no control separators.", nameof(adminToken));
            }
        }

        CancellationTokenSource previous;
        lock (_connectionLock)
        {
            previous = _sessionCancellation;
            _sessionCancellation = new CancellationTokenSource();
            _endpoint = normalizedEndpoint;
            _adminToken = normalizedToken;
            _sessionAuthorized = true;
            _allowLocalTokenReload = allowLocalTokenReload && normalizedEndpoint.IsLoopback;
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
            _sessionAuthorized = false;
            _allowLocalTokenReload = false;
            _connectionVersion++;
        }
        previous.Cancel();
        previous.Dispose();
    }

    /// <summary>
    /// Reloads the shared local admin token from disk when a loopback request hits
    /// HTTP 401 (e.g., after rotating the token in WebUI) without bumping
    /// ConnectionVersion or invalidating active Desktop drafts.
    /// </summary>
    public async Task<bool> TryRefreshLoopbackTokenAsync(string failedToken, CancellationToken cancellationToken = default)
    {
        Uri? endpoint;
        lock (_connectionLock)
        {
            endpoint = _endpoint;
            if (endpoint is null || !endpoint.IsLoopback || !_allowLocalTokenReload)
                return false;
            if (!string.IsNullOrEmpty(_adminToken) && !string.Equals(_adminToken, failedToken, StringComparison.Ordinal))
                return true;
        }

        await _tokenRefreshLock.WaitAsync(cancellationToken);
        try
        {
            lock (_connectionLock)
            {
                if (_endpoint is null || !_endpoint.IsLoopback || !_allowLocalTokenReload)
                    return false;
                if (!string.IsNullOrEmpty(_adminToken) && !string.Equals(_adminToken, failedToken, StringComparison.Ordinal))
                    return true;
            }

            var directory = LocalConfigDirectoryOverride ?? CorePaths.GetDefaultConfigDirectory();
            string? fresh = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    fresh = await CoreCredentialReader.TryReadAdminTokenAsync(directory, cancellationToken);
                    if (!string.IsNullOrEmpty(fresh) && !string.Equals(fresh, failedToken, StringComparison.Ordinal))
                        break;
                }
                catch (IOException) when (attempt < 2)
                {
                }
                if (attempt < 2) await Task.Delay(30, cancellationToken);
            }

            if (string.IsNullOrEmpty(fresh) || string.Equals(fresh, failedToken, StringComparison.Ordinal))
                return false;

            lock (_connectionLock)
            {
                if (_endpoint is null || !Equals(_endpoint, endpoint) || !_allowLocalTokenReload)
                    return false;
                _adminToken = fresh;
                return true;
            }
        }
        finally
        {
            _tokenRefreshLock.Release();
        }
    }

    public async Task<bool> ProbeAsync(Uri endpoint, CancellationToken cancellationToken = default)
    {
        var normalizedEndpoint = CoreEndpoint.Parse(endpoint.AbsoluteUri);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(normalizedEndpoint, "api/v1/status"));
        request.Headers.TryAddWithoutValidation(ClientHeaderName, ClientHeaderValue);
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
        bool allowReload;
        lock (_connectionLock)
        {
            endpoint = _endpoint ?? throw new InvalidOperationException("Connect to a Core instance first.");
            allowReload = _allowLocalTokenReload;
        }
        var result = await SendJsonAsync<AdminTokenChangeResult>(
            HttpMethod.Put,
            "api/v1/admin-token",
            new AdminTokenChangeRequest(newToken, generate),
            null,
            cancellationToken);
        if (string.IsNullOrWhiteSpace(result.Token))
            throw new InvalidDataException("Core did not return the updated admin token.");
        Configure(endpoint, result.Token, allowReload);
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

    private async Task<ClientWebSocket> ConnectWebSocketWithRefreshAsync(Uri wsUri, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            Uri endpoint;
            string? token;
            lock (_connectionLock)
            {
                if (!_sessionAuthorized || _endpoint is null)
                    throw new InvalidOperationException("Connect to a Core instance first.");
                endpoint = _endpoint;
                token = _adminToken;
            }
            if (!endpoint.IsLoopback && string.IsNullOrEmpty(token))
                throw new InvalidOperationException("An admin token is required.");

            var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader(ClientHeaderName, ClientHeaderValue);
            if (!string.IsNullOrEmpty(token))
                socket.Options.SetRequestHeader("Authorization", $"Bearer {token}");
            socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            socket.Options.CollectHttpResponseDetails = true;

            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                await socket.ConnectAsync(wsUri, connectTimeout.Token);
                return socket;
            }
            catch (WebSocketException) when (socket.HttpStatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                socket.Dispose();
                if (!await TryRefreshLoopbackTokenAsync(token ?? string.Empty, cancellationToken))
                    throw new CoreApiException(HttpStatusCode.Unauthorized, "UNAUTHORIZED", "Core authentication rejected.");
            }
            catch (WebSocketException) when (socket.HttpStatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                var status = socket.HttpStatusCode;
                socket.Dispose();
                throw new CoreApiException(status, "UNAUTHORIZED", "Core authentication rejected.");
            }
            catch (WebSocketException ex) when (socket.HttpStatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
            {
                socket.Dispose();
                throw new NotSupportedException("Core WebSocket endpoint is unavailable.", ex);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        throw new CoreApiException(HttpStatusCode.Unauthorized, "UNAUTHORIZED", "Core authentication rejected.");
    }

    public async IAsyncEnumerable<CoreEvent> ReadEventsWebSocketAsync(
        string? lastEventId,
        Action? onConnected = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Uri wsUri;
        CancellationTokenSource session;
        lock (_connectionLock)
        {
            if (!_sessionAuthorized || _endpoint is null)
                throw new InvalidOperationException("Connect to a Core instance first.");
            if (!_endpoint.IsLoopback && string.IsNullOrEmpty(_adminToken))
                throw new InvalidOperationException("An admin token is required.");
            wsUri = CoreEndpoint.BuildWebSocketUri(_endpoint, lastEventId);
            session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCancellation.Token);
        }

        using var ownedSession = session;
        var ct = session.Token;
        using var socket = await ConnectWebSocketWithRefreshAsync(wsUri, ct);

        var buffer = new byte[8192];
        using var messageBuffer = new MemoryStream();
        var connectedSignaled = false;

        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            messageBuffer.SetLength(0);
            ValueWebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer.AsMemory(), ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    yield break;
                }
                if (messageBuffer.Length + result.Count > 256 * 1024)
                    throw new InvalidDataException("A Core WebSocket message exceeded 256 KiB.");
                if (result.Count > 0)
                    messageBuffer.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text || messageBuffer.Length == 0)
                continue;

            CoreEvent? parsed = null;
            var isConnectedHandshake = false;
            var isPong = false;
            try
            {
                using var doc = JsonDocument.Parse(messageBuffer.GetBuffer().AsMemory(0, (int)messageBuffer.Length));
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    var type = root.TryGetProperty("type", out var tProp) && tProp.ValueKind == JsonValueKind.String
                        ? tProp.GetString() ?? "message"
                        : "message";
                    if (type == "connected")
                    {
                        isConnectedHandshake = true;
                    }
                    else if (type == "pong")
                    {
                        isPong = true;
                    }
                    else
                    {
                        string? id = null;
                        if (root.TryGetProperty("id", out var idProp))
                        {
                            if (idProp.ValueKind == JsonValueKind.Number && idProp.TryGetUInt64(out var num) && num > 0)
                                id = num.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            else if (idProp.ValueKind == JsonValueKind.String)
                                id = idProp.GetString();
                        }
                        var dataJson = root.TryGetProperty("data", out var dataProp)
                            ? dataProp.GetRawText()
                            : "{}";
                        parsed = new CoreEvent(id, type, dataJson, DateTimeOffset.UtcNow);
                    }
                }
            }
            catch (JsonException)
            {
                continue;
            }

            if (isConnectedHandshake)
            {
                if (!connectedSignaled)
                {
                    connectedSignaled = true;
                    onConnected?.Invoke();
                }
                continue;
            }
            if (isPong) continue;
            if (!connectedSignaled)
            {
                connectedSignaled = true;
                onConnected?.Invoke();
            }
            if (parsed is not null)
                yield return parsed;
        }
    }

    private async Task<HttpResponseMessage> OpenSseResponseWithRefreshAsync(string? lastEventId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            HttpRequestMessage request;
            string usedToken;
            lock (_connectionLock)
            {
                request = CreateRequest(HttpMethod.Get, "api/v1/events", null, null, out usedToken);
            }
            using var ownedRequest = request;
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            if (!string.IsNullOrWhiteSpace(lastEventId))
            {
                request.Headers.TryAddWithoutValidation("Last-Event-ID", lastEventId);
            }

            using var headers = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            headers.CancelAfter(TimeSpan.FromSeconds(20));
            var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                headers.Token);
            headers.CancelAfter(Timeout.InfiniteTimeSpan);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 &&
                await TryRefreshLoopbackTokenAsync(usedToken, cancellationToken))
            {
                response.Dispose();
                continue;
            }
            try
            {
                await EnsureSuccessAsync(response, cancellationToken);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        throw new CoreApiException(HttpStatusCode.Unauthorized, "UNAUTHORIZED", "Core authentication rejected.");
    }

    public async IAsyncEnumerable<CoreEvent> ReadEventsAsync(
        string? lastEventId,
        Action? onConnected = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        CancellationTokenSource session;
        lock (_connectionLock)
        {
            session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCancellation.Token);
        }
        using var ownedSession = session;
        cancellationToken = session.Token;
        using var response = await OpenSseResponseWithRefreshAsync(lastEventId, cancellationToken);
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
        for (var attempt = 0; attempt < 2; attempt++)
        {
            HttpRequestMessage request;
            CancellationTokenSource timeout;
            string usedToken;
            long version;
            lock (_connectionLock)
            {
                version = _connectionVersion;
                if (expectedSession is not null && expectedSession != version)
                    throw new InvalidOperationException("The Core connection changed. Reload before continuing.");
                request = CreateRequest(method, path, body, ifMatch, out usedToken);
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
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 &&
                await TryRefreshLoopbackTokenAsync(usedToken, timeout.Token))
            {
                response.Dispose();
                continue;
            }
            return response;
        }
        throw new InvalidOperationException("Unreachable.");
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body, string? ifMatch) =>
        CreateRequest(method, path, body, ifMatch, out _);

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body, string? ifMatch, out string usedToken)
    {
        Uri endpoint;
        string? token;
        lock (_connectionLock)
        {
            if (!_sessionAuthorized || _endpoint is null)
                throw new InvalidOperationException("Connect to a Core instance first.");
            endpoint = _endpoint;
            token = _adminToken;
        }
        if (!endpoint.IsLoopback && string.IsNullOrEmpty(token))
            throw new InvalidOperationException("An admin token is required.");
        usedToken = token ?? string.Empty;

        var request = new HttpRequestMessage(method, new Uri(endpoint, path));
        request.Headers.TryAddWithoutValidation(ClientHeaderName, ClientHeaderValue);
        if (!string.IsNullOrEmpty(token))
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

    public Task<QQOfficialBindTask> CreateQQOfficialBindTaskAsync(CancellationToken cancellationToken = default) =>
        SendJsonAsync<QQOfficialBindTask>(HttpMethod.Post, "api/v1/qq-official/bind-tasks", new EmptyObjectRequest(), null, cancellationToken);

    public Task<QQOfficialBindPollResult> PollQQOfficialBindTaskAsync(string id, CancellationToken cancellationToken = default) =>
        SendJsonAsync<QQOfficialBindPollResult>(HttpMethod.Post, $"api/v1/qq-official/bind-tasks/{ManagementSegment(id)}/poll", new EmptyObjectRequest(), null, cancellationToken);

    public Task<byte[]> GetQQOfficialBindQrPngAsync(string id, CancellationToken cancellationToken = default) =>
        GetBytesAsync($"api/v1/qq-official/bind-tasks/{ManagementSegment(id)}/qr.png", 256 * 1024, cancellationToken);

    public async Task DeleteQQOfficialBindTaskAsync(string id, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"api/v1/qq-official/bind-tasks/{ManagementSegment(id)}", null, null, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    public async Task<byte[]> GetBytesAsync(string path, long maxBytes, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, null, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        await LoadIntoBufferBoundedAsync(response.Content, maxBytes, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task<NetworkAccessSnapshot> GetNetworkAccessAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Get, "api/v1/http/network-access", null, null, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var state = await response.Content.ReadFromJsonAsync(
            CoreJsonContext.Default.NetworkAccessState,
            cancellationToken) ?? throw new InvalidDataException("Core returned an empty network access state.");
        var etag = response.Headers.ETag?.ToString() ?? string.Empty;
        return new NetworkAccessSnapshot(state, etag);
    }

    public async Task<NetworkAccessSnapshot> UpdateNetworkAccessAsync(
        NetworkAccessUpdateRequest body,
        string? etag = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        Uri? endpoint;
        bool allowReload;
        lock (_connectionLock)
        {
            endpoint = _endpoint;
            allowReload = _allowLocalTokenReload;
        }
        using var response = await SendAsync(
            HttpMethod.Put,
            "api/v1/http/network-access",
            body,
            string.IsNullOrWhiteSpace(etag) ? null : etag,
            cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var state = await response.Content.ReadFromJsonAsync(
            CoreJsonContext.Default.NetworkAccessState,
            cancellationToken) ?? throw new InvalidDataException("Core returned an empty network access state.");
        if (!string.IsNullOrWhiteSpace(body.NewToken) && endpoint is not null)
            Configure(endpoint, body.NewToken.Trim(), allowReload);
        var nextEtag = response.Headers.ETag?.ToString() ?? string.Empty;
        return new NetworkAccessSnapshot(state, nextEtag);
    }

    public Task<CoreChangelogResponse> GetUpdateChangelogAsync(
        string? fromVersion = null,
        string? toVersion = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(fromVersion))
            query.Add("from=" + Uri.EscapeDataString(fromVersion.Trim()));
        if (!string.IsNullOrWhiteSpace(toVersion))
            query.Add("to=" + Uri.EscapeDataString(toVersion.Trim()));
        var path = query.Count == 0
            ? "api/v1/updates/changelog"
            : "api/v1/updates/changelog?" + string.Join("&", query);
        return SendJsonAsync<CoreChangelogResponse>(HttpMethod.Get, path, null, null, cancellationToken);
    }

    public async Task<HostUpdateState> GetHostUpdatesAsync(long session, CancellationToken cancellationToken = default)
    {
        var json = await ManagementRequestAsync(HttpMethod.Get, "api/v1/updates", session, cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Core returned no update state.");
        return json.Deserialize(CoreJsonContext.Default.HostUpdateState)
            ?? throw new InvalidDataException("Core returned no update state.");
    }

    public async Task<HostUpdateState> CheckHostUpdatesAsync(long session, CancellationToken cancellationToken = default)
    {
        var json = await ManagementRequestAsync(HttpMethod.Post, "api/v1/updates/check", session, cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Core returned no update state.");
        return json.Deserialize(CoreJsonContext.Default.HostUpdateState)
            ?? throw new InvalidDataException("Core returned no update state.");
    }

    public async Task<HostUpdateState> InstallHostUpdateAsync(long session, UpdateInstallRequest body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        var json = await ManagementRequestAsync(HttpMethod.Post, "api/v1/updates/install", session, body, cancellationToken: cancellationToken)
            ?? throw new InvalidDataException("Core returned no update state.");
        return json.Deserialize(CoreJsonContext.Default.HostUpdateState)
            ?? throw new InvalidDataException("Core returned no update state.");
    }

    public Task<PasswordResetListResponse> ListPasswordResetsAsync(
        string? networkId = null,
        string? playerName = null,
        int limit = 100,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>(4) { $"limit={limit}", $"offset={offset}" };
        if (!string.IsNullOrWhiteSpace(networkId))
            query.Add("network_id=" + Uri.EscapeDataString(networkId.Trim()));
        if (!string.IsNullOrWhiteSpace(playerName))
            query.Add("player_name=" + Uri.EscapeDataString(playerName.Trim()));
        return SendJsonAsync<PasswordResetListResponse>(
            HttpMethod.Get,
            "api/v1/password-resets?" + string.Join("&", query),
            null,
            null,
            cancellationToken);
    }

    public Task<PasswordResetOutcome> TriggerPasswordResetAsync(
        PasswordResetTriggerRequest body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        return SendJsonAsync<PasswordResetOutcome>(
            HttpMethod.Post,
            "api/v1/password-resets",
            body,
            null,
            cancellationToken);
    }

    public Task<PasswordResetTestSmtpResult> TestPasswordResetSmtpAsync(
        PasswordResetTestSmtpRequest body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        return SendJsonAsync<PasswordResetTestSmtpResult>(
            HttpMethod.Post,
            "api/v1/password-resets/test-smtp",
            body,
            null,
            cancellationToken);
    }

    public Task<PasswordResetEmailsResponse> ListPasswordResetEmailsAsync(
        string? networkId = null,
        int limit = 100,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>(3) { $"limit={limit}", $"offset={offset}" };
        if (!string.IsNullOrWhiteSpace(networkId))
            query.Add("network_id=" + Uri.EscapeDataString(networkId.Trim()));
        return SendJsonAsync<PasswordResetEmailsResponse>(
            HttpMethod.Get,
            "api/v1/password-resets/emails?" + string.Join("&", query),
            null,
            null,
            cancellationToken);
    }

    public Task<SetPlayerRecoveryEmailResult> SetPasswordResetEmailAsync(
        SetPlayerRecoveryEmailRequest body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        return SendJsonAsync<SetPlayerRecoveryEmailResult>(
            HttpMethod.Put,
            "api/v1/password-resets/emails",
            body,
            null,
            cancellationToken);
    }
}
