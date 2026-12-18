namespace shitbotteam.ultra.desktop.Models;

public sealed record DesktopSettings
{
    public const int DefaultCorePort = 17880;

    public int CorePort { get; init; } = DefaultCorePort;

    public string CoreEndpoint { get; init; } = "http://127.0.0.1:17880/";

    public string CliExecutablePath { get; init; } = DesktopPaths.BundledCoreHostPath;

    public const string DefaultCliArguments = "serve";

    public string CliArguments { get; init; } = DefaultCliArguments;

    public int EffectivePort(int? cliPortOverride = null)
    {
        if (cliPortOverride is >= 1 and <= 65535) return cliPortOverride.Value;
        if (CorePort is >= 1 and <= 65535) return CorePort;
        if (Uri.TryCreate(CoreEndpoint, UriKind.Absolute, out var uri) && uri.Port is >= 1 and <= 65535)
            return uri.Port;
        return DefaultCorePort;
    }

    // Fresh installs start and sign in to the bundled local host; persisted preferences win.
    public bool StartCoreOnLaunch { get; init; } = true;

    public bool MinimizeToTrayOnClose { get; init; }

    // Old settings files omit this field and follow the Windows UI language.
    public string Language { get; init; } = "system";

    // Dashboard resource telemetry module visibility & per-server hiding.
    public bool ShowHostTelemetry { get; init; } = true;

    public bool ShowServerTelemetry { get; init; } = true;

    public bool TelemetryAutoRefresh { get; init; } = true;

    public string[] HiddenTelemetryNodes { get; init; } = [];
}

public static class DesktopPaths
{
    // AppContext.BaseDirectory is the .NET single-file extraction directory.
    // Environment.ProcessPath instead identifies the EXE the user launched.
    public static string ExecutableDirectory
    {
        get
        {
            var executablePath = Environment.ProcessPath;
            var directory = string.IsNullOrWhiteSpace(executablePath)
                ? null
                : Path.GetDirectoryName(executablePath);
            return Path.GetFullPath(string.IsNullOrWhiteSpace(directory)
                ? AppContext.BaseDirectory
                : directory);
        }
    }

    public static string BundledCoreHostPath => Path.Combine(AppContext.BaseDirectory, "sbu.exe");
}

public static class CorePaths
{
    public static string GetDefaultConfigDirectory()
    {
        return DesktopPaths.ExecutableDirectory;
    }

    public static string GetAdminCredentialPath(string configDirectory)
    {
        return Path.Combine(configDirectory, "secrets", "admin.token");
    }
}
