using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed record CoreInstanceInfo(
    [property: JsonPropertyName("instance_id")] string InstanceId,
    [property: JsonPropertyName("pid")] int ProcessId,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("started_at")] DateTimeOffset StartedAt)
{
    public Uri Endpoint => CoreInstanceDiscovery.LocalEndpoint(Url);
}

// Core publishes this hint after acquiring its configuration lock and making
// the listener ready. Authenticated status must still match InstanceId.
public static class CoreInstanceDiscovery
{
    public static async Task<CoreInstanceInfo?> TryReadAsync(
        string configurationDirectory, int? expectedProcessId = null,
        CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(configurationDirectory, "run", "instance.json");
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (file.Length is <= 0 or > 16 * 1024 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
            var value = await JsonSerializer.DeserializeAsync(stream, CoreJsonContext.Default.CoreInstanceInfo,
                cancellationToken);
            if (value is null || value.ProcessId <= 0 ||
                string.IsNullOrWhiteSpace(value.InstanceId) || value.InstanceId.Length > 128 ||
                value.InstanceId.Any(char.IsControl) || value.StartedAt == default ||
                value.StartedAt > DateTimeOffset.UtcNow.AddSeconds(30) ||
                expectedProcessId is not null && value.ProcessId != expectedProcessId) return null;
            _ = value.Endpoint;
            using var process = Process.GetProcessById(value.ProcessId);
            if (process.HasExited || value.StartedAt.UtcDateTime < process.StartTime.ToUniversalTime().AddSeconds(-3)) return null;
            return value;
        }
        catch (Exception exception) when (exception is IOException or JsonException or
            ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Metadata replacement and processes that just exited are normal
            // during startup/shutdown. No credential has been sent yet.
            return null;
        }
    }

    internal static Uri LocalEndpoint(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address))
            throw new ArgumentException("The local Core instance published an invalid URL.");
        var builder = new UriBuilder(address);
        if (IPAddress.TryParse(address.Host.Trim('[', ']'), out var ip))
        {
            if (ip.Equals(IPAddress.Any)) builder.Host = IPAddress.Loopback.ToString();
            if (ip.Equals(IPAddress.IPv6Any)) builder.Host = IPAddress.IPv6Loopback.ToString();
        }
        var endpoint = CoreEndpoint.Parse(builder.Uri.AbsoluteUri);
        if (!endpoint.IsLoopback || endpoint.Port <= 0)
            throw new ArgumentException("Automatic Core discovery requires a local listener.");
        return endpoint;
    }
}
