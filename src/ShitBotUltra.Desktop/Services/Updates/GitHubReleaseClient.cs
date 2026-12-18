using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

// This client never shares the Core management HttpClient or its credentials.
public sealed class GitHubReleaseClient : IDisposable
{
    public const long MaximumPackageBytes = 512L * 1024 * 1024;
    public const string DesktopRepository = "ShitBot-Team/ShitBotUltra-Desktop";
    private const string Repository = DesktopRepository;
    private static readonly Regex RepositoryRegex = new("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant);
    private readonly HttpClient _http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false,
        CheckCertificateRevocationList = true,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
    }) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<DesktopReleaseCandidate> LatestAsync(string runtimeIdentifier, string distribution, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var response = await SendAsync(new Uri($"https://api.github.com/repos/{Repository}/releases/latest"), true, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidOperationException("No public stable Desktop release is available yet.");
        EnsureSuccess(response);
        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, 4 * 1024 * 1024, timeout.Token));
        var release = document.RootElement;
        if (Bool(release, "draft") || Bool(release, "prerelease"))
            throw new InvalidDataException("The latest Desktop release must be a published stable release.");
        var version = Text(release, "tag_name");
        if (version.Length is < 1 or > 128 || version.Any(char.IsControl))
            throw new InvalidDataException("The release version is invalid.");
        var expectedName = $"ShitBotUltra.Desktop-{runtimeIdentifier}-{distribution}.zip";
        var assets = release.GetProperty("assets").EnumerateArray().ToArray();
        if (assets.Length > 1000) throw new InvalidDataException("The release has too many assets.");
        var candidates = assets.Where(asset => string.Equals(Text(asset, "name"), expectedName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length != 1)
            throw new InvalidDataException("The release must contain exactly one Desktop package matching this architecture and distribution.");
        var asset = candidates[0];
        var size = asset.GetProperty("size").GetInt64();
        if (size is <= 0 or > MaximumPackageBytes || Text(asset, "state") != "uploaded")
            throw new InvalidDataException("The release asset is incomplete or exceeds the 512 MiB download limit.");
        var name = Text(asset, "name");
        var download = AssetUri(Text(asset, "browser_download_url"), version, name);
        var digest = Text(asset, "digest");
        string sha256;
        if (Regex.IsMatch(digest, "^sha256:[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant)) sha256 = digest[7..].ToLowerInvariant();
        else
        {
            var specific = assets.Where(item => Text(item, "name").Equals(name + ".sha256", StringComparison.OrdinalIgnoreCase)).ToArray();
            var sums = specific.Length == 0 ? assets.Where(item => Text(item, "name") is "SHA256SUMS" or "SHA256SUMS.txt" or "checksums.txt").ToArray() : specific;
            if (sums.Length != 1) throw new InvalidDataException("The release has no unique SHA-256 digest or checksum asset for this package.");
            var checksum = sums[0];
            if (checksum.GetProperty("size").GetInt64() is <= 0 or > 1024 * 1024)
                throw new InvalidDataException("The release checksum file exceeds its limit.");
            using var checksumResponse = await SendAsync(AssetUri(Text(checksum, "browser_download_url"), version, Text(checksum, "name")), false, timeout.Token);
            EnsureSuccess(checksumResponse);
            var content = Encoding.UTF8.GetString(await ReadBoundedAsync(checksumResponse, 1024 * 1024, timeout.Token)).TrimStart('\ufeff');
            var values = new List<string>();
            foreach (var line in content.Split('\n'))
            {
                var match = Regex.Match(line.TrimEnd('\r'), "^([a-fA-F0-9]{64})[ \\t]+\\*?(.+)$", RegexOptions.CultureInvariant);
                if (match.Success && match.Groups[2].Value.Equals(name, StringComparison.Ordinal)) values.Add(match.Groups[1].Value.ToLowerInvariant());
                else if (specific.Length == 1 && Regex.IsMatch(line.Trim(), "^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant)) values.Add(line.Trim().ToLowerInvariant());
            }
            if (values.Count != 1) throw new InvalidDataException("The checksum file does not identify exactly one matching Desktop package.");
            sha256 = values[0];
        }
        var releaseUrl = new Uri($"https://github.com/{Repository}/releases/tag/{Uri.EscapeDataString(version)}");
        return new(version, Text(release, "body"), releaseUrl, runtimeIdentifier, distribution, new(name, size, download, sha256));
    }

    public async Task<IReadOnlyList<ReleaseChangelogEntry>> FetchChangelogRangeAsync(
        string repository,
        string? fromExclusive,
        string? toInclusive,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(repository) || !RepositoryRegex.IsMatch(repository.Trim()))
            throw new ArgumentException("Invalid GitHub repository identifier.", nameof(repository));
        var normalizedRepo = repository.Trim();

        (Version Number, bool Prerelease) fromVersion = default;
        (Version Number, bool Prerelease) toVersion = default;
        var hasFrom = !string.IsNullOrWhiteSpace(fromExclusive)
            && DesktopUpdateService.TryParseVersion(fromExclusive, out fromVersion);
        var hasTo = !string.IsNullOrWhiteSpace(toInclusive)
            && DesktopUpdateService.TryParseVersion(toInclusive, out toVersion);
        var allowPrerelease = hasTo && toVersion.Prerelease;
        if (hasFrom && hasTo && DesktopUpdateService.CompareVersions(fromVersion, toVersion) >= 0)
            return [];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await SendAsync(new Uri($"https://api.github.com/repos/{normalizedRepo}/releases?per_page=100"), true, timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return [];
        EnsureSuccess(response);

        using var document = JsonDocument.Parse(await ReadBoundedAsync(response, 8 * 1024 * 1024, timeout.Token));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("GitHub releases response must be a JSON array.");

        var entries = new List<(ReleaseChangelogEntry Entry, (Version Number, bool Prerelease) Parsed)>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object) continue;
            if (Bool(release, "draft")) continue;
            if (Bool(release, "prerelease") && !allowPrerelease) continue;

            var tag = Text(release, "tag_name").Trim();
            if (tag.Length is < 1 or > 128 || tag.Any(char.IsControl)) continue;
            if (!DesktopUpdateService.TryParseVersion(tag, out var parsed)) continue;
            if (parsed.Prerelease && !allowPrerelease) continue;
            if (hasTo && DesktopUpdateService.CompareVersions(parsed, toVersion) > 0) continue;
            if (hasFrom && DesktopUpdateService.CompareVersions(parsed, fromVersion) <= 0) continue;

            var name = Text(release, "name").Trim();
            var notes = TruncateNotes(Text(release, "body"));
            DateTimeOffset? publishedAt = DateTimeOffset.TryParse(Text(release, "published_at"), out var dt) ? dt : null;
            var url = $"https://github.com/{normalizedRepo}/releases/tag/{Uri.EscapeDataString(tag)}";
            entries.Add((new ReleaseChangelogEntry(tag, name, url, notes, publishedAt), parsed));
        }

        entries.Sort((a, b) =>
        {
            var cmp = DesktopUpdateService.CompareVersions(b.Parsed, a.Parsed);
            return cmp != 0 ? cmp : string.Compare(b.Entry.Version, a.Entry.Version, StringComparison.Ordinal);
        });

        var result = entries.Select(item => item.Entry);
        if (!hasFrom)
            result = result.Take(20);
        return result.ToArray();
    }

    private static string TruncateNotes(string notes)
    {
        if (string.IsNullOrEmpty(notes)) return string.Empty;
        const int maxChars = 64 * 1024;
        return notes.Length <= maxChars ? notes : string.Concat(notes.AsSpan(0, maxChars - 3), "...");
    }

    public async Task DownloadAsync(DesktopReleaseAsset asset, string destination, IProgress<DesktopUpdateProgress>? progress, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        using var response = await SendAsync(asset.DownloadUrl, false, timeout.Token);
        EnsureSuccess(response);
        if (response.Content.Headers.ContentLength is { } length && length != asset.Size)
            throw new InvalidDataException("The release download size changed. Check for updates again.");
        await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long received = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, timeout.Token)) != 0)
        {
            received += count;
            if (received > asset.Size || received > MaximumPackageBytes) throw new InvalidDataException("The release download exceeded its declared size.");
            hash.AppendData(buffer, 0, count);
            await target.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
            progress?.Report(new("Downloading Desktop package", received, asset.Size));
        }
        await target.FlushAsync(timeout.Token);
        if (received != asset.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(asset.Sha256)))
            throw new InvalidDataException("The downloaded package failed SHA-256 verification.");
    }

    private async Task<HttpResponseMessage> SendAsync(Uri uri, bool api, CancellationToken cancellationToken)
    {
        for (var redirects = 0; redirects <= 5; redirects++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)
                || !(uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("The release download redirected outside supported GitHub HTTPS origins.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("ShitBotUltra-Desktop/1.0");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(api ? "application/vnd.github+json" : "application/octet-stream"));
            // No credentials or inferred future API-version header are sent.
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or HttpStatusCode.RedirectMethod or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null || api) throw new InvalidDataException("The GitHub metadata request redirected unexpectedly.");
            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
        }
        throw new InvalidDataException("The release download exceeded the redirect limit.");
    }

    private static Uri AssetUri(string value, string version, string name)
    {
        var expected = $"https://github.com/{Repository}/releases/download/{Uri.EscapeDataString(version)}/{Uri.EscapeDataString(name)}";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || !uri.AbsoluteUri.Equals(expected, StringComparison.Ordinal))
            throw new InvalidDataException("The release asset URL does not belong to the selected repository and version.");
        return uri;
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, int maximum, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("The GitHub response exceeds its limit.");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var bytes = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (bytes.Length + count > maximum) throw new InvalidDataException("The GitHub response exceeds its limit.");
            bytes.Write(buffer, 0, count);
        }
        return bytes.ToArray();
    }
    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"GitHub release request failed (HTTP {(int)response.StatusCode}).", null, response.StatusCode);
    }
    private static string Text(JsonElement value, string name) => value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : "";
    private static bool Bool(JsonElement value, string name) => value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.True;
    public void Dispose() => _http.Dispose();
}
