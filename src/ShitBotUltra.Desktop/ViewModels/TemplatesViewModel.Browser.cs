using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class TemplatesViewModel
{
    private BrowserState? _lastBrowserState;
    private readonly List<BrowserVersionItem> _rawBrowserVersions = [];
    private bool _refreshingSourceLanguage;

    public ObservableCollection<BrowserVersionOption> BrowserVersions { get; } = [];

    public IReadOnlyList<IdentityOption> BrowserSources =>
    [
        new("npmmirror", LocalizationService.Current.Text("China mirror (npmmirror, recommended)")),
        new("official", LocalizationService.Current.Text("Google official (Chrome for Testing)")),
        new("custom", LocalizationService.Current.Text("Custom HTTPS ZIP URL"))
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomBrowserSource))]
    [NotifyPropertyChangedFor(nameof(ShowBrowserVersionPicker))]
    private string browserSource = "npmmirror";

    [ObservableProperty] private string selectedBrowserVersion = "";
    [ObservableProperty] private string customBrowserUrl = "";
    [ObservableProperty] private string customBrowserSha256 = "";
    [ObservableProperty] private string browserPathInput = "";
    [ObservableProperty] private string browserStatusSummary = "Connect to Core to inspect headless browser status.";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasManagedBrowser))]
    private string managedBrowserSummary = "";
    [ObservableProperty] private string browserTaskText = "";
    [ObservableProperty] private double browserProgress;
    [ObservableProperty] private bool isBrowserProgressIndeterminate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartBrowserDownload))]
    [NotifyPropertyChangedFor(nameof(CanCancelBrowserDownload))]
    [NotifyPropertyChangedFor(nameof(CanUninstallBrowser))]
    private bool isBrowserDownloading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartBrowserDownload))]
    [NotifyPropertyChangedFor(nameof(CanProbeBrowser))]
    [NotifyPropertyChangedFor(nameof(CanUninstallBrowser))]
    private bool isBrowserBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUninstallBrowser))]
    private bool isBrowserInstalled;

    public bool IsCustomBrowserSource => BrowserSource == "custom";
    public bool ShowBrowserVersionPicker => BrowserSource != "custom";
    public bool HasManagedBrowser => !string.IsNullOrWhiteSpace(ManagedBrowserSummary);
    public bool CanStartBrowserDownload => !IsBrowserBusy && !IsBrowserDownloading;
    public bool CanCancelBrowserDownload => IsBrowserDownloading;
    public bool CanProbeBrowser => !IsBrowserBusy;
    public bool CanUninstallBrowser => !IsBrowserBusy && !IsBrowserDownloading && IsBrowserInstalled;

    partial void OnBrowserSourceChanged(string value)
    {
        if (_refreshingSourceLanguage || string.IsNullOrEmpty(value)) return;
        BrowserVersions.Clear();
        _rawBrowserVersions.Clear();
        SelectedBrowserVersion = "";
    }

    private void OnBrowserLanguageChanged()
    {
        var currentSource = BrowserSource;
        _refreshingSourceLanguage = true;
        try
        {
            OnPropertyChanged(nameof(BrowserSources));
            if (!string.IsNullOrEmpty(currentSource))
                BrowserSource = currentSource;
        }
        finally
        {
            _refreshingSourceLanguage = false;
        }
        RebuildBrowserVersionOptions();
        if (_lastBrowserState is not null) ApplyBrowserState(_lastBrowserState);
    }

    private void OnCoreEventReceived(CoreEvent value)
    {
        if (!string.Equals(value.Type, "browser.download.changed", StringComparison.Ordinal)) return;
        BrowserState? state;
        try
        {
            state = JsonSerializer.Deserialize(value.Data, CoreJsonContext.Default.BrowserState);
        }
        catch (JsonException)
        {
            return;
        }
        if (state is null) return;
        Action apply = () => ApplyBrowserState(state);
        if (_dispatcher is not null) _dispatcher.Enqueue(apply);
        else apply();
    }

    public async Task RefreshBrowserStateAsync()
    {
        if (!_api.IsAuthenticated || IsBrowserBusy) return;
        IsBrowserBusy = true;
        try
        {
            var state = await _api.GetBrowserStateAsync(_api.ConnectionVersion);
            ApplyBrowserState(state);
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
        finally
        {
            IsBrowserBusy = false;
        }
    }

    public async Task LoadBrowserVersionsAsync()
    {
        if (!_api.IsAuthenticated || IsBrowserBusy) return;
        if (BrowserSource == "custom")
        {
            BrowserTaskText = LocalizationService.Current.Text("Custom ZIP source does not provide a version list; enter the HTTPS ZIP URL directly.");
            return;
        }
        IsBrowserBusy = true;
        try
        {
            var result = await _api.GetBrowserVersionsAsync(BrowserSource, _api.ConnectionVersion);
            _rawBrowserVersions.Clear();
            _rawBrowserVersions.AddRange(result.Items);
            RebuildBrowserVersionOptions();
            BrowserTaskText = BrowserVersions.Count == 0
                ? LocalizationService.Current.Text("No ChromeHeadlessShell builds were returned for the current platform.")
                : string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    LocalizationService.Current.IsChinese
                        ? "已从 {0} 获取 {1} 个可用版本（平台 {2}）。"
                        : "Loaded {1} builds from {0} for {2}.",
                    BrowserSource,
                    BrowserVersions.Count,
                    result.Platform);
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
        finally
        {
            IsBrowserBusy = false;
        }
    }

    public async Task DownloadBrowserAsync()
    {
        if (!_api.IsAuthenticated || IsBrowserBusy || IsBrowserDownloading) return;
        IsBrowserBusy = true;
        try
        {
            var source = BrowserSource;
            var selected = BrowserVersions.FirstOrDefault(v => v.Version == SelectedBrowserVersion);
            var req = new BrowserDownloadRequest(
                source,
                source == "custom" ? "" : (selected?.Version ?? ""),
                source == "custom" ? "" : (selected?.Channel ?? ""),
                source == "custom" ? CustomBrowserUrl.Trim() : "",
                source == "custom" ? CustomBrowserSha256.Trim() : "",
                true);
            var state = await _api.StartBrowserDownloadAsync(req, _api.ConnectionVersion);
            ApplyBrowserState(state);
            StatusMessage = "ChromeHeadlessShell download started. Progress updates automatically.";
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
        finally
        {
            IsBrowserBusy = false;
        }
    }

    public async Task CancelBrowserDownloadAsync()
    {
        if (!_api.IsAuthenticated || !IsBrowserDownloading) return;
        try
        {
            var state = await _api.CancelBrowserDownloadAsync(_api.ConnectionVersion);
            ApplyBrowserState(state);
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
    }

    public async Task ProbeAndApplyBrowserAsync()
    {
        if (!_api.IsAuthenticated || IsBrowserBusy) return;
        IsBrowserBusy = true;
        try
        {
            var session = _api.ConnectionVersion;
            var targetPath = BrowserPathInput.Trim();
            if (string.IsNullOrEmpty(targetPath) && !string.IsNullOrWhiteSpace(_lastBrowserState?.Managed.Executable))
                targetPath = _lastBrowserState.Managed.Executable!;
            if (string.IsNullOrEmpty(targetPath))
                throw new InvalidOperationException("Enter a local browser executable path or download ChromeHeadlessShell first.");

            var probe = await _api.ProbeBrowserAsync(targetPath, session);
            var localStore = new LocalConfigStore();
            var revision = await localStore.ReadRevisionAsync();
            if (string.IsNullOrWhiteSpace(revision) || revision == "new")
            {
                await localStore.UpdateRenderingBrowserAsync(probe.ResolvedPath, probe.Product);
                revision = await localStore.ReadRevisionAsync();
            }

            await _api.ApplyBrowserAsync(probe.ResolvedPath, probe.Product, revision, session);
            BrowserPathInput = probe.ResolvedPath;
            var refreshed = await _api.GetBrowserStateAsync(session);
            ApplyBrowserState(refreshed);
            StatusMessage = "Browser probed and enabled immediately for image rendering.";
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
        finally
        {
            IsBrowserBusy = false;
        }
    }

    public async Task UninstallBrowserAsync()
    {
        if (!_api.IsAuthenticated || IsBrowserBusy || IsBrowserDownloading) return;
        IsBrowserBusy = true;
        try
        {
            var state = await _api.UninstallBrowserAsync(_api.ConnectionVersion);
            ApplyBrowserState(state);
            StatusMessage = "Managed ChromeHeadlessShell uninstalled.";
        }
        catch (Exception ex)
        {
            BrowserTaskText = ex.Message;
        }
        finally
        {
            IsBrowserBusy = false;
        }
    }

    private void RebuildBrowserVersionOptions()
    {
        var previous = SelectedBrowserVersion;
        BrowserVersions.Clear();
        var zh = LocalizationService.Current.IsChinese;
        foreach (var item in _rawBrowserVersions)
        {
            var rawChannel = item.Channel ?? "";
            var localizedChannel = zh ? rawChannel switch
            {
                "Stable" => "稳定版",
                "Beta" => "Beta 测试版",
                "Dev" => "Dev 开发版",
                "Canary" => "Canary 预览版",
                _ => rawChannel
            } : rawChannel;
            var channel = string.IsNullOrWhiteSpace(localizedChannel) ? "" : $" ({localizedChannel})";
            var tag = item.Recommended ? (zh ? " · 推荐" : " · Recommended") : "";
            BrowserVersions.Add(new BrowserVersionOption(item.Version, item.Channel ?? "", $"{item.Version}{channel}{tag}"));
        }
        if (BrowserVersions.Count > 0)
        {
            SelectedBrowserVersion = BrowserVersions.Any(v => v.Version == previous)
                ? previous
                : BrowserVersions[0].Version;
        }
    }

    private void ApplyBrowserState(BrowserState state)
    {
        _lastBrowserState = state;
        var zh = LocalizationService.Current.IsChinese;
        IsBrowserInstalled = state.Managed.Installed;

        if (state.RuntimeEnabled && !string.IsNullOrWhiteSpace(state.RuntimeBrowserVersion))
        {
            BrowserStatusSummary = zh
                ? $"渲染浏览器已就绪 · {state.RuntimeBrowserVersion}"
                : $"Image rendering ready · {state.RuntimeBrowserVersion}";
        }
        else if (!state.Supported)
        {
            BrowserStatusSummary = zh
                ? $"当前平台（{state.Platform}）暂不支持自动下载，请填写本机 Chrome / Edge 路径。"
                : $"Managed ChromeHeadlessShell downloads are not built in for {state.Platform}; configure a local executable path instead.";
        }
        else
        {
            BrowserStatusSummary = zh
                ? "尚未配置渲染浏览器，群命令暂时以文字回复；点击下方「下载并启用」即可自动安装。"
                : $"No browser configured ({state.Platform}); commands fall back to text replies until ChromeHeadlessShell is configured.";
        }

        if (string.IsNullOrWhiteSpace(BrowserPathInput) && !string.IsNullOrWhiteSpace(state.ConfiguredBrowserPath))
            BrowserPathInput = state.ConfiguredBrowserPath!;

        if (state.Managed.Installed)
        {
            var ver = string.IsNullOrWhiteSpace(state.Managed.BrowserVersion)
                ? state.Managed.Version ?? ""
                : $"{state.Managed.Version} ({state.Managed.BrowserVersion})";
            ManagedBrowserSummary = zh
                ? $"已托管安装：{ver} · {DisplayFormatters.FormatByteSize(state.Managed.Size)} · {state.Managed.Executable}"
                : $"Managed install: {ver} · {DisplayFormatters.FormatByteSize(state.Managed.Size)} · {state.Managed.Executable}";
        }
        else
        {
            ManagedBrowserSummary = string.Empty;
        }

        var phase = state.Task.Phase;
        IsBrowserDownloading = phase is "resolving" or "downloading" or "verifying" or "extracting" or "probing" or "applying";
        if (state.Task.TotalBytes > 0)
        {
            BrowserProgress = Math.Clamp(state.Task.DownloadedBytes * 100.0 / state.Task.TotalBytes, 0, 100);
            IsBrowserProgressIndeterminate = false;
        }
        else if (state.Task.Progress > 0)
        {
            BrowserProgress = Math.Clamp(state.Task.Progress, 0, 100);
            IsBrowserProgressIndeterminate = false;
        }
        else
        {
            BrowserProgress = 0;
            IsBrowserProgressIndeterminate = IsBrowserDownloading;
        }

        if (!string.IsNullOrWhiteSpace(state.Task.Error))
            BrowserTaskText = state.Task.Error!;
        else if (!string.IsNullOrWhiteSpace(state.Task.Message))
            BrowserTaskText = state.Task.TotalBytes > 0 && IsBrowserDownloading
                ? $"{state.Task.Message} ({DisplayFormatters.FormatByteSize(state.Task.DownloadedBytes)} / {DisplayFormatters.FormatByteSize(state.Task.TotalBytes)})"
                : state.Task.Message!;
        else
            BrowserTaskText = string.Empty;
    }
}
