using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class UpdatesViewModel : ObservableObject
{
    private readonly CoreApiClient _api;
    private readonly DesktopUpdateService _desktopUpdates;
    private DesktopReleaseCandidate? _desktopCandidate;
    private DesktopStagedUpdate? _desktopStaged;
    private JsonElement? _lastHostState;
    private long _session = -1;
    private bool _enabled;
    private bool _canInstall;
    private bool _available;
    private bool _locked;
    private string _version = "";
    private string _sha256 = "";
    [ObservableProperty] private string hostStatus = "Connect to Core and refresh the host update state.";
    [ObservableProperty] private string releaseDetails = "No release information loaded.";
    [ObservableProperty] private string releaseNotes = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHostTechVisibility))]
    private string hostTechnicalDetails = "";
    [ObservableProperty] private string message = "";
    [ObservableProperty] private string desktopMessage = "Check the latest Desktop release for this installation.";
    [ObservableProperty] private string desktopReleaseDetails = "No Desktop release has been checked.";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDesktopTechVisibility))]
    private string desktopTechnicalDetails = "";
    [ObservableProperty] private string desktopReleaseNotes = "";
    [ObservableProperty] private string desktopStage = "";
    [ObservableProperty] private double desktopProgress;
    [ObservableProperty] private bool desktopProgressIndeterminate;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    public bool CanEdit => !IsBusy;
    public Visibility HasDesktopTechVisibility => string.IsNullOrWhiteSpace(DesktopTechnicalDetails) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasHostTechVisibility => string.IsNullOrWhiteSpace(HostTechnicalDetails) ? Visibility.Collapsed : Visibility.Visible;
    public string DesktopVersion => LocalizationService.Current.IsChinese
        ? $"桌面端当前版本：{_desktopUpdates.CurrentVersion}"
        : $"Desktop version: {_desktopUpdates.CurrentVersion}";
    public bool CanDownloadDesktop => !IsBusy && _desktopCandidate is { IsNewer: true } && _desktopStaged is null;
    public bool CanInstallDesktop => !IsBusy && _desktopStaged is not null;
    public bool CanCheckDesktop => !IsBusy && _desktopStaged is null;
    public bool HasStagedDesktop => _desktopStaged is not null;
    public string StagedDesktopVersion => _desktopStaged?.Release.Version ?? "";
    public string CandidateVersion => _version;
    public UpdatesViewModel(CoreApiClient api, DesktopUpdateService desktopUpdates)
    {
        _api = api;
        _desktopUpdates = desktopUpdates;
        LocalizationService.Current.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(DesktopVersion));
            if (_desktopCandidate is { } candidate) ApplyDesktopRelease(candidate);
            if (_lastHostState is { } host) Apply(host);
        };
    }

    partial void OnIsBusyChanged(bool value) => NotifyDesktopState();

    private void NotifyDesktopState()
    {
        OnPropertyChanged(nameof(CanDownloadDesktop));
        OnPropertyChanged(nameof(CanInstallDesktop));
        OnPropertyChanged(nameof(CanCheckDesktop));
        OnPropertyChanged(nameof(HasStagedDesktop));
        OnPropertyChanged(nameof(StagedDesktopVersion));
    }

    private async Task RunDesktopAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception exception) { DesktopMessage = exception.Message; }
        finally { DesktopProgressIndeterminate = false; IsBusy = false; }
    }

    [RelayCommand]
    private Task CheckDesktopAsync() => RunDesktopAsync(async () =>
    {
        if (_desktopStaged is not null) throw new InvalidOperationException("Discard the staged Desktop package before checking another release.");
        DesktopProgress = 0;
        DesktopProgressIndeterminate = true;
        DesktopStage = "Checking Desktop release";
        _desktopCandidate = await _desktopUpdates.CheckAsync();
        var release = _desktopCandidate;
        ApplyDesktopRelease(release);
        DesktopReleaseNotes = release.Notes;
        DesktopMessage = release.IsNewer ? "A newer Desktop package is available. Download and verify it before installing." : "This Desktop installation is already up to date.";
        DesktopStage = "Desktop release check completed";
        NotifyDesktopState();
    });

    private void ApplyDesktopRelease(DesktopReleaseCandidate release)
    {
        var zh = LocalizationService.Current.IsChinese;
        var stateLabel = release.IsNewer ? (zh ? "发现新版本" : "Newer available") : (zh ? "已是最新" : "Up to date");
        var size = DisplayFormatters.FormatByteSize(release.Asset.Size);
        DesktopReleaseDetails = zh
            ? $"最新版本：{release.Version}（{stateLabel}）\n安装包：{release.Asset.Name} · {size}"
            : $"Latest: {release.Version} ({stateLabel})\nPackage: {release.Asset.Name} · {size}";
        DesktopTechnicalDetails = $"{release.RuntimeIdentifier} · {release.Distribution}\nSHA-256: {release.Asset.Sha256}\n{release.ReleaseUrl}";
    }

    [RelayCommand]
    private Task DownloadDesktopAsync() => RunDesktopAsync(async () =>
    {
        if (_desktopCandidate is not { IsNewer: true } candidate || _desktopStaged is not null)
            throw new InvalidOperationException("Check for a newer Desktop release before downloading.");
        DesktopMessage = "Downloading and verifying the Desktop package.";
        DesktopProgress = 0;
        DesktopProgressIndeterminate = true;
        var progress = new Progress<DesktopUpdateProgress>(value =>
        {
            DesktopStage = value.Stage;
            DesktopProgress = value.Percentage;
            DesktopProgressIndeterminate = value.Total <= 0;
        });
        _desktopStaged = await _desktopUpdates.StageAsync(candidate, progress);
        DesktopStage = "Desktop package verified";
        DesktopProgress = 100;
        DesktopMessage = "Desktop package verified. Installation will close Desktop and preserve Core data and preferences.";
        if (!string.IsNullOrWhiteSpace(_desktopStaged.Prerequisites))
            DesktopMessage += "\n" + _desktopStaged.Prerequisites;
        NotifyDesktopState();
    });

    [RelayCommand]
    private Task InstallDesktopAsync() => RunDesktopAsync(async () =>
    {
        if (_desktopStaged is null) throw new InvalidOperationException("Download and verify a Desktop package first.");
        DesktopStage = "Preparing Desktop installation";
        if (await _desktopUpdates.InstallAsync(_desktopStaged))
            DesktopMessage = "Desktop installation was handed off. The helper replaces publish files and restarts Desktop; verify the new version after it opens.";
        else
        {
            DesktopStage = "Desktop package verified";
            DesktopMessage = "Desktop installation was cancelled. The verified package is still staged.";
        }
    });

    [RelayCommand]
    private void OpenDesktopStaging()
    {
        if (_desktopStaged is not null) _desktopUpdates.OpenStagingDirectory(_desktopStaged);
    }

    [RelayCommand]
    private Task DiscardDesktopAsync() => RunDesktopAsync(async () =>
    {
        if (_desktopStaged is null) return;
        await _desktopUpdates.DiscardAsync(_desktopStaged);
        _desktopStaged = null;
        DesktopStage = "";
        DesktopProgress = 0;
        DesktopMessage = "The staged Desktop package was removed.";
        NotifyDesktopState();
    });

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception ex) { Message = $"{ex.Message} Refresh the host state before retrying."; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        var state = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/updates", session)
            ?? throw new InvalidDataException("Core returned no update state.");
        _session = session; Apply(state); Message = "Host update state refreshed.";
    });

    public Task CheckAsync() => RunAsync(async () =>
    {
        RequireSession();
        if (!_enabled || _locked) throw new InvalidOperationException("This host cannot check for updates in its current state.");
        var state = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/updates/check", _session)
            ?? throw new InvalidDataException("Core returned no update state.");
        Apply(state); Message = "Host update check completed.";
    });

    public Task InstallAsync() => RunAsync(async () =>
    {
        RequireSession();
        if (!_enabled || !_canInstall || !_available || _locked || string.IsNullOrWhiteSpace(_version)
            || _sha256.Length != 64 || !_sha256.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException("The host has no installable release with a valid SHA-256. Refresh and check again.");
        var state = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/updates/install", _session,
            new { version = _version, sha256 = _sha256 })
            ?? throw new InvalidDataException("Core returned no update state.");
        Apply(state);
        Message = "Host update request accepted. A handoff does not confirm installation; refresh or reconnect to check the result.";
    });

    private void RequireSession()
    {
        if (_session != _api.ConnectionVersion || !_api.IsAuthenticated)
            throw new InvalidOperationException("Refresh update state for the current Core connection first.");
    }
    private static string Text(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind != JsonValueKind.Null ? property.ToString() : "";
    private static bool Bool(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.True;
    private void Apply(JsonElement state)
    {
        _lastHostState = state.Clone();
        _enabled = Bool(state, "enabled"); _canInstall = Bool(state, "can_install");
        var phase = Text(state, "phase");
        _locked = phase is "checking" or "downloading" or "handing_off" or "handed_off";
        var zh = LocalizationService.Current.IsChinese;
        if (_enabled)
        {
            var hostParts = new List<string>
            {
                (zh ? "当前版本：" : "Current version: ") + Text(state, "current_version"),
                (zh ? "状态：" : "Phase: ") + FormatPhase(phase, zh)
            };
            var repo = Text(state, "repository");
            if (!string.IsNullOrWhiteSpace(repo)) hostParts.Add((zh ? "仓库：" : "Repository: ") + repo);
            var checkedAt = DisplayFormatters.FormatTimestamp(Text(state, "checked_at"));
            if (checkedAt != "—") hostParts.Add((zh ? "上次检查：" : "Checked: ") + checkedAt);
            var backup = Text(state, "backup");
            if (!string.IsNullOrWhiteSpace(backup)) hostParts.Add((zh ? "备份：" : "Backup: ") + Path.GetFileName(backup));
            var lastError = Text(state, "last_error");
            var hostLines = new List<string> { string.Join(" · ", hostParts) };
            if (!string.IsNullOrWhiteSpace(lastError)) hostLines.Add((zh ? "最近错误：" : "Last error: ") + lastError);
            HostStatus = string.Join("\n", hostLines);
        }
        else
        {
            HostStatus = "This Core host has not registered an updater. Manage its installation through its own host.";
        }

        _available = false; _version = ""; _sha256 = ""; ReleaseNotes = ""; HostTechnicalDetails = "";
        if (state.TryGetProperty("release", out var release) && release.ValueKind == JsonValueKind.Object)
        {
            _version = Text(release, "version"); _sha256 = Text(release, "sha256"); _available = Bool(release, "available");
            var sizeBytes = release.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : 0;
            var sizeText = DisplayFormatters.FormatByteSize(sizeBytes);
            var availText = _available ? (zh ? "可安装更新" : "Update available") : (zh ? "已是最新" : "Up to date");
            ReleaseDetails = zh
                ? $"候选版本：{_version}（{availText}）\n更新包：{Text(release, "asset_name")} · {sizeText}"
                : $"Candidate: {_version} ({availText})\nAsset: {Text(release, "asset_name")} · {sizeText}";
            HostTechnicalDetails = $"SHA-256: {_sha256}\n{Text(release, "url")}";
            ReleaseNotes = Text(release, "notes");
        }
        else ReleaseDetails = LocalizationService.Current.Text("No candidate release reported by the host.");
        OnPropertyChanged(nameof(CandidateVersion));
    }

    private static string FormatPhase(string phase, bool zh) => phase switch
    {
        "idle" => zh ? "空闲" : "Idle",
        "disabled" => zh ? "未启用" : "Disabled",
        "checking" => zh ? "正在检查更新" : "Checking",
        "downloading" => zh ? "正在下载" : "Downloading",
        "handing_off" or "handed_off" => zh ? "已移交安装程序" : "Handed off to installer",
        "available" => zh ? "发现新版本" : "Update available",
        "up_to_date" => zh ? "已是最新版本" : "Up to date",
        "failed" or "error" => zh ? "检查或安装失败" : "Error",
        _ => string.IsNullOrWhiteSpace(phase) ? "—" : phase
    };
}
