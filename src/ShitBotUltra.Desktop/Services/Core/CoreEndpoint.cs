namespace shitbotteam.ultra.desktop.Services;

public static class CoreEndpoint
{
    public const int DefaultPort = 17880;
    public static int? LaunchPortOverride { get; set; }

    public static Uri FixedLocal(int port)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        return new Uri($"http://127.0.0.1:{port}/", UriKind.Absolute);
    }

    public static Uri BuildWebSocketUri(Uri httpEndpoint, string? afterEventId = null)
    {
        ArgumentNullException.ThrowIfNull(httpEndpoint);
        var normalized = Parse(httpEndpoint.AbsoluteUri);
        var builder = new UriBuilder(normalized)
        {
            Scheme = normalized.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
            Path = "/api/v1/ws"
        };
        if (!string.IsNullOrWhiteSpace(afterEventId) && ulong.TryParse(afterEventId, out var id))
            builder.Query = $"after={id}";
        return builder.Uri;
    }

    public static bool TryParsePort(string? value, out int port)
    {
        port = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        return int.TryParse(value.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out port)
            && port is >= 1 and <= 65535;
    }

    public static int? ParsePortFromArgs(string[]? args)
    {
        if (args is null || args.Length == 0) return null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i]?.Trim();
            if (string.IsNullOrEmpty(arg)) continue;
            if ((arg.Equals("--port", StringComparison.OrdinalIgnoreCase) || arg.Equals("-p", StringComparison.OrdinalIgnoreCase))
                && i + 1 < args.Length
                && TryParsePort(args[i + 1], out var nextPort))
            {
                return nextPort;
            }
            if (arg.StartsWith("--port=", StringComparison.OrdinalIgnoreCase)
                && TryParsePort(arg["--port=".Length..], out var eqPort))
            {
                return eqPort;
            }
            if (arg.StartsWith("-p=", StringComparison.OrdinalIgnoreCase)
                && TryParsePort(arg["-p=".Length..], out var shortEqPort))
            {
                return shortEqPort;
            }
        }
        return null;
    }

    public static Uri Parse(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var endpoint))
        {
            throw new ArgumentException("Enter an absolute Core URL.", nameof(value));
        }

        if ((endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.UserInfo)
            || !string.IsNullOrEmpty(endpoint.Query)
            || !string.IsNullOrEmpty(endpoint.Fragment)
            || endpoint.AbsolutePath is not ("/" or ""))
        {
            throw new ArgumentException("The Core URL must contain only an HTTP(S) scheme, host and optional port.", nameof(value));
        }

        if (!endpoint.IsLoopback && endpoint.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Remote Core connections must use HTTPS.", nameof(value));
        }

        return new UriBuilder(endpoint) { Path = "/" }.Uri;
    }

    public static string Normalize(string value) => Parse(value).AbsoluteUri;
}
