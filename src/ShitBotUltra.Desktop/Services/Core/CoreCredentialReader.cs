using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public static class CoreCredentialReader
{
    private static readonly Regex Reference = new(@"^(file|env):([A-Za-z0-9][A-Za-z0-9_.-]{0,63})$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));

    public static async Task<string?> TryReadAdminTokenAsync(
        string configDirectory, CancellationToken cancellationToken = default)
    {
        var reference = await AdminTokenReferenceAsync(configDirectory, cancellationToken);
        var match = Reference.Match(reference);
        if (!match.Success)
            throw new InvalidDataException("The local Core admin_token must be a file: or env: reference. Use advanced connection settings for other credential layouts.");
        var kind = match.Groups[1].Value;
        var name = match.Groups[2].Value;
        string? token;
        if (kind == "env")
        {
            token = Environment.GetEnvironmentVariable(name);
        }
        else
        {
            var path = Path.Combine(configDirectory, "secrets", name);
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (file.Length is <= 0 or > 4098 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("The local admin token file size or file type is invalid.");
            token = await File.ReadAllTextAsync(path, new UTF8Encoding(false, true), cancellationToken);
        }
        token = token?.Trim();
        if (string.IsNullOrEmpty(token)) return null;
        var bytes = Encoding.UTF8.GetByteCount(token);
        if (bytes is < 8 or > 4096 || token.Contains('\r') || token.Contains('\n') || token.Contains('\0'))
            throw new InvalidDataException("The local admin token must contain 8-4096 UTF-8 bytes and no control separators.");
        return token;
    }

    // Read only Core's generated literal http.admin_token. Complex YAML stays
    // with Core; it must never cause us to select a different credential.
    private static async Task<string> AdminTokenReferenceAsync(string directory, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, "config.yaml");
        var info = new FileInfo(path);
        if (!info.Exists) return "file:admin.token";
        if (info.Length > 2 * 1024 * 1024)
            throw new InvalidDataException("The Core configuration exceeds the supported size.");
        var text = await File.ReadAllTextAsync(path, cancellationToken);
        if (text.TrimStart().StartsWith('{'))
        {
            using var json = JsonDocument.Parse(text);
            if (json.RootElement.TryGetProperty("http", out var http) &&
                http.TryGetProperty("admin_token", out var token))
                return token.GetString() ?? throw ComplexCredential();
            return "file:admin.token";
        }
        var inHttp = false;
        var httpSeen = false;
        var fieldIndent = -1;
        string? reference = null;
        foreach (var source in text.Split('\n'))
        {
            var line = StripComment(source.TrimEnd('\r')).TrimEnd();
            if (string.IsNullOrWhiteSpace(line) || line.Trim() is "---" or "...") continue;
            var indent = line.Length - line.TrimStart(' ').Length;
            if (line[0] == '\t') throw ComplexCredential();
            var content = line[indent..];
            if (inHttp && fieldIndent >= 0 && indent > fieldIndent) continue;
            if (inHttp && content.StartsWith('-')) continue;
            var separator = content.IndexOf(':');
            if (separator < 0) { if (inHttp) throw ComplexCredential(); continue; }
            var key = content[..separator].Trim().Trim('\'', '"');
            var value = content[(separator + 1)..].Trim();
            if (indent == 0)
            {
                inHttp = key == "http";
                if (key == "<<") throw ComplexCredential();
                if (!inHttp) continue;
                if (httpSeen || value.Length != 0) throw ComplexCredential();
                httpSeen = true;
                fieldIndent = -1;
                continue;
            }
            if (!inHttp) continue;
            if (fieldIndent < 0) fieldIndent = indent;
            if (indent < fieldIndent) throw ComplexCredential();
            if (key == "<<") throw ComplexCredential();
            if (key != "admin_token") continue;
            if (reference is not null) throw ComplexCredential();
            reference = Scalar(value);
        }
        return reference ?? "file:admin.token";
    }

    private static string Scalar(string value)
    {
        if (value.StartsWith('"'))
            return JsonSerializer.Deserialize(value, CoreJsonContext.Default.String) ?? throw ComplexCredential();
        if (value.StartsWith('\''))
        {
            if (!value.EndsWith('\'') || value.Length < 2) throw ComplexCredential();
            return value[1..^1].Replace("''", "'");
        }
        return value;
    }

    private static string StripComment(string value)
    {
        var quote = '\0';
        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            if (quote == '"' && current == '\\') { index++; continue; }
            if (quote == '\'' && current == '\'' && index + 1 < value.Length && value[index + 1] == '\'') { index++; continue; }
            if (current == quote) quote = '\0';
            else if (quote == '\0' && current is '\'' or '"') quote = current;
            else if (quote == '\0' && current == '#' && (index == 0 || char.IsWhiteSpace(value[index - 1]))) return value[..index];
        }
        return value;
    }

    private static InvalidDataException ComplexCredential() => new(
        "Automatic local sign-in supports a literal http.admin_token in generated YAML or JSON. Enter the token in advanced connection settings for YAML anchors, merges or flow mappings.");
}
