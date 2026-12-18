using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

// Updates only this Desktop installation. Core-host updates use Core's API.
public sealed class DesktopUpdateService : IDisposable
{
    private const string Component = "shitbotteam.ultra.desktop";
    private const string EntryPoint = "ShitBotUltra.Desktop.exe";
    private const string ManifestName = "bundle-manifest.json";
    private const int MaximumFiles = 8192;
    private const long MaximumExpandedBytes = 1024L * 1024 * 1024;
    private static readonly HashSet<string> DataRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "config", "data", "secrets", "logs", "run", "backups", "updates", "plugins", "plugin-data", "templates", "imports", "renders",
        "config.yaml", "config.yml", "desktop.settings.json"
    };
    private readonly GitHubReleaseClient _releases = new();
    private readonly SemaphoreSlim _operation = new(1, 1);
    private readonly string _cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShitBotUltra", "desktop-updates");
    private readonly string _defaultPendingWhatsChangedPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShitBotUltra", "whats-changed-pending.json");
    internal string? PendingWhatsChangedPathOverride { get; set; }
    private string PendingWhatsChangedPath => PendingWhatsChangedPathOverride ?? _defaultPendingWhatsChangedPath;

    // The UI confirms unsaved edits and gracefully stops only its owned Core.
    // These callbacks retain the calling UI synchronization context.
    public event Func<Task<bool>>? ConfirmExitRequested;
    public event Action? ExitRequested;

    public string CurrentVersion
    {
        get
        {
            try { return ReadInstallation().Version; }
            catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or JsonException or FormatException)
            {
                return Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
            }
        }
    }

    public DesktopInstallation ReadInstallation()
    {
        var directory = Path.GetFullPath(DesktopPaths.ExecutableDirectory);
        var external = Path.Combine(directory, ManifestName);
        var embedded = Path.Combine(AppContext.BaseDirectory, ManifestName);
        var manifest = File.Exists(external) ? external : embedded;
        if (!File.Exists(manifest))
            throw new InvalidOperationException("This Desktop installation has no bundle manifest. Use a packaged Desktop release before updating it.");
        RejectReparsePath(Path.GetDirectoryName(manifest)!, Path.GetFileName(manifest));
        var file = new FileInfo(manifest);
        if (file.Length is <= 0 or > 4 * 1024 * 1024)
            throw new InvalidDataException("The installed Desktop manifest exceeds its size limit.");
        using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
        var root = document.RootElement;
        if (!root.TryGetProperty("schema_version", out var schema) || schema.GetInt32() != 1
            || Text(root, "component") != Component || Text(root, "entrypoint") != EntryPoint)
            throw new InvalidDataException("This installation does not identify itself as a supported Desktop bundle.");
        var runtime = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "win-x64",
            Architecture.Arm64 => "win-arm64",
            _ => throw new InvalidOperationException("Desktop updates support Windows x64 and ARM64 only.")
        };
        var distribution = Text(root, "distribution");
        if (Text(root, "runtime_identifier") != runtime || distribution is not ("compact" or "standalone"))
            throw new InvalidDataException("The installed Desktop bundle has an incompatible architecture or distribution.");
        var version = Text(root, "version");
        _ = ParseVersion(version);
        if (!string.Equals(Path.GetFileName(Environment.ProcessPath), EntryPoint, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(directory, EntryPoint)))
            throw new InvalidOperationException("Run the packaged ShitBotUltra.Desktop.exe before updating this installation.");
        return new(version, runtime, distribution, directory, manifest);
    }

    public async Task<DesktopReleaseCandidate> CheckAsync(CancellationToken cancellationToken = default)
    {
        var installed = ReadInstallation();
        var candidate = await _releases.LatestAsync(installed.RuntimeIdentifier, installed.Distribution, cancellationToken);
        var latest = ParseVersion(candidate.Version);
        if (latest.Prerelease)
            throw new InvalidDataException("The stable Desktop release must use a stable semantic version.");
        var isNewer = CompareVersions(latest, ParseVersion(installed.Version)) > 0;
        IReadOnlyList<ReleaseChangelogEntry> changelog = [];
        if (isNewer)
        {
            try
            {
                changelog = await _releases.FetchChangelogRangeAsync(
                    GitHubReleaseClient.DesktopRepository,
                    installed.Version,
                    candidate.Version,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or OperationCanceledException or JsonException)
            {
                if (cancellationToken.IsCancellationRequested) throw;
            }
            if (changelog.Count == 0 && (!string.IsNullOrWhiteSpace(candidate.Notes) || !string.IsNullOrWhiteSpace(candidate.Version)))
            {
                changelog = [new ReleaseChangelogEntry(
                    candidate.Version,
                    candidate.Version,
                    candidate.ReleaseUrl.AbsoluteUri,
                    candidate.Notes,
                    null)];
            }
        }
        return candidate with { IsNewer = isNewer, Changelog = changelog };
    }

    public Task<IReadOnlyList<ReleaseChangelogEntry>> FetchChangelogRangeAsync(
        string? fromExclusive,
        string? toInclusive,
        CancellationToken cancellationToken = default) =>
        _releases.FetchChangelogRangeAsync(
            GitHubReleaseClient.DesktopRepository,
            fromExclusive,
            toInclusive,
            cancellationToken);

    public async Task SavePendingWhatsChangedAsync(PendingWhatsChanged pending, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var path = PendingWhatsChangedPath;
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var temp = string.Concat(path, ".", Guid.NewGuid().ToString("N"), ".tmp");
        try
        {
            var json = JsonSerializer.Serialize(pending, CoreJsonContext.PrettyDefault.PendingWhatsChanged);
            await File.WriteAllTextAsync(temp, json, new UTF8Encoding(false), cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public async Task<PendingWhatsChanged?> TryReadPendingWhatsChangedAsync(CancellationToken cancellationToken = default)
    {
        var path = PendingWhatsChangedPath;
        if (!File.Exists(path)) return null;
        try
        {
            var info = new FileInfo(path);
            if (info.Length is <= 0 or > 4 * 1024 * 1024 || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;
            var json = await File.ReadAllTextAsync(path, new UTF8Encoding(false, true), cancellationToken);
            return JsonSerializer.Deserialize(json, CoreJsonContext.PrettyDefault.PendingWhatsChanged);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public void ClearPendingWhatsChanged()
    {
        try
        {
            var path = PendingWhatsChangedPath;
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public async Task<DesktopStagedUpdate> StageAsync(
        DesktopReleaseCandidate candidate, IProgress<DesktopUpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await _operation.WaitAsync(cancellationToken);
        string? stage = null;
        try
        {
            var installed = ReadInstallation();
            RequireCompatible(candidate, installed);
            Directory.CreateDirectory(_cache);
            RejectReparsePath(Path.GetDirectoryName(_cache)!, Path.GetFileName(_cache));
            stage = Path.Combine(_cache, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var package = Path.Combine(stage, "package.zip");
            var payload = Path.Combine(stage, "payload");
            Directory.CreateDirectory(payload);
            await _releases.DownloadAsync(candidate.Asset, package, progress, cancellationToken);
            progress?.Report(new("Verifying Desktop package", 0, 0));
            var (files, prerequisites) = await ExtractAsync(package, payload, candidate, cancellationToken);
            return new(candidate, stage, payload, package, files, prerequisites);
        }
        catch
        {
            if (stage is not null) TryRemoveStage(stage);
            throw;
        }
        finally { _operation.Release(); }
    }

    public async Task<bool> InstallAsync(DesktopStagedUpdate staged, CancellationToken cancellationToken = default)
    {
        await _operation.WaitAsync(cancellationToken);
        Process? helper = null;
        string? cancelPath = null;
        var handedOff = false;
        try
        {
            var installed = ReadInstallation();
            RequireCompatible(staged.Release, installed);
            var confirmations = ConfirmExitRequested;
            var exit = ExitRequested;
            if (confirmations is null || exit is null)
                throw new InvalidOperationException("Desktop update installation requires the main window's exit confirmation.");
            ValidateStageLocation(staged.Directory, staged.PayloadDirectory);
            await VerifyFilesAsync(staged.PayloadDirectory, staged.Files, cancellationToken);
            EnsureWritable(installed.Directory);
            foreach (Func<Task<bool>> confirm in confirmations.GetInvocationList())
                if (!await confirm()) return false;
            cancellationToken.ThrowIfCancellationRequested();

            var nonce = Guid.NewGuid().ToString("N");
            var script = Path.Combine(staged.Directory, "install.ps1");
            var planPath = Path.Combine(staged.Directory, "install-plan.json");
            cancelPath = Path.Combine(staged.Directory, "cancel-install");
            if (File.Exists(cancelPath)) File.Delete(cancelPath);
            using var current = Process.GetCurrentProcess();
            var plan = new DesktopUpdatePlan(
                1, nonce, Environment.ProcessId, current.StartTime.ToUniversalTime().Ticks,
                installed.Directory, staged.PayloadDirectory, staged.Directory,
                EntryPoint, staged.Release.Version, staged.Files);
            await File.WriteAllTextAsync(planPath, JsonSerializer.Serialize(plan, CoreJsonContext.PrettyDefault.DesktopUpdatePlan), new UTF8Encoding(false), cancellationToken);
            await File.WriteAllTextAsync(script, InstallerScript, new UTF8Encoding(false), cancellationToken);
            var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            var start = new ProcessStartInfo { FileName = powershell, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = staged.Directory };
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-PlanPath", planPath })
                start.ArgumentList.Add(argument);
            helper = Process.Start(start) ?? throw new IOException("The Desktop update helper could not be started.");
            var readyPath = Path.Combine(staged.Directory, "helper-ready-" + nonce + ".json");
            var wait = Stopwatch.StartNew();
            while (wait.Elapsed < TimeSpan.FromSeconds(45))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (helper.HasExited) throw new IOException("The Desktop update helper exited before accepting the handoff.");
                if (File.Exists(readyPath))
                {
                    if (new FileInfo(readyPath).Length > 4096) throw new InvalidDataException("The update helper acknowledgement is invalid.");
                    using var ready = JsonDocument.Parse(await File.ReadAllBytesAsync(readyPath, cancellationToken));
                    if (Text(ready.RootElement, "nonce") != nonce) throw new InvalidDataException("The update helper acknowledgement does not match this request.");
                    var changelog = staged.Release.Changelog is { Count: > 0 } existing
                        ? existing
                        : [new ReleaseChangelogEntry(staged.Release.Version, staged.Release.Version, staged.Release.ReleaseUrl.AbsoluteUri, staged.Release.Notes, null)];
                    await SavePendingWhatsChangedAsync(new PendingWhatsChanged(installed.Version, staged.Release.Version, changelog), cancellationToken);
                    exit.Invoke();
                    handedOff = true;
                    return true;
                }
                await Task.Delay(100, cancellationToken);
            }
            throw new TimeoutException("The Desktop update helper did not accept the handoff in time.");
        }
        finally
        {
            if (!handedOff && helper is not null && cancelPath is not null)
            {
                try { await File.WriteAllTextAsync(cancelPath, "cancelled"); } catch (IOException) { }
                try { if (!helper.HasExited) helper.Kill(); }
                catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            helper?.Dispose();
            _operation.Release();
        }
    }

    public void OpenStagingDirectory(DesktopStagedUpdate staged)
    {
        ValidateStageLocation(staged.Directory, staged.PayloadDirectory);
        Process.Start(new ProcessStartInfo { FileName = staged.Directory, UseShellExecute = true })?.Dispose();
    }

    public async Task DiscardAsync(DesktopStagedUpdate staged, CancellationToken cancellationToken = default)
    {
        await _operation.WaitAsync(cancellationToken);
        try
        {
            ValidateStageLocation(staged.Directory, staged.PayloadDirectory);
            Directory.Delete(staged.Directory, recursive: true);
        }
        finally { _operation.Release(); }
    }

    private static void RequireCompatible(DesktopReleaseCandidate candidate, DesktopInstallation installed)
    {
        if (candidate.RuntimeIdentifier != installed.RuntimeIdentifier || candidate.Distribution != installed.Distribution
            || CompareVersions(ParseVersion(candidate.Version), ParseVersion(installed.Version)) <= 0)
            throw new InvalidOperationException("The update must be newer and match this Desktop architecture and distribution.");
    }

    private async Task<(IReadOnlyList<DesktopPayloadFile> Files, string Prerequisites)> ExtractAsync(
        string package, string payload, DesktopReleaseCandidate candidate, CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(package);
        if (archive.Entries.Count is < 2 or > MaximumFiles + 256)
            throw new InvalidDataException("The Desktop package has an unsupported number of entries.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            var directory = name.EndsWith('/');
            PortablePath(directory ? name[..^1] : name, allowManifest: true);
            var type = (entry.ExternalAttributes >> 16) & 0xf000;
            if (type is not (0 or 0x8000 or 0x4000) || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The Desktop package contains a link or unsupported entry type.");
            if (directory)
            {
                if (entry.Length != 0) throw new InvalidDataException("A package directory contains unexpected data.");
                continue;
            }
            if (!entries.TryAdd(name, entry)) throw new InvalidDataException("The Desktop package contains duplicate or case-colliding file paths.");
        }
        if (!entries.TryGetValue(ManifestName, out var manifest) || manifest.Length is <= 0 or > 4 * 1024 * 1024)
            throw new InvalidDataException("The Desktop package has no bounded root bundle manifest.");
        byte[] manifestBytes;
        await using (var input = manifest.Open())
        {
            using var memory = new MemoryStream();
            await CopyBoundedAsync(input, memory, manifest.Length, null, cancellationToken);
            manifestBytes = memory.ToArray();
        }
        using var document = JsonDocument.Parse(manifestBytes);
        var root = document.RootElement;
        if (!root.TryGetProperty("schema_version", out var schema) || schema.GetInt32() != 1
            || Text(root, "component") != Component || Text(root, "entrypoint") != EntryPoint
            || Text(root, "runtime_identifier") != candidate.RuntimeIdentifier || Text(root, "distribution") != candidate.Distribution
            || !Text(root, "configuration").Equals("Release", StringComparison.OrdinalIgnoreCase)
            || CompareVersions(ParseVersion(Text(root, "version")), ParseVersion(candidate.Version)) != 0)
            throw new InvalidDataException("The downloaded Desktop manifest does not match the selected release.");
        if (!root.TryGetProperty("files", out var manifestFiles) || manifestFiles.ValueKind != JsonValueKind.Array
            || manifestFiles.GetArrayLength() is < 1 or > MaximumFiles)
            throw new InvalidDataException("The Desktop manifest has no complete publish-file list.");
        var files = new List<DesktopPayloadFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var item in manifestFiles.EnumerateArray())
        {
            var path = PortablePath(Text(item, "path"));
            var size = item.GetProperty("size").GetInt64();
            var hash = Text(item, "sha256");
            if (!seen.Add(path) || size is < 0 or > GitHubReleaseClient.MaximumPackageBytes
                || !Regex.IsMatch(hash, "^[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant))
                throw new InvalidDataException("The Desktop manifest contains an invalid or duplicate file.");
            total += size;
            if (total > MaximumExpandedBytes) throw new InvalidDataException("The expanded Desktop package exceeds 1 GiB.");
            if (!entries.TryGetValue(path, out var entry) || entry.Length != size)
                throw new InvalidDataException("The Desktop ZIP does not match its publish-file list.");
            var target = SafePath(payload, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using var input = entry.Open();
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous);
            await CopyBoundedAsync(input, output, size, hash, cancellationToken);
            files.Add(new(path, size, hash.ToLowerInvariant()));
        }
        if (entries.Count != files.Count + 1 || !seen.Contains(EntryPoint))
            throw new InvalidDataException("The Desktop ZIP contains undeclared files or has no Desktop executable.");
        await File.WriteAllBytesAsync(Path.Combine(payload, ManifestName), manifestBytes, cancellationToken);
        files.Add(new(ManifestName, manifestBytes.LongLength, Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant()));
        var prerequisites = root.TryGetProperty("prerequisites", out var requirements)
            ? requirements.ValueKind == JsonValueKind.String ? requirements.GetString() ?? "" : requirements.GetRawText()
            : "";
        return (files.AsReadOnly(), prerequisites);
    }

    private static async Task CopyBoundedAsync(Stream input, Stream output, long expectedSize, string? expectedHash, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long copied = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken)) != 0)
        {
            copied += count;
            if (copied > expectedSize) throw new InvalidDataException("A Desktop payload file exceeded its declared size.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
        }
        if (copied != expectedSize || expectedHash is not null && !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expectedHash)))
            throw new InvalidDataException("A Desktop payload file failed its size or SHA-256 check.");
    }

    private static async Task VerifyFilesAsync(string root, IReadOnlyList<DesktopPayloadFile> files, CancellationToken cancellationToken)
    {
        if (files.Count is < 2 or > MaximumFiles + 1) throw new InvalidDataException("The staged Desktop update has an invalid file list.");
        foreach (var file in files)
        {
            PortablePath(file.Path, allowManifest: true);
            RejectReparsePath(root, file.Path);
            var path = SafePath(root, file.Path);
            if (new FileInfo(path).Length != file.Size) throw new InvalidDataException("A staged Desktop payload file changed.");
            await using var stream = File.OpenRead(path);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(file.Sha256)))
                throw new InvalidDataException("A staged Desktop payload file changed after verification.");
        }
    }

    private void ValidateStageLocation(string stage, string payload)
    {
        var expected = Path.GetFullPath(_cache) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(stage).StartsWith(expected, StringComparison.OrdinalIgnoreCase)
            || !Path.GetFullPath(payload).Equals(Path.Combine(Path.GetFullPath(stage), "payload"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The staged Desktop update is outside its managed cache.");
        RejectReparsePath(_cache, Path.GetRelativePath(_cache, payload).Replace('\\', '/'));
    }

    private static void EnsureWritable(string directory)
    {
        var probe = Path.Combine(directory, ".desktop-update-write-" + Guid.NewGuid().ToString("N"));
        try { using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
        finally { if (File.Exists(probe)) File.Delete(probe); }
    }

    private static string PortablePath(string path, bool allowManifest = false)
    {
        if (path.Length is < 1 or > 240 || path.Contains('\\') || path.Contains(':') || path.Any(char.IsControl)
            || path.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0)
            throw new InvalidDataException("The Desktop package contains an unsafe file path.");
        var parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part is "." or ".." || part != part.Trim() || part.EndsWith('.'))
            || DataRoots.Contains(parts[0]) || parts[0].StartsWith(".desktop-update-", StringComparison.OrdinalIgnoreCase)
            || !allowManifest && path.Equals(ManifestName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The Desktop package attempts to replace a protected data path.");
        foreach (var part in parts)
        {
            var stem = part.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" || Regex.IsMatch(stem, "^(COM|LPT)[1-9]$", RegexOptions.CultureInvariant))
                throw new InvalidDataException("The Desktop package contains a Windows-reserved file name.");
        }
        return path;
    }

    private static string SafePath(string root, string relative)
    {
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A Desktop update path escaped its installation directory.");
        return path;
    }

    private static void RejectReparsePath(string root, string relative)
    {
        var current = Path.GetFullPath(root);
        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Desktop update paths cannot traverse links.");
        foreach (var part in relative.Replace('\\', '/').Split('/'))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Desktop update paths cannot traverse links.");
        }
    }

    private void TryRemoveStage(string stage)
    {
        try
        {
            if (Path.GetFullPath(stage).StartsWith(Path.GetFullPath(_cache) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                Directory.Delete(stage, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static bool TryParseVersion(string? value, out (Version Number, bool Prerelease) parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var normalized = value.Trim().TrimStart('v', 'V');
        var match = Regex.Match(normalized, "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)(?:\\.(0|[1-9][0-9]*))?(?:-([0-9A-Za-z.-]+))?(?:\\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant);
        if (!match.Success) return false;
        var numbers = new int[4];
        for (var i = 0; i < 4; i++)
            if (match.Groups[i + 1].Success && !int.TryParse(match.Groups[i + 1].Value, out numbers[i]))
                return false;
        parsed = (new Version(numbers[0], numbers[1], numbers[2], numbers[3]), match.Groups[5].Success);
        return true;
    }

    public static int? CompareVersionStrings(string? left, string? right)
    {
        if (!TryParseVersion(left, out var l) || !TryParseVersion(right, out var r)) return null;
        return CompareVersions(l, r);
    }

    private static (Version Number, bool Prerelease) ParseVersion(string value)
    {
        if (!TryParseVersion(value, out var parsed))
            throw new InvalidDataException("Desktop releases and bundles must use comparable semantic versions.");
        return parsed;
    }

    public static int CompareVersions((Version Number, bool Prerelease) left, (Version Number, bool Prerelease) right)
    {
        var numeric = left.Number.CompareTo(right.Number);
        return numeric != 0 ? numeric : left.Prerelease == right.Prerelease ? 0 : left.Prerelease ? -1 : 1;
    }

    private static string Text(JsonElement value, string name) => value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : "";
    public void Dispose() { _releases.Dispose(); _operation.Dispose(); }

    private const string InstallerScript = """
param([Parameter(Mandatory=$true)][string] $PlanPath)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$plan = $null
$operations = New-Object 'System.Collections.Generic.List[object]'
$temporaryFiles = New-Object 'System.Collections.Generic.List[string]'
$backupRoot = $null
function Write-Result([string] $State, [string] $Message) {
    if ($null -eq $plan) { return }
    try {
        @{ state = $State; message = $Message; backup = $backupRoot; version = $plan.version; time = [DateTime]::UtcNow.ToString('o') } |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $plan.stage_root 'update-result.json') -Encoding UTF8
    } catch { }
}
function Assert-Relative([string] $Relative) {
    if ([string]::IsNullOrWhiteSpace($Relative) -or $Relative.Length -gt 240 -or $Relative -match '[\\:\x00-\x1f<>"|?*]') { throw 'Unsafe update file path.' }
    $parts = $Relative.Split('/')
    if ($parts[0] -in @('config','data','secrets','logs','run','backups','updates','plugins','plugin-data','templates','imports','renders','config.yaml','config.yml','desktop.settings.json') -or $parts[0].StartsWith('.desktop-update-', [StringComparison]::OrdinalIgnoreCase)) { throw 'An update file targets a protected data path.' }
    foreach ($part in $parts) {
        if (-not $part -or $part -in @('.','..') -or $part.Trim() -ne $part -or $part.EndsWith('.')) { throw 'Unsafe update path component.' }
        $stem = $part.Split('.')[0]
        if ($stem -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$') { throw 'Reserved update file name.' }
    }
}
function Resolve-Safe([string] $Root, [string] $Relative) {
    Assert-Relative $Relative
    $base = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $target = [IO.Path]::GetFullPath((Join-Path $base ($Relative.Replace('/', [IO.Path]::DirectorySeparatorChar))))
    if (-not $target.StartsWith($base + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'An update path escaped its directory.' }
    $current = $base
    if (([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Update paths cannot traverse links.' }
    foreach ($part in $Relative.Split('/')) {
        $current = Join-Path $current $part
        if ((Test-Path -LiteralPath $current) -and (([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) -ne 0)) { throw 'Update paths cannot traverse links.' }
    }
    return $target
}
function Hash-Matches([string] $Path, [string] $Hash, [long] $Size) {
    return (Test-Path -LiteralPath $Path -PathType Leaf) -and (Get-Item -LiteralPath $Path).Length -eq $Size -and (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.Equals($Hash, [StringComparison]::OrdinalIgnoreCase)
}
try {
    if ((Get-Item -LiteralPath $PlanPath).Length -gt 4MB) { throw 'Update plan exceeds its limit.' }
    $plan = Get-Content -LiteralPath $PlanPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($plan.schema_version -ne 1 -or $plan.nonce -notmatch '^[a-f0-9]{32}$' -or $plan.entrypoint -cne 'ShitBotUltra.Desktop.exe' -or @($plan.files).Count -lt 2 -or @($plan.files).Count -gt 8193) { throw 'Invalid Desktop update plan.' }
    $plan.stage_root = [IO.Path]::GetFullPath($plan.stage_root)
    $plan.install_root = [IO.Path]::GetFullPath($plan.install_root)
    $plan.payload_root = [IO.Path]::GetFullPath($plan.payload_root)
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PlanPath)) -ne $plan.stage_root -or $plan.payload_root -ne (Join-Path $plan.stage_root 'payload')) { throw 'Update plan directories do not match.' }
    $cancel = Join-Path $plan.stage_root 'cancel-install'
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $plan.files) {
        if (-not $seen.Add([string]$file.path) -or $file.sha256 -notmatch '^[a-fA-F0-9]{64}$' -or [long]$file.size -lt 0 -or [long]$file.size -gt 512MB) { throw 'Invalid update payload declaration.' }
        $source = Resolve-Safe $plan.payload_root $file.path
        $null = Resolve-Safe $plan.install_root $file.path
        if (-not (Hash-Matches $source $file.sha256 $file.size)) { throw 'Staged Desktop payload changed after verification.' }
    }
    if (-not $seen.Contains($plan.entrypoint) -or -not $seen.Contains('bundle-manifest.json')) { throw 'The update has no executable or identity manifest.' }
    $readyPath = Join-Path $plan.stage_root ('helper-ready-' + $plan.nonce + '.json')
    @{ nonce = $plan.nonce } | ConvertTo-Json | Set-Content -LiteralPath ($readyPath + '.tmp') -Encoding UTF8
    [IO.File]::Move($readyPath + '.tmp', $readyPath)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        if (Test-Path -LiteralPath $cancel) { exit 0 }
        $parent = Get-Process -Id $plan.parent_pid -ErrorAction SilentlyContinue
        if ($null -eq $parent -or $parent.StartTime.ToUniversalTime().Ticks -ne [long]$plan.parent_start_utc_ticks) { break }
        if ($timer.Elapsed.TotalSeconds -gt 120) { throw 'Desktop did not exit. No installation files were changed.' }
        Start-Sleep -Milliseconds 150
    }
    if (Test-Path -LiteralPath $cancel) { exit 0 }
    $backupRoot = Join-Path $plan.install_root ('.desktop-update-backup-' + $plan.nonce)
    if (Test-Path -LiteralPath $backupRoot) { throw 'The Desktop backup directory already exists.' }
    New-Item -ItemType Directory -Path $backupRoot | Out-Null
    foreach ($file in $plan.files) {
        $source = Resolve-Safe $plan.payload_root $file.path
        $target = Resolve-Safe $plan.install_root $file.path
        if (-not (Hash-Matches $source $file.sha256 $file.size)) { throw 'Staged Desktop payload changed during installation.' }
        if (Test-Path -LiteralPath $target -PathType Container) { throw 'An installation file conflicts with a directory.' }
        $hadFile = Test-Path -LiteralPath $target -PathType Leaf
        $backup = Resolve-Safe $backupRoot $file.path
        if ($hadFile) {
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($backup)) -Force | Out-Null
            [IO.File]::Copy($target, $backup, $false)
        }
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
        $temporary = $target + '.update-' + $plan.nonce + '.tmp'
        if (Test-Path -LiteralPath $temporary) { throw 'An update temporary path already exists.' }
        $temporaryFiles.Add($temporary)
        [IO.File]::Copy($source, $temporary, $false)
        if (-not (Hash-Matches $temporary $file.sha256 $file.size)) { throw 'The copied Desktop payload failed verification.' }
        $operation = [pscustomobject]@{ target = $target; backup = $backup; existed = $hadFile; written = $false }
        $operations.Add($operation)
        if ($hadFile) { [IO.File]::Replace($temporary, $target, $null) }
        else { [IO.File]::Move($temporary, $target) }
        $operation.written = $true
    }
    $executable = Resolve-Safe $plan.install_root $plan.entrypoint
    $started = Start-Process -FilePath $executable -WorkingDirectory $plan.install_root -PassThru
    Start-Sleep -Milliseconds 1500
    if ($started.HasExited) { throw 'The new Desktop process exited immediately after restart.' }
    Write-Result 'restarted' 'Publish files were replaced and the new Desktop process was started. Verify its interface and Core connection.'
} catch {
    $reason = $_.Exception.Message
    $rollbackErrors = New-Object 'System.Collections.Generic.List[string]'
    for ($index = $operations.Count - 1; $index -ge 0; $index--) {
        $operation = $operations[$index]
        if (-not $operation.written) { continue }
        try {
            if ($operation.existed) {
                $temporary = $operation.target + '.restore-' + $plan.nonce + '.tmp'
                $temporaryFiles.Add($temporary)
                [IO.File]::Copy($operation.backup, $temporary, $false)
                if (Test-Path -LiteralPath $operation.target) { [IO.File]::Replace($temporary, $operation.target, $null) }
                else { [IO.File]::Move($temporary, $operation.target) }
            } elseif (Test-Path -LiteralPath $operation.target -PathType Leaf) { [IO.File]::Delete($operation.target) }
        } catch { $rollbackErrors.Add($_.Exception.Message) }
    }
    $state = if ($rollbackErrors.Count) { 'rollback_incomplete' } elseif ($operations.Count) { 'rolled_back' } else { 'failed' }
    Write-Result $state $reason
    if ($null -ne $plan -and $state -eq 'rolled_back') {
        try { Start-Process -FilePath (Join-Path $plan.install_root $plan.entrypoint) -WorkingDirectory $plan.install_root | Out-Null } catch { }
    }
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $message = 'Desktop update failed: ' + $reason + [Environment]::NewLine + 'State: ' + $state
        if ($backupRoot) { $message += [Environment]::NewLine + 'Backup: ' + $backupRoot }
        [System.Windows.Forms.MessageBox]::Show($message, 'ShitBotUltra Desktop update') | Out-Null
    } catch { }
    exit 1
} finally {
    foreach ($temporary in $temporaryFiles) { try { if (Test-Path -LiteralPath $temporary -PathType Leaf) { [IO.File]::Delete($temporary) } } catch { } }
}
""";
}
