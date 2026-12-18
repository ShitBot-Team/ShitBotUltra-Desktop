using System.Text.Json.Serialization;

namespace shitbotteam.ultra.desktop.Models;

public sealed record DesktopReleaseAsset(string Name, long Size, Uri DownloadUrl, string Sha256);

public sealed record ReleaseChangelogEntry(
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("notes")] string Notes,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt);

public sealed record PendingWhatsChanged(
    [property: JsonPropertyName("previous_version")] string PreviousVersion,
    [property: JsonPropertyName("target_version")] string TargetVersion,
    [property: JsonPropertyName("entries")] IReadOnlyList<ReleaseChangelogEntry> Entries);

public sealed record DesktopReleaseCandidate(
    string Version, string Notes, Uri ReleaseUrl, string RuntimeIdentifier,
    string Distribution, DesktopReleaseAsset Asset, bool IsNewer = true,
    IReadOnlyList<ReleaseChangelogEntry>? Changelog = null);

public sealed record DesktopInstallation(
    string Version, string RuntimeIdentifier, string Distribution, string Directory,
    string ManifestPath);

public sealed record DesktopPayloadFile(string Path, long Size, string Sha256);

public sealed record DesktopStagedUpdate(
    DesktopReleaseCandidate Release, string Directory, string PayloadDirectory,
    string PackagePath, IReadOnlyList<DesktopPayloadFile> Files, string Prerequisites);

public sealed record DesktopUpdateProgress(string Stage, long Received, long Total)
{
    public double Percentage => Total > 0 ? Math.Clamp(100d * Received / Total, 0, 100) : 0;
}
