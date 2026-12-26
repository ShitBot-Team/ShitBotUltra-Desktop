namespace shitbotteam.ultra.desktop.Models;

public sealed record DesktopSettings
{
    public const int DefaultCorePort = 17880;

    public int CorePort { get; set; } = DefaultCorePort;

    public string CoreEndpoint { get; set; } = "http://127.0.0.1:17880/";

    public string CliExecutablePath { get; set; } = DesktopPaths.BundledCoreHostPath;

    public const string DefaultCliArguments = "serve";

    public string CliArguments { get; set; } = DefaultCliArguments;

    public int EffectivePort(int? cliPortOverride = null)
    {
        if (cliPortOverride is >= 1 and <= 65535) return cliPortOverride.Value;
        if (CorePort is >= 1 and <= 65535) return CorePort;
        if (Uri.TryCreate(CoreEndpoint, UriKind.Absolute, out var uri) && uri.Port is >= 1 and <= 65535)
            return uri.Port;
        return DefaultCorePort;
    }

    // Fresh installs start and sign in to the bundled local host; persisted preferences win.
    public bool StartCoreOnLaunch { get; set; } = true;

    public bool MinimizeToTrayOnClose { get; set; }

    // Old settings files omit this field and follow the Windows UI language.
    public string Language { get; set; } = "system";

    // Dashboard resource telemetry module visibility & per-server hiding.
    public bool ShowHostTelemetry { get; set; } = true;

    public bool ShowServerTelemetry { get; set; } = true;

    public bool TelemetryAutoRefresh { get; set; } = true;

    public const double DefaultGlassBlurRadius = 18d;
    public const double MinGlassBlurRadius = 0d;
    public const double MaxGlassBlurRadius = 40d;
    public const double DefaultGlassSurfaceOpacity = 0.78d;
    public const double MinGlassSurfaceOpacity = 0.45d;
    public const double MaxGlassSurfaceOpacity = 0.95d;

    public string[] HiddenTelemetryNodes { get; set; } = [];

    public double GlassBlurRadius { get; set; } = DefaultGlassBlurRadius;

    public double GlassSurfaceOpacity { get; set; } = DefaultGlassSurfaceOpacity;

    public bool SidebarCollapsed { get; set; }

    public bool QuickStartDismissed { get; set; }

    public string? LastSeenAppVersion { get; set; }

    public DesktopSettings NormalizeAppearance() => this with
    {
        GlassBlurRadius = double.IsFinite(GlassBlurRadius)
            ? Math.Clamp(GlassBlurRadius, MinGlassBlurRadius, MaxGlassBlurRadius)
            : DefaultGlassBlurRadius,
        GlassSurfaceOpacity = double.IsFinite(GlassSurfaceOpacity)
            ? Math.Clamp(GlassSurfaceOpacity, MinGlassSurfaceOpacity, MaxGlassSurfaceOpacity)
            : DefaultGlassSurfaceOpacity,
        HiddenTelemetryNodes = HiddenTelemetryNodes ?? []
    };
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
