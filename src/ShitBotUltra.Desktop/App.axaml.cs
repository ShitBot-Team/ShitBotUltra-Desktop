using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Pages;

namespace shitbotteam.ultra.desktop;

public partial class App : Application
{
    private static IServiceProvider Services { get; set; } = null!;
    public static MainWindow? MainWindowInstance { get; private set; }

    public static T GetService<T>() where T : notnull => Services.GetRequiredService<T>();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Services = ConfigureServices();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var window = Services.GetRequiredService<MainWindow>();
            MainWindowInstance = window;
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    public void ApplyGlassAppearance(double surfaceOpacity, bool glassEnabled, bool acrylicBackingActive)
    {
        var opacity = double.IsFinite(surfaceOpacity)
            ? Math.Clamp(surfaceOpacity, DesktopSettings.MinGlassSurfaceOpacity, DesktopSettings.MaxGlassSurfaceOpacity)
            : DesktopSettings.DefaultGlassSurfaceOpacity;
        foreach (var pair in Resources.ThemeDictionaries)
        {
            if (pair.Value is not ResourceDictionary dict) continue;
            var isDark = Equals(pair.Key, ThemeVariant.Dark)
                || string.Equals(pair.Key?.ToString(), "Dark", StringComparison.OrdinalIgnoreCase);
            UpdateThemeGlassBrushes(dict, isDark, opacity, glassEnabled, acrylicBackingActive);
        }
    }

    private static void UpdateThemeGlassBrushes(
        ResourceDictionary dict,
        bool isDark,
        double opacity,
        bool glassEnabled,
        bool acrylicBackingActive)
    {
        var surfaceTopAlpha = glassEnabled ? ToAlpha(opacity) : byte.MaxValue;
        var surfaceBottomAlpha = glassEnabled ? ToAlpha(Math.Max(0.40, opacity - 0.04)) : byte.MaxValue;
        var raisedAlpha = glassEnabled ? ToAlpha(Math.Max(0.38, opacity - 0.08)) : byte.MaxValue;
        var controlAlpha = glassEnabled ? ToAlpha(Math.Min(0.97, opacity + 0.08)) : byte.MaxValue;
        var sidebarTopAlpha = glassEnabled ? ToAlpha(Math.Max(0.42, opacity - 0.02)) : byte.MaxValue;
        var sidebarBottomAlpha = glassEnabled ? ToAlpha(Math.Max(0.40, opacity - 0.06)) : byte.MaxValue;
        var bgAlpha = glassEnabled && acrylicBackingActive
            ? ToAlpha(Math.Clamp(opacity + (isDark ? 0.08 : 0.05), 0.56, 0.93))
            : (byte)255;

        if (!isDark)
        {
            SetGradientAlphas(dict, "UltraBackgroundBrush",
                Color.FromArgb(bgAlpha, 239, 239, 242),
                Color.FromArgb(bgAlpha, 248, 248, 249),
                Color.FromArgb(bgAlpha, 234, 235, 238));
            SetGradientAlphas(dict, "UltraSurfaceBrush",
                Color.FromArgb(surfaceTopAlpha, 255, 255, 255),
                Color.FromArgb(surfaceBottomAlpha, 244, 245, 247));
            SetSolidColor(dict, "UltraRaisedBrush", Color.FromArgb(raisedAlpha, 244, 245, 247));
            SetSolidColor(dict, "UltraGlassControlBrush", Color.FromArgb(controlAlpha, 255, 255, 255));
            SetGradientAlphas(dict, "UltraSidebarBrush",
                Color.FromArgb(sidebarTopAlpha, 255, 255, 255),
                Color.FromArgb(sidebarBottomAlpha, 240, 241, 243));
        }
        else
        {
            SetGradientAlphas(dict, "UltraBackgroundBrush",
                Color.FromArgb(bgAlpha, 23, 24, 26),
                Color.FromArgb(bgAlpha, 28, 29, 32),
                Color.FromArgb(bgAlpha, 27, 28, 30));
            SetGradientAlphas(dict, "UltraSurfaceBrush",
                Color.FromArgb(surfaceTopAlpha, 35, 36, 39),
                Color.FromArgb(surfaceBottomAlpha, 30, 31, 34));
            SetSolidColor(dict, "UltraRaisedBrush", Color.FromArgb(raisedAlpha, 43, 44, 48));
            SetSolidColor(dict, "UltraGlassControlBrush", Color.FromArgb(controlAlpha, 50, 51, 54));
            SetGradientAlphas(dict, "UltraSidebarBrush",
                Color.FromArgb(sidebarTopAlpha, 35, 36, 39),
                Color.FromArgb(sidebarBottomAlpha, 29, 30, 33));
        }
    }

    private static byte ToAlpha(double opacity) =>
        (byte)Math.Clamp((int)Math.Round(opacity * 255d), 95, 250);

    private static void SetSolidColor(ResourceDictionary dict, string key, Color color)
    {
        if (dict.TryGetValue(key, out var value) && value is SolidColorBrush brush)
            brush.Color = color;
    }

    private static void SetGradientAlphas(ResourceDictionary dict, string key, params Color[] colors)
    {
        if (!dict.TryGetValue(key, out var value) || value is not LinearGradientBrush brush) return;
        for (var i = 0; i < colors.Length && i < brush.GradientStops.Count; i++)
            brush.GradientStops[i].Color = colors[i];
    }

    private static IServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton(new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            CheckCertificateRevocationList = true,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 16L * 1024 * 1024
        });

        services.AddSingleton<CoreApiClient>();
        services.AddSingleton<CoreLogService>();
        services.AddSingleton<DesktopSettingsStore>();
        services.AddSingleton<LocalConfigStore>();
        services.AddSingleton<CoreProcessManager>();
        services.AddSingleton<CoreEventStreamService>();
        services.AddSingleton<DesktopUpdateService>();
        services.AddSingleton<IUiDispatcher, AvaloniaDispatcher>();

        services.AddSingleton<MainWindow>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<GroupsViewModel>();
        services.AddSingleton<EventsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<LogsViewModel>();
        services.AddSingleton<PluginsViewModel>();
        services.AddSingleton<TemplatesViewModel>();
        services.AddSingleton<ImportsViewModel>();
        services.AddSingleton<UpdatesViewModel>();
        services.AddSingleton<SectionsViewModel>();
        services.AddSingleton<TasksViewModel>();
        services.AddSingleton<PlayersViewModel>();
        services.AddSingleton<BindingsViewModel>();
        services.AddSingleton<ActionsViewModel>();

        services.AddTransient<DashboardPage>();
        services.AddTransient<NodesPage>();
        services.AddTransient<AdaptersPage>();
        services.AddTransient<RoutesPage>();
        services.AddTransient<GroupsPage>();
        services.AddTransient<BindingRulesPage>();
        services.AddTransient<PasswordResetPage>();
        services.AddTransient<CommandsPage>();
        services.AddTransient<RenderingPage>();
        services.AddTransient<DatabasePage>();
        services.AddTransient<EventsPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<LogsPage>();
        services.AddTransient<PluginsPage>();
        services.AddTransient<TemplatesPage>();
        services.AddTransient<ImportsPage>();
        services.AddTransient<UpdatesPage>();
        services.AddTransient<TasksPage>();
        services.AddTransient<PlayersPage>();
        services.AddTransient<BindingsPage>();
        services.AddTransient<ActionsPage>();

        return services.BuildServiceProvider();
    }
}
