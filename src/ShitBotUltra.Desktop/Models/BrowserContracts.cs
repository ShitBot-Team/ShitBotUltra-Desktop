using System.Text.Json.Serialization;

namespace shitbotteam.ultra.desktop.Models;

public sealed record BrowserSourceInfo
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("recommended")]
    public bool Recommended { get; init; }
}

public sealed record ManagedBrowserInfo
{
    [JsonPropertyName("installed")]
    public bool Installed { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("channel")]
    public string? Channel { get; init; }

    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("source")]
    public string? Source { get; init; }

    [JsonPropertyName("executable")]
    public string? Executable { get; init; }

    [JsonPropertyName("resolved_executable")]
    public string? ResolvedExecutable { get; init; }

    [JsonPropertyName("browser_version")]
    public string? BrowserVersion { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("installed_at")]
    public DateTimeOffset? InstalledAt { get; init; }
}

public sealed record BrowserTaskState
{
    [JsonPropertyName("phase")]
    public string Phase { get; init; } = "idle";

    [JsonPropertyName("source")]
    public string? Source { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("channel")]
    public string? Channel { get; init; }

    [JsonPropertyName("download_url")]
    public string? DownloadUrl { get; init; }

    [JsonPropertyName("downloaded_bytes")]
    public long DownloadedBytes { get; init; }

    [JsonPropertyName("total_bytes")]
    public long TotalBytes { get; init; }

    [JsonPropertyName("progress")]
    public double Progress { get; init; }

    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("error")]
    public string? Error { get; init; }

    [JsonPropertyName("updated_at")]
    public DateTimeOffset? UpdatedAt { get; init; }
}

public sealed record BrowserState
{
    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("supported")]
    public bool Supported { get; init; }

    [JsonPropertyName("runtime_enabled")]
    public bool RuntimeEnabled { get; init; }

    [JsonPropertyName("runtime_browser_path")]
    public string? RuntimeBrowserPath { get; init; }

    [JsonPropertyName("runtime_browser_version")]
    public string? RuntimeBrowserVersion { get; init; }

    [JsonPropertyName("configured_browser_path")]
    public string? ConfiguredBrowserPath { get; init; }

    [JsonPropertyName("configured_browser_version")]
    public string? ConfiguredBrowserVersion { get; init; }

    [JsonPropertyName("managed")]
    public ManagedBrowserInfo Managed { get; init; } = new();

    [JsonPropertyName("task")]
    public BrowserTaskState Task { get; init; } = new();

    [JsonPropertyName("sources")]
    public List<BrowserSourceInfo> Sources { get; init; } = [];
}

public sealed record BrowserVersionItem
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("channel")]
    public string? Channel { get; init; }

    [JsonPropertyName("revision")]
    public string? Revision { get; init; }

    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; init; } = string.Empty;

    [JsonPropertyName("recommended")]
    public bool Recommended { get; init; }
}

public sealed record BrowserVersions
{
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("supported")]
    public bool Supported { get; init; }

    [JsonPropertyName("fetched_at")]
    public DateTimeOffset FetchedAt { get; init; }

    [JsonPropertyName("items")]
    public List<BrowserVersionItem> Items { get; init; } = [];
}

public sealed record BrowserProbeResult
{
    [JsonPropertyName("executable")]
    public string Executable { get; init; } = string.Empty;

    [JsonPropertyName("resolved_path")]
    public string ResolvedPath { get; init; } = string.Empty;

    [JsonPropertyName("product")]
    public string Product { get; init; } = string.Empty;

    [JsonPropertyName("revision")]
    public string? Revision { get; init; }

    [JsonPropertyName("user_agent")]
    public string? UserAgent { get; init; }

    [JsonPropertyName("js_version")]
    public string? JsVersion { get; init; }
}

public sealed record BrowserDownloadRequest(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("channel")] string Channel,
    [property: JsonPropertyName("download_url")] string DownloadUrl,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("apply")] bool Apply);

public sealed record BrowserApplyRequest(
    [property: JsonPropertyName("browser_path")] string BrowserPath,
    [property: JsonPropertyName("browser_version")] string BrowserVersion);

public sealed record BrowserVersionOption(string Version, string Channel, string Label);
