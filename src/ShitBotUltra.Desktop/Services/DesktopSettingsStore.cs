using System.Text.Json;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public sealed class DesktopSettingsStore
{
    private readonly string _settingsPath = Path.Combine(
        DesktopPaths.ExecutableDirectory,
        "desktop.settings.json");

    public async Task<DesktopSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_settingsPath))
        {
            return new DesktopSettings();
        }

        try
        {
            await using var stream = new FileStream(
                _settingsPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                useAsync: true);

            var settings = await JsonSerializer.DeserializeAsync(
                stream,
                CoreJsonContext.PrettyDefault.DesktopSettings,
                cancellationToken) ?? new DesktopSettings();

            var port = settings.CorePort is >= 1 and <= 65535
                ? settings.CorePort
                : (Uri.TryCreate(settings.CoreEndpoint, UriKind.Absolute, out var parsed) && parsed.Port is >= 1 and <= 65535
                    ? parsed.Port
                    : DesktopSettings.DefaultCorePort);

            return (settings with
            {
                CorePort = port,
                CoreEndpoint = string.IsNullOrWhiteSpace(settings.CoreEndpoint)
                    ? Services.CoreEndpoint.FixedLocal(port).AbsoluteUri
                    : settings.CoreEndpoint,
                CliExecutablePath = string.IsNullOrWhiteSpace(settings.CliExecutablePath)
                    ? new DesktopSettings().CliExecutablePath
                    : settings.CliExecutablePath,
                CliArguments = string.IsNullOrWhiteSpace(settings.CliArguments)
                    ? DesktopSettings.DefaultCliArguments
                    : settings.CliArguments,
                HiddenTelemetryNodes = settings.HiddenTelemetryNodes ?? []
            }).NormalizeAppearance();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Desktop settings are invalid JSON. The original file was left unchanged.", exception);
        }
    }

    public async Task SaveAsync(DesktopSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings = settings.NormalizeAppearance();
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);

        var temporaryPath = string.Concat(_settingsPath, ".", Guid.NewGuid().ToString("N"), ".tmp");
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                options: FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, settings, CoreJsonContext.PrettyDefault.DesktopSettings, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, _settingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
