using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class UpdatesViewModel : ObservableObject
{
    private readonly CoreApiClient _api;
    private readonly DesktopUpdateService _desktopUpdates;
    private DesktopReleaseCandidate? _desktopCandidate;
    private DesktopStagedUpdate? _desktopStaged;
    private HostUpdateState? _lastHostState;
    private IReadOnlyList<ReleaseChangelogEntry> _desktopChangelog = [];
    private IReadOnlyList<ReleaseChangelogEntry> _hostChangelog = [];
    private string _hostCurrentVersion = "";
    private string _hostRepository = "";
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
    [NotifyPropertyChangedFor(nameof(HasHostTech))]
    private string hostTechnicalDetails = "";
    [ObservableProperty] private string message = "";
    [ObservableProperty] private string desktopMessage = "Check the latest Desktop release for this installation.";
    [ObservableProperty] private string desktopReleaseDetails = "No Desktop release has been checked.";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDesktopTech))]
    private string desktopTechnicalDetails = "";
    [ObservableProperty] private string desktopReleaseNotes = "";
    [ObservableProperty] private string desktopStage = "";
    [ObservableProperty] private double desktopProgress;
    [ObservableProperty] private bool desktopProgressIndeterminate;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] [NotifyPropertyChangedFor(nameof(CanViewDesktopChangelog))] [NotifyPropertyChangedFor(nameof(CanViewHostChangelog))] private bool isBusy;
    public bool CanEdit => !IsBusy;
    public bool CanViewDesktopChangelog => !IsBusy;
    public bool CanViewHostChangelog => !IsBusy && _api.IsAuthenticated;
    public bool HasDesktopTech => !string.IsNullOrWhiteSpace(DesktopTechnicalDetails);
    public bool HasHostTech => !string.IsNullOrWhiteSpace(HostTechnicalDetails);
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
        OnPropertyChanged(nameof(CanViewDesktopChangelog));
        OnPropertyChanged(nameof(CanViewHostChangelog));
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
        _desktopChangelog = release.Changelog is { Count: > 0 } items
            ? items
            : (string.IsNullOrWhiteSpace(release.Notes) && string.IsNullOrWhiteSpace(release.Version)
                ? []
                : [new ReleaseChangelogEntry(release.Version, release.Version, release.ReleaseUrl.AbsoluteUri, release.Notes, null)]);
        ApplyDesktopRelease(release);
        DesktopReleaseNotes = _desktopChangelog.Count > 0
            ? DisplayFormatters.FormatCombinedChangelogNotes(_desktopChangelog)
            : release.Notes;
        DesktopMessage = release.IsNewer ? "A newer Desktop package is available. Download and verify it before installing." : "This Desktop installation is already up to date.";
        DesktopStage = "Desktop release check completed";
        NotifyDesktopState();
    });

    public async Task<(string? FromVersion, string? ToVersion, IReadOnlyList<ReleaseChangelogEntry> Entries, Uri? ReleasesUrl)> PrepareDesktopChangelogForDialogAsync()
    {
        if (IsBusy)
            return (_desktopUpdates.CurrentVersion, _desktopCandidate?.Version, _desktopChangelog, _desktopCandidate?.ReleaseUrl);

        IsBusy = true;
        try
        {
            var current = _desktopUpdates.CurrentVersion;
            if (_desktopCandidate is { IsNewer: true } candidate && _desktopChangelog.Count > 0)
                return (current, candidate.Version, _desktopChangelog, candidate.ReleaseUrl);

            DesktopProgressIndeterminate = true;
            var target = _desktopCandidate?.Version ?? (DesktopUpdateService.TryParseVersion(current, out _) ? current : null);
            var entries = await _desktopUpdates.FetchChangelogRangeAsync(
                _desktopCandidate is { IsNewer: true } ? current : null,
                target);
            if (entries.Count == 0 && _desktopChangelog.Count > 0)
                entries = _desktopChangelog;
            else if (entries.Count > 0)
            {
                _desktopChangelog = entries;
                DesktopReleaseNotes = DisplayFormatters.FormatCombinedChangelogNotes(entries);
            }
            var fallbackUrl = _desktopCandidate?.ReleaseUrl
                ?? new Uri($"https://github.com/{GitHubReleaseClient.DesktopRepository}/releases");
            return (_desktopCandidate is { IsNewer: true } ? current : null, target, entries, fallbackUrl);
        }
        finally
        {
            DesktopProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    public async Task<(string? FromVersion, string? ToVersion, IReadOnlyList<ReleaseChangelogEntry> Entries, Uri? ReleasesUrl)> PrepareHostChangelogForDialogAsync()
    {
        if (!_api.IsAuthenticated)
            throw new InvalidOperationException("Refresh update state for the current Core connection first.");

        if (IsBusy)
            return (_hostCurrentVersion, _version, _hostChangelog, null);

        IsBusy = true;
        try
        {
            IReadOnlyList<ReleaseChangelogEntry> entries = _hostChangelog;
            var fromVer = _hostCurrentVersion;
            var toVer = _version;
            if (entries.Count == 0)
            {
                var useFrom = !string.IsNullOrWhiteSpace(fromVer) && !string.IsNullOrWhiteSpace(toVer)
                    && !string.Equals(fromVer, toVer, StringComparison.OrdinalIgnoreCase)
                    ? fromVer
                    : null;
                var resp = await _api.GetUpdateChangelogAsync(useFrom, string.IsNullOrWhiteSpace(toVer) ? fromVer : toVer);
                if (resp.Items.Count == 0 && useFrom is not null)
                    resp = await _api.GetUpdateChangelogAsync(null, string.IsNullOrWhiteSpace(toVer) ? fromVer : toVer);
                entries = resp.Items;
                if (entries.Count > 0)
                {
                    _hostChangelog = entries;
                    ReleaseNotes = DisplayFormatters.FormatCombinedChangelogNotes(entries);
                }
                if (string.IsNullOrWhiteSpace(fromVer)) fromVer = resp.FromVersion;
                if (string.IsNullOrWhiteSpace(toVer)) toVer = resp.ToVersion;
            }
            Uri? repoUrl = !string.IsNullOrWhiteSpace(_hostRepository) && _hostRepository.Contains('/')
                ? new Uri($"https://github.com/{_hostRepository}/releases")
                : null;
            return (string.IsNullOrWhiteSpace(fromVer) ? null : fromVer, string.IsNullOrWhiteSpace(toVer) ? fromVer : toVer, entries, repoUrl);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyDesktopRelease(DesktopReleaseCandidate release)
    {
        var zh = LocalizationService.Current.IsChinese;
        var stateLabel = release.IsNewer ? (zh ? "发现新版本" : "Newer available") : (zh ? "已是最新" : "Up to date");
        var size = DisplayFormatters.FormatByteSize(release.Asset.Size);
        var multiHint = release.IsNewer && _desktopChangelog.Count > 1
            ? (zh ? $"\n包含 {_desktopUpdates.CurrentVersion} → {release.Version} 共 {_desktopChangelog.Count} 个版本更新日志"
                  : $"\nIncludes {_desktopChangelog.Count} release changelogs ({_desktopUpdates.CurrentVersion} → {release.Version})")
            : "";
        DesktopReleaseDetails = (zh
            ? $"最新版本：{release.Version}（{stateLabel}）\n安装包：{release.Asset.Name} · {size}"
            : $"Latest: {release.Version} ({stateLabel})\nPackage: {release.Asset.Name} · {size}") + multiHint;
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
        var state = await _api.GetHostUpdatesAsync(session);
        _session = session; Apply(state); Message = "Host update state refreshed.";
    });

    public Task CheckAsync() => RunAsync(async () =>
    {
        RequireSession();
        if (!_enabled || _locked) throw new InvalidOperationException("This host cannot check for updates in its current state.");
        var state = await _api.CheckHostUpdatesAsync(_session);
        Apply(state); Message = "Host update check completed.";
    });

    public Task InstallAsync() => RunAsync(async () =>
    {
        RequireSession();
        if (!_enabled || !_canInstall || !_available || _locked || string.IsNullOrWhiteSpace(_version)
            || _sha256.Length != 64 || !_sha256.All(char.IsAsciiHexDigit))
            throw new InvalidOperationException("The host has no installable release with a valid SHA-256. Refresh and check again.");
        var state = await _api.InstallHostUpdateAsync(_session, new UpdateInstallRequest(_version, _sha256));
        Apply(state);
        Message = "Host update request accepted. A handoff does not confirm installation; refresh or reconnect to check the result.";
    });

    private void RequireSession()
    {
        if (_session != _api.ConnectionVersion || !_api.IsAuthenticated)
            throw new InvalidOperationException("Refresh update state for the current Core connection first.");
    }

    private void Apply(HostUpdateState state)
    {
        _lastHostState = state;
        _enabled = state.Enabled; _canInstall = state.CanInstall;
        _hostCurrentVersion = state.CurrentVersion ?? string.Empty;
        _hostRepository = state.Repository ?? string.Empty;
        var phase = state.Phase ?? string.Empty;
        _locked = phase is "checking" or "downloading" or "handing_off" or "handed_off";
        var zh = LocalizationService.Current.IsChinese;
        if (_enabled)
        {
            var hostParts = new List<string>
            {
                (zh ? "当前版本：" : "Current version: ") + _hostCurrentVersion,
                (zh ? "状态：" : "Phase: ") + FormatPhase(phase, zh)
            };
            if (!string.IsNullOrWhiteSpace(_hostRepository)) hostParts.Add((zh ? "仓库：" : "Repository: ") + _hostRepository);
            var checkedAt = DisplayFormatters.FormatTimestamp(state.CheckedAt);
            if (checkedAt != "—") hostParts.Add((zh ? "上次检查：" : "Checked: ") + checkedAt);
            if (!string.IsNullOrWhiteSpace(state.Backup)) hostParts.Add((zh ? "备份：" : "Backup: ") + Path.GetFileName(state.Backup));
            var hostLines = new List<string> { string.Join(" · ", hostParts) };
            if (!string.IsNullOrWhiteSpace(state.LastError)) hostLines.Add((zh ? "最近错误：" : "Last error: ") + state.LastError);
            HostStatus = string.Join("\n", hostLines);
        }
        else
        {
            HostStatus = "This Core host has not registered an updater. Manage its installation through its own host.";
        }

        _available = false; _version = ""; _sha256 = ""; _hostChangelog = []; ReleaseNotes = ""; HostTechnicalDetails = "";
        if (state.Release is { } release)
        {
            _version = release.Version ?? string.Empty;
            _sha256 = release.Sha256 ?? string.Empty;
            _available = release.Available;
            _hostChangelog = release.Changelog ?? [];
            var sizeText = DisplayFormatters.FormatByteSize(release.Size);
            var availText = _available ? (zh ? "可安装更新" : "Update available") : (zh ? "已是最新" : "Up to date");
            var multiHostHint = _hostChangelog.Count > 1
                ? (zh ? $"\n包含 {_hostCurrentVersion} → {_version} 共 {_hostChangelog.Count} 个版本更新日志"
                      : $"\nIncludes {_hostChangelog.Count} release changelogs ({_hostCurrentVersion} → {_version})")
                : "";
            ReleaseDetails = (zh
                ? $"候选版本：{_version}（{availText}）\n更新包：{release.AssetName} · {sizeText}"
                : $"Candidate: {_version} ({availText})\nAsset: {release.AssetName} · {sizeText}") + multiHostHint;
            HostTechnicalDetails = $"SHA-256: {_sha256}\n{release.Url}";
            ReleaseNotes = _hostChangelog.Count > 0
                ? DisplayFormatters.FormatCombinedChangelogNotes(_hostChangelog)
                : (release.Notes ?? string.Empty);
        }
        else ReleaseDetails = LocalizationService.Current.Text("No candidate release reported by the host.");
        OnPropertyChanged(nameof(CandidateVersion));
        OnPropertyChanged(nameof(CanViewHostChangelog));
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
