using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed partial class CoreApiClient
{
    // Management operations use a bounded response and cover both headers and body
    // with the timeout. expectedSession prevents applying an old UI draft to a
    // newly selected Core, even if the connection changes between UI operations.
    public async Task<JsonElement?> ManagementRequestAsync(
        HttpMethod method, string path, long expectedSession, object? body = null,
        string? revision = null, string? uploadPath = null, CancellationToken cancellationToken = default)
    {
        if (!path.StartsWith("api/v1/", StringComparison.Ordinal) || path.Contains('\\'))
            throw new ArgumentException("Invalid management API path.", nameof(path));
        if (revision is not null && (revision.Length == 0 || revision.Any(c =>
            !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_' && c != '.')))
            throw new ArgumentException("Invalid Core revision.", nameof(revision));

        for (var attempt = 0; attempt < 2; attempt++)
        {
            HttpRequestMessage request;
            CancellationTokenSource timeout;
            string usedToken;
            lock (_connectionLock)
            {
                if (_connectionVersion != expectedSession)
                    throw new InvalidOperationException("The Core connection changed. Reload before continuing.");
                request = CreateRequest(method, path, body, revision is null ? null : $"\"{revision}\"", out usedToken);
                timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _sessionCancellation.Token);
            }
            using var ownedTimeout = timeout;
            timeout.CancelAfter(TimeSpan.FromSeconds(150));

            using (request)
            {
                if (uploadPath is not null)
                {
                    if (body is not null) throw new ArgumentException("An upload cannot also contain JSON.");
                    var stream = new FileStream(uploadPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                        64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
                    if (stream.Length > 64L * 1024 * 1024)
                    {
                        stream.Dispose();
                        throw new InvalidDataException("The selected file exceeds Core's 64 MiB upload limit.");
                    }
                    request.Content = new StreamContent(stream);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(
                        path is "api/v1/plugins" or "api/v1/templates" ? "application/zip" : "application/octet-stream");
                }

                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 &&
                    await TryRefreshLoopbackTokenAsync(usedToken, timeout.Token))
                {
                    continue;
                }
                await LoadIntoBufferBoundedAsync(response.Content, 64L * 1024 * 1024, timeout.Token);
                await EnsureSuccessAsync(response, timeout.Token);
                if (ConnectionVersion != expectedSession)
                    throw new InvalidOperationException("The connection changed while the request was in progress. Refresh the previous Core to confirm its state.");
                if (response.StatusCode == HttpStatusCode.NoContent) return null;
                var result = await response.Content.ReadFromJsonAsync(CoreJsonContext.Default.JsonElement, timeout.Token);
                if (ConnectionVersion != expectedSession)
                    throw new OperationCanceledException("The Core connection changed while reading the response.");
                return result;
            }
        }
        throw new InvalidOperationException("Unreachable.");
    }

    public async Task<(string Revision, JsonObject Config, bool RestartRequired)> GetConfigSectionsAsync(
        CancellationToken cancellationToken = default)
    {
        var session = ConnectionVersion;
        using var response = await SendAsync(HttpMethod.Get, "api/v1/config/sections", null, null, cancellationToken, session);
        await EnsureSuccessAsync(response, cancellationToken);
        var payload = await response.Content.ReadFromJsonAsync(
            CoreJsonContext.Default.CoreConfigSectionsResponse,
            cancellationToken) ?? throw new InvalidDataException("Core returned no configuration sections.");
        if (session != ConnectionVersion)
            throw new OperationCanceledException("The Core connection changed while reading the response.");
        var etagTag = response.Headers.ETag?.Tag;
        var revision = !string.IsNullOrWhiteSpace(etagTag) ? etagTag.Trim('"') : payload.Revision;
        if (string.IsNullOrWhiteSpace(revision))
            throw new InvalidDataException("Core configuration revision is missing.");
        return (revision, payload.Config ?? new JsonObject(), payload.RestartRequired);
    }

    public async Task<(string Revision, JsonObject Config, bool RestartRequired)> PatchConfigSectionsAsync(
        JsonObject sections,
        string expectedRevision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sections);
        if (string.IsNullOrWhiteSpace(expectedRevision))
            throw new ArgumentException("A configuration revision is required.", nameof(expectedRevision));

        var session = ConnectionVersion;
        var cleanRevision = expectedRevision.Trim().Trim('"');
        var ifMatch = $"\"{cleanRevision}\"";
        using var response = await SendAsync(HttpMethod.Patch, "api/v1/config/sections", sections, ifMatch, cancellationToken, session);
        await EnsureSuccessAsync(response, cancellationToken);
        var payload = await response.Content.ReadFromJsonAsync(
            CoreJsonContext.Default.CoreConfigSectionsResponse,
            cancellationToken) ?? throw new InvalidDataException("Core returned no saved configuration.");
        if (session != ConnectionVersion)
            throw new OperationCanceledException("The Core connection changed while reading the response.");
        var etagTag = response.Headers.ETag?.Tag;
        var revision = !string.IsNullOrWhiteSpace(etagTag) ? etagTag.Trim('"') : payload.Revision;
        if (string.IsNullOrWhiteSpace(revision))
            throw new InvalidDataException("Core configuration revision is missing.");
        return (revision, payload.Config ?? new JsonObject(), payload.RestartRequired);
    }

    public Task<CreateSecretResponse> CreateSecretAsync(
        string name,
        string? value = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A secret name is required.", nameof(name));
        var normalizedValue = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return SendJsonAsync<CreateSecretResponse>(
            HttpMethod.Post,
            "api/v1/secrets",
            new SecretCreateRequest(name.Trim(), normalizedValue),
            null,
            cancellationToken);
    }

    public static string ManagementSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value is "." or ".."
            || value.Contains('/') || value.Contains('\\') || value.Any(char.IsControl))
            throw new ArgumentException("Invalid management resource identifier.");
        return Uri.EscapeDataString(value);
    }
}
