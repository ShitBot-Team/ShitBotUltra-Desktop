using Avalonia.Controls;
using Avalonia.Threading;

namespace shitbotteam.ultra.desktop.Services;

/// <summary>
/// Owns the system notification-area tray icon using Avalonia's Win32 shell host
/// while letting <see cref="MainWindow"/> coordinate hide-on-close and graceful shutdown.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Window _window;
    private readonly TrayIcon _trayIcon;
    private readonly NativeMenuItem _openItem;
    private readonly NativeMenuItem _exitItem;
    private bool _minimizeOnClose;
    private bool _disposed;

    public event Action? ExitRequested;

    public bool MinimizeOnClose
    {
        get => _minimizeOnClose;
        set
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _minimizeOnClose = value;
            _trayIcon.IsVisible = value;
        }
    }

    public TrayIconService(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;

        _openItem = new NativeMenuItem(LocalizationService.Current.IsChinese ? "打开控制台" : "Open ShitBotUltra Desktop");
        _openItem.Click += (_, _) => Restore();
        _exitItem = new NativeMenuItem(LocalizationService.Current.IsChinese ? "退出" : "Exit");
        _exitItem.Click += (_, _) => Dispatcher.UIThread.Post(() => ExitRequested?.Invoke());

        var menu = new NativeMenu();
        menu.Items.Add(_openItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(_exitItem);

        WindowIcon? icon = null;
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            icon = new WindowIcon(iconPath);
        }

        _trayIcon = new TrayIcon
        {
            ToolTipText = "ShitBotUltra Desktop",
            Icon = icon,
            Menu = menu,
            IsVisible = false
        };
        _trayIcon.Clicked += (_, _) => Restore();
        LocalizationService.Current.LanguageChanged += OnLanguageChanged;
    }

    public void Restore()
    {
        if (_disposed) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _window.Show();
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    private void OnLanguageChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _openItem.Header = LocalizationService.Current.IsChinese ? "打开控制台" : "Open ShitBotUltra Desktop";
            _exitItem.Header = LocalizationService.Current.IsChinese ? "退出" : "Exit";
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        LocalizationService.Current.LanguageChanged -= OnLanguageChanged;
        _trayIcon.IsVisible = false;
        _trayIcon.Dispose();
    }
}
