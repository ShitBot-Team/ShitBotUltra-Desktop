using System.Collections.ObjectModel;
using shitbotteam.ultra.desktop.Models;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class ImportSourceRow : ObservableObject
{
    public string Id { get; init; } = "";
    public string Description { get; init; } = "";
    public string IncludeLabel => LocalizationService.Current.Text("Include");
    public string TargetNetworkLabel => LocalizationService.Current.Text("Target network ID");
    internal void RefreshLanguage() { OnPropertyChanged(nameof(IncludeLabel)); OnPropertyChanged(nameof(TargetNetworkLabel)); }
    public IReadOnlyList<IdentityOption> NetworkOptions { get; init; } = [];
    [ObservableProperty] private bool selected;
    [ObservableProperty] private string networkId = "";
}
public partial class ImportReportRow : ObservableObject
{
    public string Id { get; init; } = "";
    public string Player { get; init; } = "";
    public string ExcludeLabel => LocalizationService.Current.Text("Exclude");
    internal void RefreshLanguage() { OnPropertyChanged(nameof(ExcludeLabel)); OnPropertyChanged(nameof(StateLabel)); }
    public string State { get; init; } = "";
    public string StateLabel => LocalizationService.Current.Text(State);
    public bool CanExclude { get; init; } = true;
    public string Reason { get; init; } = "";
    public string Details { get; init; } = "";
    [ObservableProperty] private bool excluded;
}
internal sealed record ImportRowData(string Id, string Player, string State, string Reason, string Details);
internal sealed record ImportNetwork(string Id, string IdentityMode);
internal sealed record ImportSourceRequest(string id, string network_id, string identity_mode);
internal sealed record ImportPreviewRequest(ImportSourceRequest[] sources, string[] exclude);

public partial class ImportsViewModel : ObservableObject
{
    private readonly CoreApiClient _api;
    private long _sourceSession = -1;
    private long _reportSession = -1;
    private readonly List<ImportNetwork> _networks = [];
    private readonly List<ImportRowData> _allRows = [];
    private readonly HashSet<string> _excluded = new(StringComparer.Ordinal);
    private string _previewFingerprint = "";
    private string _reportId = "";
    private bool _ready;
    private bool _committed;
    private bool _restored;
    private DateTimeOffset? _expiresAt;
    [ObservableProperty] private string reportFilter = "all";
    public IdentityOption[] ReportFilters { get; } = [new("all", "All records"), new("conflict", "Conflicts"), new("add", "Ready to add"), new("duplicate", "Duplicates"), new("excluded", "Excluded")];
    partial void OnReportFilterChanged(string value) { _page = 0; ShowPage(); }
    public bool IsDirty => HasSelectedSources && (!_committed || _previewFingerprint != CurrentFingerprint());
    private string CurrentFingerprint() { try { return JsonSerializer.Serialize(BuildRequest()); } catch (InvalidOperationException) { return ""; } }
    private IReadOnlyList<IdentityOption> NetworkOptions() => _networks.Select(item => new IdentityOption(item.Id, item.Id + " · " + item.IdentityMode)).ToArray();
    private int _page;
    private const int PageSize = 100;

