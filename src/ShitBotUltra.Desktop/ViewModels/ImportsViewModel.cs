using System.Collections.ObjectModel;
using shitbotteam.ultra.desktop.Models;
using System.ComponentModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class ImportSourceRow : ObservableObject
{
    public string Id { get; init; } = "";
    public string Description { get; init; } = "";
    public string IncludeLabel => LocalizationService.Current.Text("Include");
    public string TargetNetworkLabel => LocalizationService.Current.Text("Target network");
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
    public string StateLabel => State switch
    {
        "add" => LocalizationService.Current.Text("Ready to add"),
        "conflict" => LocalizationService.Current.Text("Conflict"),
        "duplicate" => LocalizationService.Current.Text("Duplicate"),
        "excluded" => LocalizationService.Current.Text("Excluded"),
        _ => LocalizationService.Current.Text(State)
    };
    public Visibility ReadyVisibility => State == "add" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ConflictVisibility => State == "conflict" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MutedVisibility => State is not ("add" or "conflict") ? Visibility.Visible : Visibility.Collapsed;
    public bool CanExclude { get; init; } = true;
    public string Reason { get; init; } = "";
    public string Details { get; init; } = "";
    [ObservableProperty] private bool excluded;
}
internal sealed record ImportRowData(string Id, string Player, string State, string Reason, string Details);
internal sealed record ImportNetwork(string Id, string IdentityMode);
internal sealed record ImportSourceRequest(string id, string network_id, string identity_mode);
internal sealed record ImportPreviewRequest(ImportSourceRequest[] sources, string[] exclude, bool include_stats, bool include_inventories, string? target_server_id);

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
    private JsonElement? _lastReport;
    [ObservableProperty] private string reportFilter = "all";
    public IdentityOption[] ReportFilters =>
    [
        new("all", LocalizationService.Current.Text("All records")),
        new("conflict", LocalizationService.Current.Text("Conflicts")),
        new("add", LocalizationService.Current.Text("Ready to add")),
        new("duplicate", LocalizationService.Current.Text("Duplicates")),
        new("excluded", LocalizationService.Current.Text("Excluded"))
    ];
    partial void OnReportFilterChanged(string value) { _page = 0; ShowPage(); }
    public bool IsDirty => HasSelectedSources && (!_committed || _previewFingerprint != CurrentFingerprint());
    private string CurrentFingerprint() { try { return JsonSerializer.Serialize(BuildRequest()); } catch (InvalidOperationException) { return ""; } }
    private IReadOnlyList<IdentityOption> NetworkOptions() => _networks.Select(item => new IdentityOption(item.Id, item.Id + " · " + DisplayFormatters.IdentityModeLabel(item.IdentityMode))).ToArray();
    private int _page;
    private const int PageSize = 100;

    [ObservableProperty] private string selectedSourceId = "";
    [ObservableProperty] private string reportIdInput = "";
    [ObservableProperty] private bool includeStats;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowTargetServerVisibility))] private bool includeInventories;
    [ObservableProperty] private string targetServerId = "";
    [ObservableProperty] private string networksText = "";
    [ObservableProperty] private string reportSummary = "No report loaded.";
    [ObservableProperty] private string pageText = "";
    [ObservableProperty] private string statusMessage = "Connect to Core and load its staged sources and networks.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;
    public Visibility ShowTargetServerVisibility => IncludeInventories ? Visibility.Visible : Visibility.Collapsed;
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
            var currentFilter = ReportFilter;
            OnPropertyChanged(nameof(ReportFilters));
            ReportFilter = currentFilter;
            UpdateNetworksText();
            foreach (var source in Sources) source.RefreshLanguage();
            if (_lastReport is { } report)
            {
                BuildReportSummary(report);
                ShowPage();
            }
            else
            {
                foreach (var row in Rows) row.RefreshLanguage();
            }
        };
    }

    private async Task RunAsync(Func<Task> action, bool isSaving = false)
    {
        if (IsBusy) return;
        IsBusy = true;
        IsSaving = isSaving;
        try { await action(); }
        catch (Exception ex) { StatusMessage = $"{ex.Message} Refresh the Core state before retrying a change."; }
        finally { IsSaving = false; IsBusy = false; }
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
        UpdateNetworksText();
        Sources.Clear();
        var options = NetworkOptions();
        var index = 0;
        foreach (var item in sourceResult.GetProperty("items").EnumerateArray())
        {
            index++;
            var id = item.GetProperty("id").GetString() ?? "";
            var size = item.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : 0;
            old.TryGetValue(id, out var existing);
            Sources.Add(new ImportSourceRow { Id = id, Description = FormatSourceLabel(index, id, size),
                Selected = existing?.Selected ?? false, NetworkId = existing?.NetworkId ?? _networks.FirstOrDefault()?.Id ?? "", NetworkOptions = options });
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
        var size = value.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number ? sz.GetInt64() : new FileInfo(file).Length;
        var existing = Sources.FirstOrDefault(item => item.Id == id);
        if (existing is not null) existing.Selected = true;
        else Sources.Add(new ImportSourceRow { Id = id, Description = System.IO.Path.GetFileName(file) + " · " + DisplayFormatters.FormatByteSize(size),
            Selected = true, NetworkId = _networks.FirstOrDefault()?.Id ?? "", NetworkOptions = NetworkOptions() });
        StatusMessage = "Source copy uploaded to Core. The original file is unchanged.";
    }, isSaving: true);

    public Task DeleteSourceAsync() => RunAsync(async () =>
    {
        RequireSources();
        if (string.IsNullOrWhiteSpace(SelectedSourceId)) throw new InvalidOperationException("Select a source row first.");
        await _api.ManagementRequestAsync(HttpMethod.Delete, "api/v1/imports/sources/" + CoreApiClient.ManagementSegment(SelectedSourceId), _sourceSession);
        var row = Sources.FirstOrDefault(s => s.Id == SelectedSourceId);
        if (row is not null) Sources.Remove(row);
        _excluded.RemoveWhere(id => id.StartsWith(SelectedSourceId + ":", StringComparison.Ordinal));
        StatusMessage = "Core's staged copy was removed; the original file was not touched.";
    }, isSaving: true);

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
    }, isSaving: true);

    public Task RestoreAsync() => RunAsync(async () =>
    {
        RequireReport();
        if (!_committed || _restored) throw new InvalidOperationException("Load a committed, unrestored report first.");
        var value = await _api.ManagementRequestAsync(HttpMethod.Post,
            "api/v1/imports/" + CoreApiClient.ManagementSegment(_reportId) + "/restore", _reportSession)
            ?? throw new InvalidDataException("Core returned no import report.");
        ApplyReport(value);
        StatusMessage = "Core completed the restore request. Review the report.";
    }, isSaving: true);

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

    private void UpdateNetworksText()
    {
        var zh = LocalizationService.Current.IsChinese;
        if (_networks.Count == 0)
        {
            NetworksText = "No configured Core networks. Configure a node first.";
            return;
        }
        var prefix = zh ? "可用网络：" : "Available networks: ";
        NetworksText = prefix + string.Join(", ", _networks.Select(n => n.Id + " (" + DisplayFormatters.IdentityModeLabel(n.IdentityMode) + ")"));
    }

    private static string FormatSourceLabel(int index, string id, long size)
    {
        var zh = LocalizationService.Current.IsChinese;
        var shortId = id.Length > 10 ? id[..10] : id;
        var label = zh ? $"数据源 #{index} ({shortId})" : $"Source #{index} ({shortId})";
        return label + " · " + DisplayFormatters.FormatByteSize(size);
    }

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
        var serverId = IncludeInventories && !string.IsNullOrWhiteSpace(TargetServerId) ? TargetServerId.Trim() : null;
        return new ImportPreviewRequest(sources, exclusions, IncludeStats, IncludeInventories, serverId);
    }
    private void ApplyReport(JsonElement value)
    {
        _lastReport = value.Clone();
        _reportId = value.GetProperty("id").GetString() ?? "";
        ReportIdInput = _reportId;
        _ready = value.GetProperty("ready").GetBoolean();
        _expiresAt = value.TryGetProperty("expires_at", out var expires) && expires.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(expires.GetString(), out var until) ? until : null;
        _committed = value.TryGetProperty("committed_at", out var committed) && committed.ValueKind == JsonValueKind.String;
        _restored = value.TryGetProperty("restored_at", out var restored) && restored.ValueKind == JsonValueKind.String;
        BuildReportSummary(value);
        _allRows.Clear();
        var zh = LocalizationService.Current.IsChinese;
        foreach (var row in value.GetProperty("rows").EnumerateArray())
        {
            var record = row.GetProperty("record");
            var player = record.GetProperty("player").GetProperty("name").GetString() ?? "";
            var network = record.GetProperty("network_id").GetString() ?? "";
            var ownerText = FormatOwnerElement(record);
            var sourcesText = FormatRowSources(row);
            var detailParts = new List<string>
            {
                (zh ? "网络: " : "Network: ") + network,
                (zh ? "归属: " : "Owner: ") + ownerText
            };
            if (!string.IsNullOrEmpty(sourcesText)) detailParts.Add((zh ? "来源: " : "Sources: ") + sourcesText);
            _allRows.Add(new ImportRowData(row.GetProperty("id").GetString() ?? "", player,
                row.GetProperty("status").GetString() ?? "", row.TryGetProperty("reason", out var reason) ? reason.GetString() ?? "" : "", string.Join(" · ", detailParts)));
        }
        _page = 0; ShowPage();
    }

    private void BuildReportSummary(JsonElement value)
    {
        var zh = LocalizationService.Current.IsChinese;
        var added = value.TryGetProperty("added", out var a) ? a.GetInt32() : 0;
        var duplicates = value.TryGetProperty("duplicates", out var d) ? d.GetInt32() : 0;
        var conflicts = value.TryGetProperty("conflicts", out var c) ? c.GetInt32() : 0;
        var excluded = value.TryGetProperty("excluded", out var ex) ? ex.GetInt32() : 0;
        var statsCount = value.TryGetProperty("stats_count", out var st) ? st.GetInt32() : 0;
        var invCount = value.TryGetProperty("inventories_count", out var inv) ? inv.GetInt32() : 0;
        var countsLine = zh
            ? $"可导入 {added} 条 · 重复 {duplicates} 条 · 冲突 {conflicts} 条 · 已排除 {excluded} 条"
            : $"Ready to add: {added} · Duplicates: {duplicates} · Conflicts: {conflicts} · Excluded: {excluded}";
        if (statsCount > 0)
            countsLine += zh ? $" · 玩家时长 {statsCount} 条" : $" · Player stats: {statsCount}";
        if (invCount > 0)
            countsLine += zh ? $" · 背包快照 {invCount} 条" : $" · Inventories: {invCount}";

        var stateText = _restored
            ? (zh ? "已回滚恢复" : "Restored")
            : _committed
                ? (zh ? "已提交生效" : "Committed")
                : _ready
                    ? (zh ? "预览就绪，可提交" : "Preview ready to commit")
                    : (zh ? "存在冲突或错误，尚不可提交" : "Not ready to commit");

        var metaParts = new List<string> { stateText };
        if (!_committed && _expiresAt is not null)
        {
            var expiryStr = DisplayFormatters.FormatTimestamp(_expiresAt);
            metaParts.Add((zh ? "预览有效期至 " : "Expires ") + expiryStr);
        }
        if (value.TryGetProperty("backup", out var backup) && backup.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(backup.GetString()))
        {
            metaParts.Add((zh ? "备份: " : "Backup: ") + System.IO.Path.GetFileName(backup.GetString()));
        }

        var lines = new List<string> { countsLine, string.Join(" · ", metaParts) };
        if (value.TryGetProperty("warnings", out var warnings) && warnings.ValueKind == JsonValueKind.Array && warnings.GetArrayLength() > 0)
        {
            var warnTexts = warnings.EnumerateArray().Select(w => w.ValueKind == JsonValueKind.String ? w.GetString() : w.GetRawText()).Where(s => !string.IsNullOrWhiteSpace(s));
            lines.Add((zh ? "提示: " : "Warnings: ") + string.Join("; ", warnTexts));
        }
        if (value.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
        {
            var errTexts = errors.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText()).Where(s => !string.IsNullOrWhiteSpace(s));
            lines.Add((zh ? "错误: " : "Errors: ") + string.Join("; ", errTexts));
        }
        ReportSummary = string.Join("\n", lines);
    }

    private static string FormatOwnerElement(JsonElement record)
    {
        if (!record.TryGetProperty("owner", out var owner) || owner.ValueKind != JsonValueKind.Object)
            return LocalizationService.Current.Text("Whitelist without an account");
        var platform = owner.TryGetProperty("platform", out var p) ? p.GetString() : null;
        var scope = owner.TryGetProperty("scope", out var s) ? s.GetString() : null;
        var id = owner.TryGetProperty("id", out var i) ? i.GetString() : null;
        return DisplayFormatters.FormatOwner(platform, scope, id);
    }

    private static string FormatRowSources(JsonElement row)
    {
        if (!row.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Array) return "";
        return string.Join(", ", sources.EnumerateArray()
            .Select(s => s.ValueKind == JsonValueKind.String ? s.GetString() ?? "" : "")
            .Where(s => !string.IsNullOrEmpty(s))
            .Select(s => s.Length > 10 ? s[..10] : s));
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
        var zh = LocalizationService.Current.IsChinese;
        PageText = zh
            ? $"第 {_page + 1} 页 · 共 {filtered.Length} 条（每页 {PageSize} 条）"
            : $"Page {_page + 1} · {filtered.Length} rows ({PageSize} per page)";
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
