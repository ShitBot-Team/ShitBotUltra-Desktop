using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed record LocalSectionsDocument(
    string Revision,
    JsonObject Sections,
    bool FileExists);

public sealed record LocalSecretResult(
    string Reference,
    string Value);

/// <summary>
/// Reads and edits the shared Core config.yaml and secrets/ directly on disk
/// without going through HTTP endpoints.
/// </summary>
public sealed partial class LocalConfigStore
{
    public const long MaxConfigBytes = 2L * 1024 * 1024;
    private static readonly string[] TopLevelOrder =
    [
        "config_version", "http", "database", "server_groups", "binding",
        "connections", "nodes", "routes", "commands", "tasks",
        "inventory_retention_days", "rendering", "password_reset", "webui"
    ];

    private static readonly string[] SectionNames =
    [
        "connections", "server_groups", "nodes", "routes", "commands", "tasks",
        "database", "binding", "rendering", "password_reset"
    ];

    private static readonly Regex ValidSecretNameRegex = ValidSecretNamePattern();
    private static readonly Regex ReservedWindowsNameRegex = ReservedWindowsNamePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSecretNamePattern();

    [GeneratedRegex("^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReservedWindowsNamePattern();

    private readonly string _configDirectory;

    public LocalConfigStore() : this(CorePaths.GetDefaultConfigDirectory()) { }

    public LocalConfigStore(string configDirectory)
    {
        _configDirectory = Path.GetFullPath(configDirectory);
    }

    public string ConfigDirectory => _configDirectory;
    public string ConfigFilePath => Path.Combine(_configDirectory, "config.yaml");

    public async Task<string> ReadRevisionAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(ConfigFilePath)) return "new";
        var bytes = await File.ReadAllBytesAsync(ConfigFilePath, cancellationToken);
        return ComputeRevision(bytes);
    }

    public async Task<LocalSectionsDocument> LoadSectionsAsync(CancellationToken cancellationToken = default)
    {
        var (root, revision, exists) = await ReadFullDocumentAsync(cancellationToken);
        var sections = ExtractSections(root);
        return new LocalSectionsDocument(revision, sections, exists);
    }

    public async Task<LocalSectionsDocument> SaveSectionsAsync(
        JsonObject changedSections,
        string expectedRevision,
        string? coreExecutablePath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changedSections);
        if (changedSections.Count == 0)
            throw new InvalidDataException("No sections have changed.");

        EnsureConfigDirectories();
        var (root, currentRevision, exists) = await ReadFullDocumentAsync(cancellationToken);

        if (exists && !string.IsNullOrEmpty(expectedRevision) && !string.Equals(currentRevision, expectedRevision, StringComparison.Ordinal))
            throw new InvalidDataException("Configuration changed on disk by another editor. Reload and merge before saving.");

        foreach (var entry in changedSections)
        {
            if (!SectionNames.Contains(entry.Key, StringComparer.Ordinal))
                throw new InvalidDataException($"Unsupported configuration section: {entry.Key}");
            root[entry.Key] = entry.Value?.DeepClone() ?? (entry.Key is "database" or "binding" or "rendering" or "password_reset" ? new JsonObject() : new JsonArray());
        }

        // Ensure default admin secret exists if saving a fresh directory before Core starts.
        var adminTokenPath = CorePaths.GetAdminCredentialPath(_configDirectory);
        if (!File.Exists(adminTokenPath))
        {
            await WriteAtomicTextAsync(adminTokenPath, "admin123\n", cancellationToken);
        }

        var yamlText = SerializeYaml(root);
        await ValidateWithCoreHostIfAvailableAsync(yamlText, coreExecutablePath, cancellationToken);

        if (exists)
        {
            var oldBytes = await File.ReadAllBytesAsync(ConfigFilePath, cancellationToken);
            var backupName = $"config-{DateTimeOffset.UtcNow:yyyyMMddTHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}.yaml";
            var backupPath = Path.Combine(_configDirectory, "backups", backupName);
            await WriteAtomicBytesAsync(backupPath, oldBytes, cancellationToken);
        }

        var newBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(yamlText);
        await WriteAtomicBytesAsync(ConfigFilePath, newBytes, cancellationToken);

