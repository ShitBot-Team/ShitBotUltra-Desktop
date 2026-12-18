using System.Collections.ObjectModel;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class SectionsViewModel : ObservableObject
{
    public static readonly ConfigurationChoice[] SectionChoices =
    [
        new("server_groups", "Server groups"),
        new("nodes", "Game servers"), new("connections", "Bot adapters"),
        new("routes", "Message routes"), new("commands", "Conversation commands"),
        new("tasks", "Task configuration"), new("database", "Database storage"),
        new("binding", "Binding rules"), new("rendering", "Rendering settings")
    ];
    private static readonly string[] Names = ["connections", "server_groups", "nodes", "routes", "commands", "tasks", "database", "binding", "rendering"];
    private readonly CoreApiClient _api;
    private readonly LocalConfigStore _configStore;
    private readonly DesktopSettingsStore _settingsStore;
    private string _revision = "";
    private string _draftText = "";
    private JsonObject? _baseline;
    private JsonObject? _draft;
    private readonly Dictionary<string, HashSet<string>> _persisted = new(StringComparer.Ordinal);

    [ObservableProperty] private string sectionsText = "";
    [ObservableProperty] private string selectedSection = "nodes";
    [ObservableProperty] private ConfigurationRecordRow? selectedRecord;
    [ObservableProperty] private string secretName = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanFillCreatedSecret))] private string createdSecret = "";
    [ObservableProperty] private string createdSecretValue = "";
    [ObservableProperty] private string conversationStatus = "Receive a message in the target conversation, then refresh discovery.";
    [ObservableProperty] private string databaseProbeStatus = "";
    [ObservableProperty] private string statusMessage = "Loading shared config.yaml...";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;
    public ObservableCollection<ConfigurationRecordRow> Records { get; } = [];
    public ObservableCollection<ObservedConversationChoice> Conversations { get; } = [];
    public bool CanEdit => !IsBusy;
    public bool HasDocument => _draft is not null;
    public bool IsCollection => SelectedSection is not ("database" or "binding" or "rendering");
    public bool IsSingleObject => HasDocument && !IsCollection;
    public bool IsDatabaseSection => HasDocument && SelectedSection == "database";
    public bool HasDatabaseProbeStatus => !string.IsNullOrWhiteSpace(DatabaseProbeStatus);
    public bool HasSelectedRecord => SelectedRecord is not null;
    public bool SupportsSecrets => SelectedSection is "nodes" or "connections" or "database";
    public bool CanFillCreatedSecret => SupportsSecrets && CurrentRecord is not null && !string.IsNullOrEmpty(CreatedSecret) && !HasAdvancedDraft;
    public bool HasAdvancedDraft => _draft is not null && DisplayFormatters.NormalizeLineEndings(SectionsText) != _draftText;
    public bool IsDirty => _baseline is not null && (HasAdvancedDraft || !JsonNode.DeepEquals(_draft, _baseline));
    public bool IsCurrentSession => HasDocument;
    public JsonObject? CurrentRecord => IsCollection ? SelectedRecord?.Data : _draft?[SelectedSection] as JsonObject;
    public event Action? EditorChanged;

    public SectionsViewModel(CoreApiClient api, LocalConfigStore? configStore = null, DesktopSettingsStore? settingsStore = null)
    {
        _api = api;
        _configStore = configStore ?? new LocalConfigStore();
        _settingsStore = settingsStore ?? new DesktopSettingsStore();
    }

    partial void OnSelectedSectionChanged(string value)
    {
        RefreshRecords();
        OnPropertyChanged(nameof(IsCollection));
        OnPropertyChanged(nameof(IsSingleObject));
        OnPropertyChanged(nameof(IsDatabaseSection));
        OnPropertyChanged(nameof(SupportsSecrets));
        OnPropertyChanged(nameof(CanFillCreatedSecret));
        EditorChanged?.Invoke();
    }
    partial void OnDatabaseProbeStatusChanged(string value) => OnPropertyChanged(nameof(HasDatabaseProbeStatus));
    partial void OnSelectedRecordChanged(ConfigurationRecordRow? value)
    {
        OnPropertyChanged(nameof(HasSelectedRecord));
        OnPropertyChanged(nameof(CanFillCreatedSecret));
        EditorChanged?.Invoke();
    }
    partial void OnSectionsTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasAdvancedDraft));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(CanFillCreatedSecret));
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await action(); }
        catch (Exception ex) { StatusMessage = ex.Message + " Your draft was kept; reload and merge if Core reports a revision conflict."; }
        finally { IsBusy = false; }
    }

    public Task LoadAsync(bool discardDraft = false) => RunAsync(async () =>
    {
        if (IsDirty && !discardDraft)
            throw new InvalidOperationException("An unsaved draft is open. Save it or explicitly discard it before reloading.");
        var localDoc = await _configStore.LoadSectionsAsync();
        Receive(localDoc.Revision, localDoc.Sections);
        StatusMessage = localDoc.FileExists
            ? "Loaded shared local config.yaml. Edits are saved directly to disk without HTTP calls."
            : "Initialized default configuration draft. Saving creates local config.yaml directly.";
        if (_api.IsAuthenticated)
            await LoadConversationsCoreAsync();
    });

    private void Receive(string revision, JsonObject config, string? preferredKey = null)
    {
        _revision = revision;
        var sections = new JsonObject();
        foreach (var name in Names)
            sections[name] = config[name]?.DeepClone() ?? (name is "database" or "binding" or "rendering" ? (JsonNode)new JsonObject() : new JsonArray());
        if (sections["database"] is JsonObject dbObj && dbObj["driver"] is null)
            dbObj["driver"] = "sqlite";
        ValidateShape(sections);
        _baseline = (JsonObject)sections.DeepClone();
        _draft = sections;
        _persisted.Clear();
        foreach (var name in Names.Where(n => n is not ("database" or "binding" or "rendering")))
            _persisted[name] = sections[name]!.AsArray().OfType<JsonObject>()
                .Select(item => item[name == "commands" ? "name" : "id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
        SynchronizeSource();
        RefreshRecords(preferredKey);
        OnPropertyChanged(nameof(HasDocument));
        OnPropertyChanged(nameof(IsSingleObject));
        OnPropertyChanged(nameof(IsDatabaseSection));
        EditorChanged?.Invoke();
    }

    private void RefreshRecords(string? preferredKey = null)
    {
        Records.Clear();
        SelectedRecord = null;
        if (_draft?[SelectedSection] is JsonArray items)
        {
            var key = SelectedSection == "commands" ? "name" : "id";
            foreach (var item in items.OfType<JsonObject>())
                Records.Add(new ConfigurationRecordRow(item, _persisted.GetValueOrDefault(SelectedSection)?.Contains(item[key]?.ToString() ?? "") == true, key, SelectedSection));
            SelectedRecord = (preferredKey is not null
                ? Records.FirstOrDefault(row => string.Equals(row.Data[key]?.ToString(), preferredKey, StringComparison.Ordinal))
                : null) ?? Records.FirstOrDefault();
        }
    }

    private void SynchronizeSource()
    {
        _draftText = DisplayFormatters.NormalizeLineEndings(_draft?.ToJsonString(CoreJsonContext.PrettyDefault.Options));
        SectionsText = _draftText;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(HasAdvancedDraft));
    }

    public void ApplyAdvancedDraft()
    {
        try
        {
            RequireCurrent();
            var value = JsonNode.Parse(SectionsText) as JsonObject ?? throw new InvalidDataException("Sections must be a JSON object.");
            ValidateShape(value);
            _draft = value;
            SynchronizeSource();
            RefreshRecords();
            StatusMessage = "Advanced JSON copied to the forms. Save to persist the configuration.";
            EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public void DiscardAdvancedDraft()
    {
        SectionsText = _draftText;
        OnPropertyChanged(nameof(HasAdvancedDraft));
        OnPropertyChanged(nameof(IsDirty));
        EditorChanged?.Invoke();
    }

    public Task SaveAsync() => RunAsync(() => SaveCoreAsync());
    private async Task SaveCoreAsync(string? preferredKey = null)
    {
        RequireCurrent();
        IsSaving = true;
        try
        {
            var current = HasAdvancedDraft
                ? JsonNode.Parse(SectionsText) as JsonObject ?? throw new InvalidDataException("Sections must be a JSON object.")
                : _draft!;
            ValidateShape(current);
            var changes = new JsonObject();
            foreach (var name in Names)
                if (!JsonNode.DeepEquals(current[name], _baseline![name])) changes[name] = current[name]?.DeepClone();
            if (changes.Count == 0) { StatusMessage = "No sections have changed."; return; }
            var settings = await _settingsStore.LoadAsync();
            var saved = await _configStore.SaveSectionsAsync(changes, _revision, settings.CliExecutablePath);
            Receive(saved.Revision, saved.Sections, preferredKey);
            StatusMessage = "Configuration saved directly to local config.yaml. Restart Core to activate these changes.";
        }
        finally { IsSaving = false; }
    }

    public void AddRecord()
    {
        try
        {
            RequireForm();
            if (!IsCollection) return;
            var data = CreateRecord(SelectedSection);
            _draft![SelectedSection]!.AsArray().Add((JsonNode)data);
            var row = new ConfigurationRecordRow(data, false, SelectedSection == "commands" ? "name" : "id", SelectedSection);
            Records.Add(row); SelectedRecord = row;
            SynchronizeSource();
            EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public void RemoveRecord()
    {
        try
        {
            RequireForm();
            if (SelectedRecord is null || !IsCollection) return;
            _draft![SelectedSection]!.AsArray().Remove(SelectedRecord.Data);
            Records.Remove(SelectedRecord); SelectedRecord = Records.FirstOrDefault();
            SynchronizeSource();
            EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public Task RefreshConversationsAsync() => RunAsync(LoadConversationsCoreAsync);
    private async Task LoadConversationsCoreAsync()
    {
        Conversations.Clear();
        if (!_api.IsAuthenticated)
        {
            ConversationStatus = "Connect to Core to discover live conversations, or enter Conversation ID manually.";
            return;
        }
        try
        {
            var result = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/conversations", _api.ConnectionVersion)
                ?? throw new InvalidDataException("Core returned no conversation list.");
            foreach (var item in result.GetProperty("items").EnumerateArray())
            {
                var conversation = JsonNode.Parse(item.GetProperty("conversation").GetRawText())!.AsObject();
                var connection = item.GetProperty("connection_id").GetString() ?? "";
                var kindLabel = DisplayFormatters.ConversationKindLabel(conversation["kind"]?.ToString());
                Conversations.Add(new ObservedConversationChoice(connection + " · " + kindLabel + " · " + conversation["id"], connection, conversation));
            }
            ConversationStatus = Conversations.Count == 0
                ? "No conversations observed. Send a message to the connected bot and refresh."
                : "Select a discovered conversation to fill its platform, scope, kind and ID together.";
        }
        catch (CoreApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        { ConversationStatus = "This Core version does not support conversation discovery. Enter the routing address manually or update Core."; }
        catch (Exception ex) { ConversationStatus = ex.Message; }
    }

    public void UseConversation(ObservedConversationChoice choice)
    {
        try
        {
            RequireForm();
            if (SelectedSection != "routes" || CurrentRecord is null) return;
            ApplyConversation(CurrentRecord, choice);
            SelectedRecord?.RefreshLabel();
            SynchronizeSource(); EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public void ApplyConversation(JsonObject record, ObservedConversationChoice choice)
    {
        var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == choice.ConnectionId)
            ?? throw new InvalidOperationException("The discovered connection is not present in this configuration draft.");
        if ((connection["type"]?.ToString() is "qq.official" or "discord") && choice.Conversation["scope"]?.ToString() != connection["account_id"]?.ToString())
            throw new InvalidOperationException("The discovered conversation belongs to a different application scope.");
        record["connection_id"] = choice.ConnectionId;
        record["conversation"] = choice.Conversation.DeepClone();
        if (connection["type"]?.ToString() is "qq.official" or "discord") record["unbind_on_leave"] = false;
    }

    [GeneratedRegex("[^A-Za-z0-9_.-]", RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeSecretCharRegex();
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidSecretNameRegex();
    [GeneratedRegex("^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReservedWindowsNameRegex();

    public void SetField(ConfigurationField field, object value)
    {
        try
        {
            RequireForm();
            var record = CurrentRecord ?? throw new InvalidOperationException("Select a record first.");
            var rebuild = WriteFieldValue(SelectedSection, record, field, value);
            SelectedRecord?.RefreshLabel();
            SynchronizeSource();
            if (rebuild) EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public JsonObject CreateModalDraft(string section)
    {
        RequireForm();
        return CreateRecord(section);
    }

    public async Task<string?> ResolveInlineSecretAsync(string section, JsonObject record, string rawSecret, bool generateRandom)
    {
        if (section is not ("nodes" or "connections")) return null;
        var secret = generateRandom ? "" : rawSecret.Trim();
        if (!generateRandom && secret.Length == 0) return null;

        var rawId = (record["id"]?.ToString() ?? section).Trim();
        var baseName = UnsafeSecretCharRegex().Replace(rawId, "-").Trim('.');
        if (string.IsNullOrEmpty(baseName) || ReservedWindowsNameRegex().IsMatch(baseName.Split('.')[0]))
            baseName = section + "-secret";
        var candidate = baseName[..Math.Min(56, baseName.Length)] + ".token";

        var created = await _configStore.CreateSecretAsync(candidate, secret, allowRenameOnCollision: true);
        record["token"] = created.Reference;
        CreatedSecret = created.Reference;
        CreatedSecretValue = created.Value;
        return created.Value;
    }

    public ConfigurationRecordRow? FindRecordRow(string section, string keyValue)
    {
        if (_draft?[section] is not JsonArray array) return null;
        var key = section == "commands" ? "name" : "id";
        var data = array.OfType<JsonObject>()
            .FirstOrDefault(item => string.Equals(item[key]?.ToString(), keyValue, StringComparison.Ordinal));
        if (data is null) return null;
        var persisted = _persisted.GetValueOrDefault(section)?.Contains(keyValue) == true;
        return new ConfigurationRecordRow(data, persisted, key, section);
    }

    public async Task CommitRecordModalAsync(string section, JsonObject modalRecord, ConfigurationRecordRow? existingRow, string rawSecret, bool generateRandom, bool saveNow)
    {
        RequireForm();
        if (section is "database" or "binding" or "rendering") throw new InvalidOperationException("This section does not contain a record collection.");
        var key = section == "commands" ? "name" : "id";
        var recordId = modalRecord[key]?.ToString()?.Trim() ?? "";
        if (recordId.Length == 0) throw new InvalidDataException("Record ID cannot be empty.");
        modalRecord[key] = recordId;

        var candidate = (JsonObject)modalRecord.DeepClone();
        await ResolveInlineSecretAsync(section, candidate, rawSecret, generateRandom);

        var prevDraft = (JsonObject)_draft!.DeepClone();
        try
        {
            var array = _draft![section]!.AsArray();
            if (existingRow is null)
            {
                array.Add((JsonNode)candidate);
            }
            else
            {
                var idx = -1;
                for (var i = 0; i < array.Count; i++)
                {
                    if (ReferenceEquals(array[i], existingRow.Data)) { idx = i; break; }
                }
                if (idx >= 0) array[idx] = candidate;
                else array.Add((JsonNode)candidate);
            }
            SynchronizeSource();
            var preferredKey = section == SelectedSection ? recordId : null;
            if (saveNow)
            {
                await SaveCoreAsync(preferredKey);
            }
            else
            {
                if (section == SelectedSection) RefreshRecords(preferredKey);
                EditorChanged?.Invoke();
                StatusMessage = "Changes staged in draft. Save changed sections to persist.";
            }
        }
        catch
        {
            _draft = prevDraft;
            SynchronizeSource();
            RefreshRecords();
            EditorChanged?.Invoke();
            throw;
        }
    }

    public Task TestDatabaseAsync() => RunAsync(async () =>
    {
        RequireForm();
        var db = _draft?["database"] as JsonObject ?? new JsonObject();
        var drv = (db["driver"]?.ToString() ?? "sqlite").Trim();
        var dsn = (db["dsn"]?.ToString() ?? "").Trim();
        int.TryParse(db["max_open_conns"]?.ToString(), out var maxOpen);
        int.TryParse(db["max_idle_conns"]?.ToString(), out var maxIdle);
        var res = await _api.TestDatabaseConnectionAsync(new DatabaseConfigPayload(drv, dsn, maxOpen, maxIdle));
        var zh = LocalizationService.Current.IsChinese;
        DatabaseProbeStatus = zh
            ? $"数据库连接成功：{res.Driver.ToUpperInvariant()} · 延迟 {res.LatencyMs} ms"
            : $"Database reachable: {res.Driver.ToUpperInvariant()} · {res.LatencyMs} ms";
        StatusMessage = DatabaseProbeStatus;
    });

    public Task CreateSecretAsync(string value) => RunAsync(async () =>
    {
        var created = await _configStore.CreateSecretAsync(SecretName, value, allowRenameOnCollision: false);
        CreatedSecret = created.Reference;
        CreatedSecretValue = created.Value;
        StatusMessage = "Credential created directly in secrets/. Copy its reference to the connection form; the value is hidden by default.";
    });

    public void ClearSecret() { CreatedSecret = ""; CreatedSecretValue = ""; }

    public void FillCreatedSecret()
    {
        try
        {
            RequireForm();
            if (!SupportsSecrets || CurrentRecord is null || string.IsNullOrEmpty(CreatedSecret)) return;
            var targetField = SelectedSection == "database" ? "dsn" : "token";
            WritePath(CurrentRecord, targetField, JsonValue.Create(CreatedSecret));
            SelectedRecord?.RefreshLabel();
            SynchronizeSource();
            EditorChanged?.Invoke();
            StatusMessage = "Credential reference filled into the current record. Save configuration to persist.";
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    private IEnumerable<JsonObject> Items(string name) => _draft?[name] is JsonArray array ? array.OfType<JsonObject>() : [];
    private void RequireCurrent()
    {
        if (_draft is null || _baseline is null || string.IsNullOrWhiteSpace(_revision) || !IsCurrentSession)
            throw new InvalidOperationException("Load configuration for the current Core connection first.");
    }
    private void RequireForm()
    {
        RequireCurrent();
        if (HasAdvancedDraft) throw new InvalidOperationException("Apply or discard the advanced JSON draft before editing forms.");
    }
}
