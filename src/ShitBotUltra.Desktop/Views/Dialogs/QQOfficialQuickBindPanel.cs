using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal sealed class QQOfficialQuickBindPanel : IDisposable
{
    private readonly CoreApiClient _api;
    private readonly LocalizationService _i18n;
    private readonly Action<string, string> _onBound;
    private readonly Action<string>? _onError;
    private readonly TopLevel? _topLevel;

    private readonly Border _root;
    private readonly Image _qrImage;
    private readonly TextBlock _qrPlaceholder;
    private readonly TextBlock _statusBadge;
    private readonly TextBlock _statusText;
    private readonly StackPanel _credentialsPanel;
    private readonly TextBlock _credentialsText;
    private readonly Button _actionBtn;
    private readonly Button _copyUrlBtn;
    private readonly Button _openUrlBtn;

    private CancellationTokenSource? _cts;
    private Bitmap? _bitmap;
    private string? _taskId;
    private string? _qrUrl;
    private int _generation;
    private bool _disposed;

    public Control View => _root;

    public QQOfficialQuickBindPanel(
        CoreApiClient api,
        TopLevel? topLevel,
        Action<string, string> onBound,
        Action<string>? onError = null,
        bool autoStart = true)
    {
        _api = api;
        _topLevel = topLevel;
        _i18n = LocalizationService.Current;
        _onBound = onBound;
        _onError = onError;

        _qrImage = new Image
        {
            Width = 160,
            Height = 160,
            Stretch = Stretch.Uniform,
            IsVisible = false
        };
        _qrPlaceholder = new TextBlock
        {
            Text = _i18n.Text("Ready to generate QR code"),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.Gray,
            FontSize = 12
        };

        var qrBox = new Border
        {
            Width = 172,
            Height = 172,
            Background = Brushes.White,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6),
            Child = new Grid { Children = { _qrPlaceholder, _qrImage } }
        };
        qrBox.Bind(Border.BorderBrushProperty, qrBox.GetResourceObservable("UltraBorderBrush"));

        _statusBadge = new TextBlock
        {
            Text = _i18n.Text("Ready"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        var badgeBorder = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 3),
            Child = _statusBadge
        };
        badgeBorder.Bind(Border.BackgroundProperty, badgeBorder.GetResourceObservable("UltraAccentSoftBrush"));
        _statusBadge.Bind(TextBlock.ForegroundProperty, _statusBadge.GetResourceObservable("UltraAccentBrush"));

        _statusText = new TextBlock
        {
            Text = _i18n.Text("Click generate to create an official QQ bot QR code."),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _statusText.Classes.Add("ultra-muted");

        _credentialsText = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        _credentialsPanel = new StackPanel { Spacing = 4, IsVisible = false };
        _credentialsPanel.Children.Add(_credentialsText);

        _actionBtn = new Button { Content = _i18n.Text("Generate QR Code") };
        _actionBtn.Classes.Add("ultra-primary");
        _actionBtn.Click += async (_, _) => await StartAsync();

        _copyUrlBtn = new Button { Content = _i18n.Text("Copy Link"), IsVisible = false };
        _copyUrlBtn.Classes.Add("ultra-secondary");
        _copyUrlBtn.Click += async (_, _) =>
        {
            if (string.IsNullOrEmpty(_qrUrl) || _topLevel?.Clipboard is null) return;
            await _topLevel.Clipboard.SetTextAsync(_qrUrl);
            _copyUrlBtn.Content = _i18n.Text("Copied");
        };

        _openUrlBtn = new Button { Content = _i18n.Text("Open in Browser"), IsVisible = false };
        _openUrlBtn.Classes.Add("ultra-secondary");
        _openUrlBtn.Click += (_, _) =>
        {
            if (Uri.TryCreate(_qrUrl, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.Host.Equals("q.qq.com", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var _ = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
                }
                catch { }
            }
        };

        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        buttons.Children.Add(_actionBtn);
        buttons.Children.Add(_copyUrlBtn);
        buttons.Children.Add(_openUrlBtn);

        var infoStack = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        infoStack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { badgeBorder, _statusText } });
        infoStack.Children.Add(_credentialsPanel);
        infoStack.Children.Add(buttons);

        var topGrid = new Grid { ColumnSpacing = 16, ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(qrBox, 0);
        Grid.SetColumn(infoStack, 1);
        topGrid.Children.Add(qrBox);
        topGrid.Children.Add(infoStack);

        var checklist = BuildChecklist(_i18n);

        var container = new StackPanel { Spacing = 12 };
        container.Children.Add(topGrid);
        container.Children.Add(checklist);

        _root = new Border { Child = container };
        _root.Classes.Add("ultra-subcard");

        if (!_api.IsAuthenticated)
        {
            _statusBadge.Text = _i18n.Text("Offline");
            _statusText.Text = _i18n.Text("QQ QR quick-create requires a live Core connection. Switch to manual entry or connect Core first.");
            _qrPlaceholder.Text = _i18n.Text("Core offline");
            _actionBtn.IsEnabled = false;
        }
        else if (autoStart)
        {
            Dispatcher.UIThread.Post(async () => await StartAsync());
        }
    }

    public static Control BuildChecklist(LocalizationService i18n)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock
        {
            Text = i18n.Text("Group full-message & proactive push checklist"),
            FontWeight = FontWeight.SemiBold,
            FontSize = 12
        });
        foreach (var line in new[]
        {
            "Core already defaults to GROUP_AND_C2C_EVENT (intents 33554432), decodes GROUP_MESSAGE_CREATE, and supports proactive sends.",
            "Tencent does not expose an API to silently enable group-wide message access. After scanning, add the bot to your QQ group on Mobile QQ, open Group Settings -> Bot Settings, select all group messages, and enable proactive group messages.",
            "If QQ Open Platform rejects requests by IP, add Core's public egress IP under Development -> Development Settings -> IP Allowlist on q.qq.com."
        })
        {
            var tb = new TextBlock
            {
                Text = "• " + i18n.Text(line),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11
            };
            tb.Classes.Add("ultra-muted");
            panel.Children.Add(tb);
        }
        var box = new Border { Child = panel };
        box.Classes.Add("ultra-subcard");
        return box;
    }

    public async Task StartAsync()
    {
        if (_disposed || !_api.IsAuthenticated) return;
        CancelActive();
        var gen = ++_generation;
        var cts = new CancellationTokenSource();
        _cts = cts;

        SetBitmap(null);
        _credentialsPanel.IsVisible = false;
        _copyUrlBtn.IsVisible = false;
        _openUrlBtn.IsVisible = false;
        _copyUrlBtn.Content = _i18n.Text("Copy Link");
        _statusBadge.Text = _i18n.Text("Starting");
        _statusText.Text = _i18n.Text("Requesting QQ Official QR bind task...");
        _qrPlaceholder.Text = _i18n.Text("Loading...");
        _actionBtn.Content = _i18n.Text("Refresh QR");

        try
        {
            var task = await _api.CreateQQOfficialBindTaskAsync(cts.Token);
            if (_disposed || gen != _generation)
            {
                _ = DeleteQuietlyAsync(task.Id);
                return;
            }
            _taskId = task.Id;
            _qrUrl = task.QrCodeUrl;
            var png = await _api.GetQQOfficialBindQrPngAsync(task.Id, cts.Token);
            if (_disposed || gen != _generation) return;

            using var ms = new MemoryStream(png, writable: false);
            SetBitmap(new Bitmap(ms));
            _statusBadge.Text = _i18n.Text("Waiting");
            _statusText.Text = _i18n.Text("Scan the QR code with Mobile QQ and confirm authorization.");
            _copyUrlBtn.IsVisible = !string.IsNullOrEmpty(_qrUrl);
            _openUrlBtn.IsVisible = !string.IsNullOrEmpty(_qrUrl);

            _ = PollLoopAsync(gen, task.Id, Math.Max(2, task.IntervalSeconds), cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (_disposed || gen != _generation) return;
            CancelActive();
            _statusBadge.Text = _i18n.Text("Error");
            _statusText.Text = ex.Message;
            _qrPlaceholder.Text = _i18n.Text("QR fetch failed");
            _actionBtn.Content = _i18n.Text("Retry QR");
            _onError?.Invoke(ex.Message);
        }
    }

    private async Task PollLoopAsync(int gen, string taskId, int intervalSeconds, CancellationToken ct)
    {
        try
        {
            while (!_disposed && gen == _generation && !ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), ct);
                var result = await _api.PollQQOfficialBindTaskAsync(taskId, ct);
                if (_disposed || gen != _generation) return;

                switch (result.Status)
                {
                    case "created":
                        _taskId = null;
                        SetBitmap(null);
                        _copyUrlBtn.IsVisible = false;
                        _openUrlBtn.IsVisible = false;
                        _qrPlaceholder.Text = _i18n.Text("Bound");
                        _statusBadge.Text = _i18n.Text("Bound");
                        _statusText.Text = _i18n.Text("QQ bot bound successfully. AppID and credential reference have been filled in.");
                        var appId = result.AppId ?? string.Empty;
                        var secretRef = result.SecretReference ?? string.Empty;
                        _credentialsText.Text = $"AppID: {appId}\nSecret Ref: {secretRef}";
                        _credentialsPanel.IsVisible = true;
                        _actionBtn.Content = _i18n.Text("Re-scan");
                        _onBound(appId, secretRef);
                        return;

                    case "expired":
                        _taskId = null;
                        SetBitmap(null);
                        _copyUrlBtn.IsVisible = false;
                        _openUrlBtn.IsVisible = false;
                        _qrPlaceholder.Text = _i18n.Text("Expired");
                        _statusBadge.Text = _i18n.Text("Expired");
                        _statusText.Text = result.Message ?? _i18n.Text("QR code expired. Generate a new one.");
                        _actionBtn.Content = _i18n.Text("Generate QR Code");
                        return;

                    case "error":
                        _taskId = null;
                        SetBitmap(null);
                        _copyUrlBtn.IsVisible = false;
                        _openUrlBtn.IsVisible = false;
                        _qrPlaceholder.Text = _i18n.Text("QR fetch failed");
                        _statusBadge.Text = _i18n.Text("Error");
                        var msg = result.Message ?? _i18n.Text("Binding failed. Retry or use manual entry.");
                        _statusText.Text = msg;
                        _actionBtn.Content = _i18n.Text("Retry QR");
                        _onError?.Invoke(msg);
                        return;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (_disposed || gen != _generation) return;
            _taskId = null;
            SetBitmap(null);
            _copyUrlBtn.IsVisible = false;
            _openUrlBtn.IsVisible = false;
            _qrPlaceholder.Text = _i18n.Text("QR fetch failed");
            _statusBadge.Text = _i18n.Text("Error");
            _statusText.Text = ex.Message;
            _actionBtn.Content = _i18n.Text("Retry QR");
            _onError?.Invoke(ex.Message);
        }
    }

    private void SetBitmap(Bitmap? next)
    {
        var prev = _bitmap;
        _bitmap = next;
        _qrImage.Source = next;
        _qrImage.IsVisible = next is not null;
        _qrPlaceholder.IsVisible = next is null;
        prev?.Dispose();
    }

    private void CancelActive()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        var id = _taskId;
        _taskId = null;
        if (!string.IsNullOrEmpty(id))
            _ = DeleteQuietlyAsync(id);
    }

    private async Task DeleteQuietlyAsync(string id)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _api.DeleteQQOfficialBindTaskAsync(id, cts.Token);
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _generation++;
        CancelActive();
        SetBitmap(null);
    }
}
