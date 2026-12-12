using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed partial class CoreApiClient
{
    public Task<BrowserState> GetBrowserStateAsync(long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserState>(HttpMethod.Get, "api/v1/rendering/browser", null, null, cancellationToken, expectedSession);

    public Task<BrowserVersions> GetBrowserVersionsAsync(string source, long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserVersions>(
            HttpMethod.Get,
            "api/v1/rendering/browser/versions?source=" + Uri.EscapeDataString(source),
            null,
            null,
            cancellationToken,
            expectedSession);

    public Task<BrowserState> StartBrowserDownloadAsync(BrowserDownloadRequest body, long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserState>(HttpMethod.Post, "api/v1/rendering/browser/download", body, null, cancellationToken, expectedSession);

    public Task<BrowserState> CancelBrowserDownloadAsync(long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserState>(HttpMethod.Post, "api/v1/rendering/browser/cancel", new EmptyObjectRequest(), null, cancellationToken, expectedSession);

    public Task<BrowserProbeResult> ProbeBrowserAsync(string browserPath, long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserProbeResult>(HttpMethod.Post, "api/v1/rendering/browser/probe", new BrowserProbeRequest(browserPath), null, cancellationToken, expectedSession);

    public async Task<System.Text.Json.JsonElement?> ApplyBrowserAsync(
        string browserPath, string browserVersion, string revision, long expectedSession, CancellationToken cancellationToken = default)
    {
        return await ManagementRequestAsync(
            HttpMethod.Post,
            "api/v1/rendering/browser/apply",
            expectedSession,
            new BrowserApplyRequest(browserPath, browserVersion),
            revision,
            cancellationToken: cancellationToken);
    }

    public Task<BrowserState> UninstallBrowserAsync(long expectedSession, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BrowserState>(HttpMethod.Delete, "api/v1/rendering/browser", null, null, cancellationToken, expectedSession);
}
