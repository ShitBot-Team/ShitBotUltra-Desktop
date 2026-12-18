using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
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
        services.AddTransient<GroupsPage>();
        services.AddTransient<ConnectionsPage>();
        services.AddTransient<EventsPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<LogsPage>();
        services.AddTransient<PluginsPage>();
        services.AddTransient<TemplatesPage>();
        services.AddTransient<ImportsPage>();
        services.AddTransient<UpdatesPage>();
        services.AddTransient<SectionsPage>();
        services.AddTransient<TasksPage>();
        services.AddTransient<PlayersPage>();
        services.AddTransient<BindingsPage>();
        services.AddTransient<ActionsPage>();

        return services.BuildServiceProvider();
    }
}