    [ObservableProperty] private string selectedSourceId = "";
    [ObservableProperty] private string reportIdInput = "";
    [ObservableProperty] private string networksText = "";
    [ObservableProperty] private string reportSummary = "No report loaded.";
    [ObservableProperty] private string pageText = "";
    [ObservableProperty] private string statusMessage = "Connect to Core and load its staged sources and networks.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    public bool CanEdit => !IsBusy;
    public ObservableCollection<ImportSourceRow> Sources { get; } = [];
    public ObservableCollection<ImportReportRow> Rows { get; } = [];
    public bool HasSelectedSources => Sources.Any(s => s.Selected);
    public bool SourcesBelongToCurrentSession => _sourceSession == _api.ConnectionVersion;
    public ImportsViewModel(CoreApiClient api)
    {
        _api = api;
        LocalizationService.Current.LanguageChanged += () =>
        {
            foreach (var source in Sources) source.RefreshLanguage();
            foreach (var row in Rows) row.RefreshLanguage();
        };
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception ex) { StatusMessage = $"{ex.Message} Refresh the Core state before retrying a change."; }
        finally { IsBusy = false; }
    }

    public Task RefreshAsync() => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        var sourceResult = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/imports/sources", session)
            ?? throw new InvalidDataException("Core returned no source list.");
        var networkResult = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/networks", session)
            ?? throw new InvalidDataException("Core returned no networks.");
        var old = _sourceSession == session ? Sources.ToDictionary(s => s.Id) : new Dictionary<string, ImportSourceRow>();
        _networks.Clear();
        foreach (var item in networkResult.GetProperty("items").EnumerateArray())
            _networks.Add(new ImportNetwork(item.GetProperty("id").GetString() ?? "", item.GetProperty("identity_mode").GetString() ?? ""));
        NetworksText = _networks.Count == 0 ? "No configured Core networks. Configure a node first." :
            "Available networks: " + string.Join(", ", _networks.Select(n => n.Id + " (" + n.IdentityMode + ")"));
        Sources.Clear();
        foreach (var item in sourceResult.GetProperty("items").EnumerateArray())
        {
            var id = item.GetProperty("id").GetString() ?? "";
            old.TryGetValue(id, out var existing);
            Sources.Add(new ImportSourceRow { Id = id, Description = id + " · " + item.GetProperty("size").GetInt64() + " bytes",
                Selected = existing?.Selected ?? false, NetworkId = existing?.NetworkId ?? _networks.FirstOrDefault()?.Id ?? "", NetworkOptions = NetworkOptions() });
        }
        _sourceSession = session;
        StatusMessage = "Sources and networks loaded. Select up to eight source copies and assign each to a network.";
    });

    public Task UploadAsync(string file) => RunAsync(async () =>
    {
        RequireSources();
        var value = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/imports/sources", _sourceSession, uploadPath: file)
            ?? throw new InvalidDataException("Core returned no uploaded source.");
        var id = value.GetProperty("id").GetString() ?? "";
        var existing = Sources.FirstOrDefault(item => item.Id == id);
        if (existing is not null) existing.Selected = true;
        else Sources.Add(new ImportSourceRow { Id = id, Description = System.IO.Path.GetFileName(file) + " · " + id,
            Selected = true, NetworkId = _networks.FirstOrDefault()?.Id ?? "", NetworkOptions = NetworkOptions() });
        StatusMessage = "Source copy uploaded to Core. The original file is unchanged.";
    });

    public Task DeleteSourceAsync() => RunAsync(async () =>
    {
        RequireSources();
        if (string.IsNullOrWhiteSpace(SelectedSourceId)) throw new InvalidOperationException("Select a source row first.");
        await _api.ManagementRequestAsync(HttpMethod.Delete, "api/v1/imports/sources/" + CoreApiClient.ManagementSegment(SelectedSourceId), _sourceSession);
        var row = Sources.FirstOrDefault(s => s.Id == SelectedSourceId);
        if (row is not null) Sources.Remove(row);
        _excluded.RemoveWhere(id => id.StartsWith(SelectedSourceId + ":", StringComparison.Ordinal));
        StatusMessage = "Core's staged copy was removed; the original file was not touched.";
    });

    public Task PreviewAsync() => RunAsync(async () =>
    {
        RequireSources();
        var request = BuildRequest();
        var fingerprint = JsonSerializer.Serialize(request);
        var result = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/imports/previews", _sourceSession, request)
            ?? throw new InvalidDataException("Core returned no preview.");
        _reportSession = _sourceSession;
        _previewFingerprint = fingerprint;
        ApplyReport(result);
        StatusMessage = "Review the report. Change exclusions and preview again before committing.";
    });

    public Task ReadReportAsync() => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        var value = await _api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/imports/" + CoreApiClient.ManagementSegment(ReportIdInput), session)
            ?? throw new InvalidDataException("Core returned no report.");
        _reportSession = session;
        _previewFingerprint = "";
        _excluded.Clear();
        foreach (var row in value.GetProperty("rows").EnumerateArray())
            if (row.GetProperty("status").GetString() == "excluded")
                _excluded.Add(row.GetProperty("id").GetString() ?? "");
        ApplyReport(value);
        StatusMessage = "Report loaded. Generate a fresh preview to commit an uncommitted report.";
    });

    public Task CommitAsync() => RunAsync(async () =>
    {
        RequireSources(); RequireReport();
        if (_expiresAt is null || _expiresAt <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("The preview expired. Generate a fresh preview before committing.");
        if (!_ready || _committed || _previewFingerprint.Length == 0 || _previewFingerprint != JsonSerializer.Serialize(BuildRequest()))
            throw new InvalidOperationException("The preview is not ready or its sources, networks or exclusions changed. Generate a fresh preview.");
        var value = await _api.ManagementRequestAsync(HttpMethod.Post,
            "api/v1/imports/" + CoreApiClient.ManagementSegment(_reportId) + "/commit", _reportSession)
            ?? throw new InvalidDataException("Core returned no import report.");
        ApplyReport(value);
        StatusMessage = "Core committed the import. Review the report and its backup information.";
    });

    public Task RestoreAsync() => RunAsync(async () =>
    {
        RequireReport();
        if (!_committed || _restored) throw new InvalidOperationException("Load a committed, unrestored report first.");
        var value = await _api.ManagementRequestAsync(HttpMethod.Post,
            "api/v1/imports/" + CoreApiClient.ManagementSegment(_reportId) + "/restore", _reportSession)
            ?? throw new InvalidDataException("Core returned no import report.");
        ApplyReport(value);
        StatusMessage = "Core completed the restore request. Review the report.";
    });

    public void ClearExclusions() { if (_committed) return; _excluded.Clear(); ShowPage(); StatusMessage = "Exclusions cleared. Generate a new preview."; }
    public void ExcludeConflicts()
    {
        if (_committed) return;
        foreach (var row in _allRows.Where(item => item.State == "conflict")) _excluded.Add(row.Id);
        ShowPage(); StatusMessage = "Conflicts selected for exclusion. Generate a fresh preview to review the result.";
    }
    public void PreviousPage() { if (_page > 0) { _page--; ShowPage(); } }
    public void NextPage() { if ((_page + 1) * PageSize < FilteredRows().Length) { _page++; ShowPage(); } }
    private ImportRowData[] FilteredRows() => _allRows.Where(item => ReportFilter == "all" || item.State == ReportFilter).ToArray();

    private ImportPreviewRequest BuildRequest()
    {
        var selected = Sources.Where(s => s.Selected).ToArray();
        if (selected.Length is < 1 or > 8) throw new InvalidOperationException("Select between one and eight source files.");
        var sources = selected.Select(s =>
        {
            var network = _networks.FirstOrDefault(n => n.Id == s.NetworkId.Trim())
                ?? throw new InvalidOperationException("Every selected source needs an existing target network ID.");
            return new ImportSourceRequest(s.Id, network.Id, network.IdentityMode);
        }).OrderBy(s => s.id, StringComparer.Ordinal).ToArray();
        var sourceIds = sources.Select(source => source.id).ToHashSet(StringComparer.Ordinal);
        var exclusions = _excluded.Where(id =>
        {
            var separator = id.IndexOf(':');
            return separator > 0 && sourceIds.Contains(id[..separator]);
        }).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        return new ImportPreviewRequest(sources, exclusions);
    }
    private void ApplyReport(JsonElement value)
    {
        _reportId = value.GetProperty("id").GetString() ?? "";
        ReportIdInput = _reportId;
        _ready = value.GetProperty("ready").GetBoolean();
        _expiresAt = value.TryGetProperty("expires_at", out var expires) && expires.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(expires.GetString(), out var until) ? until : null;
        _committed = value.TryGetProperty("committed_at", out var committed) && committed.ValueKind == JsonValueKind.String;
        _restored = value.TryGetProperty("restored_at", out var restored) && restored.ValueKind == JsonValueKind.String;
        ReportSummary = $"ID: {_reportId} · added: {value.GetProperty("added")} · duplicates: {value.GetProperty("duplicates")} · conflicts: {value.GetProperty("conflicts")} · excluded: {value.GetProperty("excluded")} · ready: {_ready} · committed: {_committed} · restored: {_restored}\n" +
            "Expires: " + (value.TryGetProperty("expires_at", out var expiry) ? expiry.ToString() : "") +
            " · Backup: " + (value.TryGetProperty("backup", out var backup) ? backup.ToString() : "") +
            "\nErrors: " + (value.TryGetProperty("errors", out var errors) ? errors.ToString() : "[]");
        _allRows.Clear();
        foreach (var row in value.GetProperty("rows").EnumerateArray())
        {
            var record = row.GetProperty("record");
            var player = record.GetProperty("player").GetProperty("name").GetString() ?? "";
            var details = "Network: " + record.GetProperty("network_id").GetString() + " · Source: " + row.GetProperty("sources").ToString() +
                " · Owner: " + (record.TryGetProperty("owner", out var owner) ? owner.ToString() : "unbound");
            _allRows.Add(new ImportRowData(row.GetProperty("id").GetString() ?? "", player,
                row.GetProperty("status").GetString() ?? "", row.TryGetProperty("reason", out var reason) ? reason.GetString() ?? "" : "", details));
        }
        _page = 0; ShowPage();
    }
    private void ShowPage()
    {
        foreach (var row in Rows) row.PropertyChanged -= OnRowChanged;
        Rows.Clear();
        var filtered = FilteredRows();
        if (_page * PageSize >= filtered.Length) _page = Math.Max(0, (filtered.Length - 1) / PageSize);
        foreach (var item in filtered.Skip(_page * PageSize).Take(PageSize))
        {
            var row = new ImportReportRow { Id = item.Id, Player = item.Player, State = item.State,
                Reason = item.Reason, Details = item.Details, Excluded = _excluded.Contains(item.Id), CanExclude = !_committed };
            row.PropertyChanged += OnRowChanged; Rows.Add(row);
        }
        PageText = $"Page {_page + 1} · {filtered.Length} rows (100 per page)";
    }
    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_committed || e.PropertyName != nameof(ImportReportRow.Excluded) || sender is not ImportReportRow row) return;
        if (row.Excluded) _excluded.Add(row.Id); else _excluded.Remove(row.Id);
    }
    private void RequireSources()
    {
        if (_sourceSession != _api.ConnectionVersion) throw new InvalidOperationException("Load sources for the current Core connection first.");
    }
    private void RequireReport()
    {
        if (_reportSession != _api.ConnectionVersion || string.IsNullOrWhiteSpace(_reportId))
            throw new InvalidOperationException("Load or generate a report for the current Core connection first.");
    }
}