        var nextRevision = ComputeRevision(newBytes);
        return new LocalSectionsDocument(nextRevision, ExtractSections(root), FileExists: true);
    }

    public async Task UpdateRenderingBrowserAsync(
        string browserPath,
        string browserVersion,
        string? coreExecutablePath = null,
        CancellationToken cancellationToken = default)
    {
        var doc = await LoadSectionsAsync(cancellationToken);
        var rendering = doc.Sections["rendering"]?.AsObject().DeepClone().AsObject() ?? new JsonObject();
        rendering["browser_path"] = browserPath;
        rendering["browser_version"] = browserVersion;
        var patch = new JsonObject { ["rendering"] = rendering };
        await SaveSectionsAsync(patch, doc.Revision, coreExecutablePath, cancellationToken);
    }

    public async Task UpdateListenPortAsync(int port, string? coreExecutablePath = null, CancellationToken cancellationToken = default)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        EnsureConfigDirectories();
        var (root, _, exists) = await ReadFullDocumentAsync(cancellationToken);
        var http = root["http"] as JsonObject ?? new JsonObject();
        var listen = http["listen"]?.ToString() ?? "127.0.0.1:17880";
        var host = "127.0.0.1";
        var colon = listen.LastIndexOf(':');
        if (colon > 0) host = listen[..colon];
        http["listen"] = $"{host}:{port}";
        if (http["admin_token"] is null) http["admin_token"] = "file:admin.token";
        root["http"] = http;

        var adminTokenPath = CorePaths.GetAdminCredentialPath(_configDirectory);
        if (!File.Exists(adminTokenPath))
            await WriteAtomicTextAsync(adminTokenPath, "admin123\n", cancellationToken);

        var yamlText = SerializeYaml(root);
        await ValidateWithCoreHostIfAvailableAsync(yamlText, coreExecutablePath, cancellationToken);

        if (exists)
        {
            var oldBytes = await File.ReadAllBytesAsync(ConfigFilePath, cancellationToken);
            var backupName = $"config-{DateTimeOffset.UtcNow:yyyyMMddTHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}.yaml";
            await WriteAtomicBytesAsync(Path.Combine(_configDirectory, "backups", backupName), oldBytes, cancellationToken);
        }
        var newBytes = new UTF8Encoding(false).GetBytes(yamlText);
        await WriteAtomicBytesAsync(ConfigFilePath, newBytes, cancellationToken);
    }

    public async Task<LocalSecretResult> CreateSecretAsync(
        string name,
        string? rawValue = null,
        bool allowRenameOnCollision = false,
        CancellationToken cancellationToken = default)
    {
        var candidate = ValidateSecretName(name);
        EnsureConfigDirectories();

        var value = (rawValue ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(value))
            value = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

        var minBytes = candidate.EndsWith(".dsn", StringComparison.OrdinalIgnoreCase)
            || candidate.EndsWith(".smtp", StringComparison.OrdinalIgnoreCase)
            || candidate.StartsWith("smtp.", StringComparison.OrdinalIgnoreCase)
            ? 8
            : 32;
        var byteCount = Encoding.UTF8.GetByteCount(value);
        if (byteCount < minBytes || byteCount > 4096 || value.IndexOfAny(['\r', '\n', '\0']) >= 0)
            throw new InvalidDataException($"Credential content must contain {minBytes}-4096 UTF-8 bytes and no line breaks.");

        var secretsDir = Path.Combine(_configDirectory, "secrets");
        var targetName = candidate;
        var targetPath = Path.Combine(secretsDir, targetName);

        if (File.Exists(targetPath))
        {
            if (!allowRenameOnCollision)
                throw new InvalidDataException($"Credential file '{targetName}' already exists. Choose a new name to avoid overwriting an active secret.");

            var stem = Path.GetFileNameWithoutExtension(candidate);
            var ext = Path.GetExtension(candidate);
            var suffix = $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}";
            var maxStem = Math.Max(1, 63 - suffix.Length - ext.Length - 1);
            targetName = $"{stem[..Math.Min(maxStem, stem.Length)]}-{suffix}{ext}";
            targetPath = Path.Combine(secretsDir, targetName);
        }

        await using var stream = new FileStream(
            targetPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            options: FileOptions.Asynchronous | FileOptions.WriteThrough);
        var bytes = new UTF8Encoding(false).GetBytes(value + "\n");
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
        stream.Flush(flushToDisk: true);

        return new LocalSecretResult("file:" + targetName, value);
    }

    public async Task WriteAdminTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var validated = token.Trim();
        var bytes = Encoding.UTF8.GetByteCount(validated);
        if (bytes is < 8 or > 4096 || validated.IndexOfAny(['\r', '\n', '\0']) >= 0)
            throw new InvalidDataException("The admin token must contain 8-4096 UTF-8 bytes and no control separators.");
        if (string.Equals(validated, "admin123", StringComparison.Ordinal))
            throw new InvalidDataException("The new admin token cannot be the default admin123.");

        EnsureConfigDirectories();
        var path = CorePaths.GetAdminCredentialPath(_configDirectory);
        await WriteAtomicTextAsync(path, validated + "\n", cancellationToken);
    }

    private static string ValidateSecretName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || !ValidSecretNameRegex.IsMatch(name)
            || name.EndsWith('.')
            || ReservedWindowsNameRegex.IsMatch(name.Split('.')[0]))
        {
            throw new InvalidDataException("Choose a portable credential name without a reserved device name or trailing dot.");
        }
        return name;
    }

    private void EnsureConfigDirectories()
    {
        Directory.CreateDirectory(_configDirectory);
        foreach (var sub in new[] { "secrets", "data", "backups", "imports", "cache" })
            Directory.CreateDirectory(Path.Combine(_configDirectory, sub));
    }

    private async Task<(JsonObject Root, string Revision, bool Exists)> ReadFullDocumentAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(ConfigFilePath))
            return (CreateDefaultRoot(), "new", false);

        var info = new FileInfo(ConfigFilePath);
        if (info.Length is <= 0 or > MaxConfigBytes)
            throw new InvalidDataException("config.yaml must be between 1 byte and 2 MiB.");
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("config.yaml cannot be a symbolic link.");

        var bytes = await File.ReadAllBytesAsync(ConfigFilePath, cancellationToken);
        var text = new UTF8Encoding(false, true).GetString(bytes);
        var parsed = ParseConfigDocument(text);
        return (parsed, ComputeRevision(bytes), true);
    }

    private static string ComputeRevision(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static JsonObject CreateDefaultRoot() => new()
    {
        ["config_version"] = 1,
        ["http"] = new JsonObject
        {
            ["listen"] = "127.0.0.1:17880",
            ["admin_token"] = "file:admin.token",
            ["allowed_hosts"] = new JsonArray(),
            ["allow_insecure_remote"] = false
        },
        ["database"] = new JsonObject
        {
            ["driver"] = "sqlite",
            ["dsn"] = ""
        },
        ["server_groups"] = new JsonArray(),
        ["binding"] = new JsonObject
        {
            ["enabled"] = true,
            ["code_ttl_seconds"] = 300,
            ["max_attempts"] = 5,
            ["attempt_window_seconds"] = 600,
            ["max_players_per_identity"] = 3,
            ["kick_on_unbind"] = true
        },
        ["connections"] = new JsonArray(),
        ["nodes"] = new JsonArray(),
        ["routes"] = new JsonArray(),
        ["commands"] = new JsonArray(),
        ["tasks"] = new JsonArray(),
        ["inventory_retention_days"] = 30,
        ["rendering"] = new JsonObject
        {
            ["browser_path"] = "",
            ["browser_version"] = "",
            ["concurrency"] = 2,
            ["queue_size"] = 8,
            ["timeout_seconds"] = 30,
            ["online_template"] = "baizhou.online",
            ["profile_template"] = "baizhou.profile",
            ["inventory_template"] = "ultra.inventory",
            ["performance_template"] = "baizhou.performance"
        },
        ["password_reset"] = new JsonObject
        {
            ["enabled"] = false,
            ["cooldown_seconds"] = 60,
            ["temporary_password_length"] = 12,
            ["allow_custom_password"] = true,
            ["require_force_change"] = true,
            ["delivery_mode"] = "auto",
            ["execution_mode"] = "bridge",
            ["command_template"] = "authme password {player} {password}",
            ["target_node_id"] = "",
            ["smtp"] = new JsonObject
            {
                ["enabled"] = false,
                ["host"] = "smtp.qq.com",
                ["port"] = 465,
                ["security"] = "ssl",
                ["username"] = "",
                ["password"] = "",
                ["from_address"] = "",
                ["from_name"] = "ShitBotUltra",
                ["recipient_domain"] = "qq.com",
                ["subject_template"] = "",
                ["body_template"] = "",
                ["allow_insecure_remote"] = false
            }
        },
        ["webui"] = true
    };

    private static JsonObject ExtractSections(JsonObject root)
    {
        var sections = new JsonObject();
        foreach (var name in SectionNames)
        {
            sections[name] = root[name]?.DeepClone()
                ?? (name is "database" or "binding" or "rendering" or "password_reset" ? new JsonObject() : new JsonArray());
        }
        if (sections["database"] is JsonObject db && db["driver"] is null)
            db["driver"] = "sqlite";
        return sections;
    }

    private static async Task ValidateWithCoreHostIfAvailableAsync(
        string yamlText,
        string? coreExecutablePath,
        CancellationToken cancellationToken)
    {
        var candidate = !string.IsNullOrWhiteSpace(coreExecutablePath) && File.Exists(coreExecutablePath)
            ? coreExecutablePath
            : DesktopPaths.BundledCoreHostPath;
        if (!File.Exists(candidate)) return;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        var psi = new ProcessStartInfo
        {
            FileName = candidate,
            Arguments = "config validate --file -",
            WorkingDirectory = Path.GetDirectoryName(candidate)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start sbu.exe for config validation.");
        try
        {
            await process.StandardInput.WriteAsync(yamlText.AsMemory(), timeout.Token);
            await process.StandardInput.FlushAsync(timeout.Token);
            process.StandardInput.Close();

            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (process.ExitCode == 0) return;

            var detail = ExtractValidationErrors(stdout);
            if (!string.IsNullOrWhiteSpace(detail))
                throw new InvalidDataException(detail);
            throw new InvalidDataException(string.IsNullOrWhiteSpace(stderr) ? "Core rejected the configuration." : stderr.Trim());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("Timed out validating configuration with sbu.exe.");
        }
    }

    private static string ExtractValidationErrors(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(stdout);
            if (doc.RootElement.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array)
            {
                var items = errs.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString())
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToArray();
                if (items.Length > 0) return string.Join("; ", items!);
            }
        }
        catch (JsonException) { }
        return string.Empty;
    }

    private static Task WriteAtomicTextAsync(string path, string content, CancellationToken cancellationToken) =>
        WriteAtomicBytesAsync(path, new UTF8Encoding(false).GetBytes(content), cancellationToken);

    private static async Task WriteAtomicBytesAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tempPath = string.Concat(path, ".", Guid.NewGuid().ToString("N"), ".tmp");
        try
        {
            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    // -------------------------------------------------------------------------
    // Deterministic YAML subset parser & emitter compatible with Core's yaml.v3
    // -------------------------------------------------------------------------

    public static JsonObject ParseConfigDocument(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.TrimStart();
        if (trimmed.StartsWith('{'))
        {
            return JsonNode.Parse(trimmed) as JsonObject
                ?? throw new InvalidDataException("Configuration root must be a YAML/JSON object.");
        }

        var lines = PreprocessYamlLines(text);
        if (lines.Count == 0) return new JsonObject();
        var index = 0;
        var rootNode = ParseBlock(lines, ref index, lines[0].Indent);
        return rootNode as JsonObject
            ?? throw new InvalidDataException("Configuration root must be a YAML mapping.");
    }

    public static string SerializeYaml(JsonObject root)
    {
        var sb = new StringBuilder(1024);
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in TopLevelOrder)
        {
            if (root.TryGetPropertyValue(key, out var val) && emitted.Add(key))
                WriteMappingEntry(sb, key, val, 0);
        }
        foreach (var entry in root)
        {
            if (emitted.Add(entry.Key))
                WriteMappingEntry(sb, entry.Key, entry.Value, 0);
        }
        return sb.ToString();
    }

    private readonly record struct YamlLine(int LineNumber, int Indent, string Content);

    private static List<YamlLine> PreprocessYamlLines(string text)
    {
        var result = new List<YamlLine>();
        var rawLines = DisplayFormatters.NormalizeLineEndings(text).Split('\n');
        for (var i = 0; i < rawLines.Length; i++)
        {
            var raw = rawLines[i];
            if (raw.Length > 0 && raw[0] == '\t')
                throw new InvalidDataException($"Tab indentation is not supported in config.yaml (line {i + 1}).");

            var stripped = StripYamlComment(raw).TrimEnd();
            if (string.IsNullOrWhiteSpace(stripped)) continue;
            var trimmed = stripped.Trim();
            if (trimmed is "---" or "...") continue;

            var indent = 0;
            while (indent < stripped.Length && stripped[indent] == ' ') indent++;
            if (indent < stripped.Length && stripped[indent] == '\t')
                throw new InvalidDataException($"Tab indentation is not supported in config.yaml (line {i + 1}).");

            var content = stripped[indent..];
            if (content.StartsWith("&", StringComparison.Ordinal) || content.StartsWith("*", StringComparison.Ordinal) || content.StartsWith("<<:", StringComparison.Ordinal))
                throw new InvalidDataException($"YAML anchors/aliases are not supported by form editing (line {i + 1}).");

            result.Add(new YamlLine(i + 1, indent, content));
        }
        return result;
    }

    private static string StripYamlComment(string line)
    {
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quote == '"' && ch == '\\') { i++; continue; }
            if (quote == '\'' && ch == '\'' && i + 1 < line.Length && line[i + 1] == '\'') { i++; continue; }
            if (ch == quote) quote = '\0';
            else if (quote == '\0' && ch is '\'' or '"') quote = ch;
            else if (quote == '\0' && ch == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
                return line[..i];
        }
        return line;
    }

    private static JsonNode? ParseBlock(List<YamlLine> lines, ref int index, int expectedIndent)
    {
        if (index >= lines.Count) return null;
        return IsSequenceItem(lines[index].Content)
            ? ParseSequence(lines, ref index, expectedIndent)
            : ParseMapping(lines, ref index, expectedIndent);
    }

    private static bool IsSequenceItem(string content) =>
        content == "-" || (content.StartsWith('-') && content.Length > 1 && char.IsWhiteSpace(content[1]));

    private static JsonObject ParseMapping(List<YamlLine> lines, ref int index, int mappingIndent)
    {
        var obj = new JsonObject();
        while (index < lines.Count)
        {
            var line = lines[index];
            if (line.Indent < mappingIndent) break;
            if (line.Indent > mappingIndent)
                throw new InvalidDataException($"Unexpected indentation at config.yaml line {line.LineNumber}.");
            if (IsSequenceItem(line.Content)) break;

            var colon = FindMappingSeparator(line.Content);
            if (colon < 0)
                throw new InvalidDataException($"Expected key: value at config.yaml line {line.LineNumber}.");

            var key = UnquoteScalar(line.Content[..colon].Trim());
            var rest = line.Content[(colon + 1)..].Trim();
            index++;

            if (rest.Length == 0)
            {
                if (index < lines.Count && (lines[index].Indent > mappingIndent ||
                    (lines[index].Indent == mappingIndent && IsSequenceItem(lines[index].Content))))
                {
                    obj[key] = ParseBlock(lines, ref index, lines[index].Indent);
                }
                else
                {
                    obj[key] = null;
                }
            }
            else
            {
                obj[key] = ParseInlineValue(rest, line.LineNumber);
            }
        }
        return obj;
    }

    private static JsonArray ParseSequence(List<YamlLine> lines, ref int index, int seqIndent)
    {
        var array = new JsonArray();
        while (index < lines.Count)
        {
            var line = lines[index];
            if (line.Indent < seqIndent) break;
            if (line.Indent > seqIndent)
                throw new InvalidDataException($"Unexpected sequence indentation at config.yaml line {line.LineNumber}.");
            if (!IsSequenceItem(line.Content)) break;

            var afterDash = line.Content.Length > 1 ? line.Content[1..].TrimStart() : string.Empty;
            var itemContentIndent = line.Indent + (line.Content.Length - afterDash.Length);
            index++;

            if (afterDash.Length == 0)
            {
                if (index < lines.Count && lines[index].Indent > seqIndent)
                    array.Add(ParseBlock(lines, ref index, lines[index].Indent));
                else
                    array.Add((JsonNode?)null);
                continue;
            }

            var colon = FindMappingSeparator(afterDash);
            if (colon >= 0 && !afterDash.StartsWith('{') && !afterDash.StartsWith('['))
            {
                // Inline first key of a mapping item inside sequence: `- id: foo`
                var itemObj = new JsonObject();
                var firstKey = UnquoteScalar(afterDash[..colon].Trim());
                var firstRest = afterDash[(colon + 1)..].Trim();
                if (firstRest.Length == 0)
                {
                    if (index < lines.Count && (lines[index].Indent > itemContentIndent ||
                        (lines[index].Indent == itemContentIndent && IsSequenceItem(lines[index].Content))))
                    {
                        itemObj[firstKey] = ParseBlock(lines, ref index, lines[index].Indent);
                    }
                    else
                    {
                        itemObj[firstKey] = null;
                    }
                }
                else
                {
                    itemObj[firstKey] = ParseInlineValue(firstRest, line.LineNumber);
                }

                // Remaining keys at itemContentIndent
                while (index < lines.Count && lines[index].Indent == itemContentIndent && !IsSequenceItem(lines[index].Content))
                {
                    var nextLine = lines[index];
                    var nextColon = FindMappingSeparator(nextLine.Content);
                    if (nextColon < 0)
                        throw new InvalidDataException($"Expected key: value at config.yaml line {nextLine.LineNumber}.");
                    var k = UnquoteScalar(nextLine.Content[..nextColon].Trim());
                    var r = nextLine.Content[(nextColon + 1)..].Trim();
                    index++;
                    if (r.Length == 0)
                    {
                        if (index < lines.Count && (lines[index].Indent > itemContentIndent ||
                            (lines[index].Indent == itemContentIndent && IsSequenceItem(lines[index].Content))))
                        {
                            itemObj[k] = ParseBlock(lines, ref index, lines[index].Indent);
                        }
                        else
                        {
                            itemObj[k] = null;
                        }
                    }
                    else
                    {
                        itemObj[k] = ParseInlineValue(r, nextLine.LineNumber);
                    }
                }
                array.Add((JsonNode?)itemObj);
            }
            else
            {
                array.Add(ParseInlineValue(afterDash, line.LineNumber));
            }
        }
        return array;
    }

    private static int FindMappingSeparator(string content)
    {
        var quote = '\0';
        for (var i = 0; i < content.Length; i++)
        {
            var ch = content[i];
            if (quote == '"' && ch == '\\') { i++; continue; }
            if (quote == '\'' && ch == '\'' && i + 1 < content.Length && content[i + 1] == '\'') { i++; continue; }
            if (ch == quote) quote = '\0';
            else if (quote == '\0' && ch is '\'' or '"') quote = ch;
            else if (quote == '\0' && ch == ':' && (i + 1 == content.Length || char.IsWhiteSpace(content[i + 1])))
                return i;
        }
        return -1;
    }

    private static JsonNode? ParseInlineValue(string raw, int lineNumber)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith('['))
        {
            if (!trimmed.EndsWith(']'))
                throw new InvalidDataException($"Unterminated flow sequence at config.yaml line {lineNumber}.");
            var inner = trimmed[1..^1].Trim();
            var arr = new JsonArray();
            if (inner.Length == 0) return arr;
            foreach (var part in SplitFlowItems(inner, lineNumber))
                arr.Add(ParseInlineValue(part, lineNumber));
            return arr;
        }
        if (trimmed.StartsWith('{'))
        {
            if (!trimmed.EndsWith('}'))
                throw new InvalidDataException($"Unterminated flow mapping at config.yaml line {lineNumber}.");
            var inner = trimmed[1..^1].Trim();
            var obj = new JsonObject();
            if (inner.Length == 0) return obj;
            foreach (var part in SplitFlowItems(inner, lineNumber))
            {
                var sep = FindMappingSeparator(part);
                if (sep < 0) throw new InvalidDataException($"Invalid flow mapping entry at config.yaml line {lineNumber}.");
                var k = UnquoteScalar(part[..sep].Trim());
                var v = part[(sep + 1)..].Trim();
                obj[k] = v.Length == 0 ? null : ParseInlineValue(v, lineNumber);
            }
            return obj;
        }
        if (trimmed.StartsWith('"'))
            return JsonValue.Create(UnquoteDouble(trimmed, lineNumber));
        if (trimmed.StartsWith('\''))
            return JsonValue.Create(UnquoteSingle(trimmed, lineNumber));

        if (trimmed is "null" or "~") return null;
        if (trimmed is "true" or "True" or "TRUE") return JsonValue.Create(true);
        if (trimmed is "false" or "False" or "FALSE") return JsonValue.Create(false);

        if ((trimmed.Length == 1 || (trimmed[0] != '0' && !(trimmed[0] == '-' && trimmed.Length > 2 && trimmed[1] == '0')))
            && long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
        {
            return JsonValue.Create(intVal);
        }
        if (trimmed.Contains('.') && double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal)
            && !double.IsNaN(dblVal) && !double.IsInfinity(dblVal))
        {
            return JsonValue.Create(dblVal);
        }
        return JsonValue.Create(trimmed);
    }

    private static List<string> SplitFlowItems(string inner, int lineNumber)
    {
        var items = new List<string>();
        var quote = '\0';
        var depth = 0;
        var start = 0;
        for (var i = 0; i < inner.Length; i++)
        {
            var ch = inner[i];
            if (quote == '"' && ch == '\\') { i++; continue; }
            if (quote == '\'' && ch == '\'' && i + 1 < inner.Length && inner[i + 1] == '\'') { i++; continue; }
            if (ch == quote) quote = '\0';
            else if (quote == '\0' && ch is '\'' or '"') quote = ch;
            else if (quote == '\0')
            {
                if (ch is '[' or '{') depth++;
                else if (ch is ']' or '}')
                {
                    depth--;
                    if (depth < 0) throw new InvalidDataException($"Mismatched flow delimiter at config.yaml line {lineNumber}.");
                }
                else if (ch == ',' && depth == 0)
                {
                    items.Add(inner[start..i].Trim());
                    start = i + 1;
                }
            }
        }
        if (quote != '\0' || depth != 0)
            throw new InvalidDataException($"Unterminated flow value at config.yaml line {lineNumber}.");
        var tail = inner[start..].Trim();
        if (tail.Length > 0) items.Add(tail);
        return items;
    }

    private static string UnquoteScalar(string raw) =>
        raw.StartsWith('"') ? UnquoteDouble(raw, 0) : raw.StartsWith('\'') ? UnquoteSingle(raw, 0) : raw;

    private static string UnquoteSingle(string raw, int lineNumber)
    {
        if (raw.Length < 2 || !raw.EndsWith('\''))
            throw new InvalidDataException($"Unterminated single-quoted YAML string at line {lineNumber}.");
        return raw[1..^1].Replace("''", "'", StringComparison.Ordinal);
    }

    private static string UnquoteDouble(string raw, int lineNumber)
    {
        try
        {
            return JsonSerializer.Deserialize(raw, CoreJsonContext.Default.String)
                ?? throw new InvalidDataException($"Invalid double-quoted YAML string at line {lineNumber}.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid double-quoted YAML string at line {lineNumber}: {ex.Message}");
        }
    }

    private static void WriteMappingEntry(StringBuilder sb, string key, JsonNode? value, int indent)
    {
        sb.Append(' ', indent);
        sb.Append(FormatScalarKey(key));
        sb.Append(':');
        switch (value)
        {
            case null:
                sb.Append(" null\n");
                break;
            case JsonObject obj when obj.Count == 0:
                sb.Append(" {}\n");
                break;
            case JsonObject obj:
                sb.Append('\n');
                foreach (var child in obj)
                    WriteMappingEntry(sb, child.Key, child.Value, indent + 2);
                break;
            case JsonArray arr when arr.Count == 0:
                sb.Append(" []\n");
                break;
            case JsonArray arr:
                sb.Append('\n');
                WriteSequenceItems(sb, arr, indent + 2);
                break;
            default:
                sb.Append(' ');
                sb.Append(FormatScalarValue(value));
                sb.Append('\n');
                break;
        }
    }

    private static void WriteSequenceItems(StringBuilder sb, JsonArray arr, int indent)
    {
        foreach (var item in arr)
        {
            sb.Append(' ', indent);
            switch (item)
            {
                case null:
                    sb.Append("- null\n");
                    break;
                case JsonObject obj when obj.Count == 0:
                    sb.Append("- {}\n");
                    break;
                case JsonObject obj:
                    var first = true;
                    foreach (var prop in obj)
                    {
                        if (first)
                        {
                            first = false;
                            sb.Append("- ");
                            sb.Append(FormatScalarKey(prop.Key));
                            sb.Append(':');
                            WriteAfterColon(sb, prop.Value, indent + 2);
                        }
                        else
                        {
                            WriteMappingEntry(sb, prop.Key, prop.Value, indent + 2);
                        }
                    }
                    break;
                case JsonArray nested when nested.Count == 0:
                    sb.Append("- []\n");
                    break;
                case JsonArray nested:
                    sb.Append("-\n");
                    WriteSequenceItems(sb, nested, indent + 2);
                    break;
                default:
                    sb.Append("- ");
                    sb.Append(FormatScalarValue(item));
                    sb.Append('\n');
                    break;
            }
        }
    }

    private static void WriteAfterColon(StringBuilder sb, JsonNode? value, int nestedIndent)
    {
        switch (value)
        {
            case null:
                sb.Append(" null\n");
                break;
            case JsonObject obj when obj.Count == 0:
                sb.Append(" {}\n");
                break;
            case JsonObject obj:
                sb.Append('\n');
                foreach (var child in obj)
                    WriteMappingEntry(sb, child.Key, child.Value, nestedIndent + 2);
                break;
            case JsonArray arr when arr.Count == 0:
                sb.Append(" []\n");
                break;
            case JsonArray arr:
                sb.Append('\n');
                WriteSequenceItems(sb, arr, nestedIndent + 2);
                break;
            default:
                sb.Append(' ');
                sb.Append(FormatScalarValue(value));
                sb.Append('\n');
                break;
        }
    }

    private static string FormatScalarKey(string key) =>
        NeedsYamlQuotes(key) ? FormatYamlString(key) : key;

    private static string FormatScalarValue(JsonNode node)
    {
        if (node is JsonValue val)
        {
            if (val.TryGetValue<bool>(out var b)) return b ? "true" : "false";
            if (val.TryGetValue<long>(out var l)) return l.ToString(CultureInfo.InvariantCulture);
            if (val.TryGetValue<int>(out var i)) return i.ToString(CultureInfo.InvariantCulture);
            if (val.TryGetValue<double>(out var d)) return d.ToString("G", CultureInfo.InvariantCulture);
            if (val.TryGetValue<decimal>(out var dec)) return dec.ToString(CultureInfo.InvariantCulture);
            if (val.TryGetValue<string>(out var s)) return NeedsYamlQuotes(s) ? FormatYamlString(s) : s;
            var raw = val.ToJsonString();
            return raw;
        }
        return FormatYamlString(node.ToJsonString());
    }

    private static bool NeedsYamlQuotes(string value)
    {
        if (value.Length == 0) return true;
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])) return true;
        if (value is "true" or "True" or "TRUE" or "false" or "False" or "FALSE" or "null" or "Null" or "NULL" or "~" or "yes" or "no" or "on" or "off")
            return true;
        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return true;
        if (value[0] is '-' or '?' or ':' or '[' or ']' or '{' or '}' or '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`')
            return true;
        foreach (var ch in value)
        {
            if (char.IsControl(ch) || ch is '"' or '\'' or '{' or '}' or '[' or ']')
                return true;
        }
        return value.Contains(": ", StringComparison.Ordinal) || value.Contains(" #", StringComparison.Ordinal);
    }

    private static string FormatYamlString(string value)
    {
        var hasControl = false;
        foreach (var ch in value)
        {
            if (char.IsControl(ch)) { hasControl = true; break; }
        }
        if (!hasControl)
            return string.Concat("'", value.Replace("'", "''", StringComparison.Ordinal), "'");
        return JsonSerializer.Serialize(value, CoreJsonContext.Default.String);
    }
}
