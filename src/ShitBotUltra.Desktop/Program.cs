using Avalonia;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        CoreEndpoint.LaunchPortOverride = CoreEndpoint.ParsePortFromArgs(args);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseWin32()
        .UseSkia()
        .With(new Win32PlatformOptions
        {
            // Windows 10 1809+ uses hardware ANGLE with Software fallback; Server 2012/2012 R2/2016
            // and headless VPS sessions use pure CPU Skia rendering directly for guaranteed startup.
            RenderingMode = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)
                ? [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software]
                : [Win32RenderingMode.Software]
        });
}
