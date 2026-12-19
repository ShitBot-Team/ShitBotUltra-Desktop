using System.Collections.ObjectModel;
using System.Net;
using System.Security.Cryptography;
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
        new("binding", "Binding rules"), new("rendering", "Rendering settings"),
        new("password_reset", "Password reset & SMTP")
    ];
    private static readonly string[] Names = ["connections", "server_groups", "nodes", "routes", "commands", "tasks", "database", "binding", "rendering", "password_reset"];
    private readonly CoreApiClient _api;
    private readonly LocalConfigStore _configStore;
    private readonly DesktopSettingsStore _settingsStore;
    private string _revision = "";
    private string _draftText = "";
    private long _loadedSessionVersion = -1;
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
    [ObservableProperty] private string smtpSecretInput = "";
    [ObservableProperty] private string smtpTestRecipient = "";
    [ObservableProperty] private string smtpProbeStatus = "";
    [ObservableProperty] private string statusMessage = "Loading configuration...";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;
    [ObservableProperty] private bool isLiveHttpMode;
    [ObservableProperty] private bool restartRequired;
    [ObservableProperty] private bool isErrorStatus;
    public ObservableCollection<ConfigurationRecordRow> Records { get; } = [];
    public ObservableCollection<ObservedConversationChoice> Conversations { get; } = [];
    public bool CanEdit => !IsBusy;
    public bool HasDocument => _draft is not null;
    public bool IsCollection => SelectedSection is not ("database" or "binding" or "rendering" or "password_reset");
    public bool IsSingleObject => HasDocument && !IsCollection;
    public bool IsDatabaseSection => HasDocument && SelectedSection == "database";
    public bool IsPasswordResetSection => HasDocument && SelectedSection == "password_reset";
    public bool HasDatabaseProbeStatus => !string.IsNullOrWhiteSpace(DatabaseProbeStatus);
    public bool HasSmtpProbeStatus => !string.IsNullOrWhiteSpace(SmtpProbeStatus);
    public bool HasSelectedRecord => SelectedRecord is not null;
    public bool SupportsSecrets => SelectedSection is "nodes" or "connections" or "database" or "password_reset";
    public bool CanFillCreatedSecret => SupportsSecrets && CurrentRecord is not null && !string.IsNullOrEmpty(CreatedSecret) && !HasAdvancedDraft;
    public bool HasAdvancedDraft => _draft is not null && DisplayFormatters.NormalizeLineEndings(SectionsText) != _draftText;
    public bool IsDirty => _baseline is not null && (HasAdvancedDraft || !JsonNode.DeepEquals(_draft, _baseline));
    public bool IsCurrentSession => HasDocument;
    public JsonObject? CurrentRecord => IsCollection ? SelectedRecord?.Data : _draft?[SelectedSection] as JsonObject;
    public string LastCommittedRecordKey { get; private set; } = "";
    public event Action? EditorChanged;
    public event Action? DraftChanged;
    public event Action? ConfigurationSaved;

    private void RaiseDraftAndEditorChanged()
    {
        EditorChanged?.Invoke();
        DraftChanged?.Invoke();
    }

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
        OnPropertyChanged(nameof(IsPasswordResetSection));
        OnPropertyChanged(nameof(SupportsSecrets));
        OnPropertyChanged(nameof(CanFillCreatedSecret));
        EditorChanged?.Invoke();
    }
    partial void OnDatabaseProbeStatusChanged(string value) => OnPropertyChanged(nameof(HasDatabaseProbeStatus));
    partial void OnSmtpProbeStatusChanged(string value) => OnPropertyChanged(nameof(HasSmtpProbeStatus));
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

    private void SetStatus(string message)
    {
        IsErrorStatus = false;
        StatusMessage = message;
    }

    public void ReportError(string message)
    {
        IsErrorStatus = true;
        StatusMessage = message;
    }

    public string ConsumeLastCommittedRecordKey()
    {
        var key = LastCommittedRecordKey;
        LastCommittedRecordKey = "";
        return key;
    }

    private void RaiseConfigurationSaved()
    {
        var handlers = ConfigurationSaved;
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action>())
        {
            try { handler(); }
            catch (Exception ex) { ReportError(ex.Message); }
        }
    }

    private async Task<bool> RunAsync(Func<Task> action)
    {
        if (IsBusy) return false;
        IsBusy = true;
        IsErrorStatus = false;
        try
        {
            await action();
            return true;
        }
        catch (Exception ex)
        {
            ReportError(ex.Message + " Your draft was kept; reload and merge if Core reports a revision conflict.");
            return false;
        }
        finally { IsBusy = false; }
    }

    public Task LoadAsync(bool discardDraft = false) => RunAsync(async () =>
    {
        if (IsDirty && !discardDraft)
            throw new InvalidOperationException("An unsaved draft is open. Save it or explicitly discard it before reloading.");
        if (_api.IsAuthenticated)
        {
            var doc = await _api.GetConfigSectionsAsync();
            IsLiveHttpMode = true;
            RestartRequired = doc.RestartRequired;
            _loadedSessionVersion = _api.ConnectionVersion;
            Receive(doc.Revision, doc.Config);
            SetStatus(RestartRequired
                ? "Loaded live configuration from Core. Restart Core to apply pending HTTP or database changes."
                : "Connected to Core live cache & database. Changes take effect immediately without restart.");
            await LoadConversationsCoreAsync();
        }
        else
        {
            var localDoc = await _configStore.LoadSectionsAsync();
            IsLiveHttpMode = false;
            RestartRequired = false;
            _loadedSessionVersion = -1;
            Receive(localDoc.Revision, localDoc.Sections);
            SetStatus(localDoc.FileExists
                ? "Core is offline. Editing local config.yaml directly; changes will load on next Core start."
                : "Initialized default configuration draft. Saving creates local config.yaml directly.");
        }
    });

    private void Receive(string revision, JsonObject config, string? preferredKey = null)
    {
        _revision = revision;
        var sections = new JsonObject();
        foreach (var name in Names)
            sections[name] = config[name]?.DeepClone() ?? (name is "database" or "binding" or "rendering" or "password_reset" ? (JsonNode)new JsonObject() : new JsonArray());
        if (sections["database"] is JsonObject dbObj && dbObj["driver"] is null)
            dbObj["driver"] = "sqlite";
        ValidateShape(sections);
        _baseline = (JsonObject)sections.DeepClone();
        _draft = sections;
        _persisted.Clear();
        foreach (var name in Names.Where(n => n is not ("database" or "binding" or "rendering" or "password_reset")))
            _persisted[name] = sections[name]!.AsArray().OfType<JsonObject>()
                .Select(item => item[name == "commands" ? "name" : "id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
        SynchronizeSource();
        RefreshRecords(preferredKey);
        OnPropertyChanged(nameof(HasDocument));
        OnPropertyChanged(nameof(IsSingleObject));
        OnPropertyChanged(nameof(IsDatabaseSection));
        OnPropertyChanged(nameof(IsPasswordResetSection));
        RaiseDraftAndEditorChanged();
    }

    public async Task EnsureLoadedAsync()
    {
        if (!HasDocument && !IsBusy)
            await LoadAsync();
        else if (!IsBusy && !IsDirty && _api.IsAuthenticated && (!IsLiveHttpMode || _loadedSessionVersion != _api.ConnectionVersion))
            await LoadAsync();
    }

    public IReadOnlyList<ConfigurationRecordRow> GetCollectionRows(string section)
    {
        if (_draft?[section] is not JsonArray items) return [];
        var key = section == "commands" ? "name" : "id";
        var persistedSet = _persisted.GetValueOrDefault(section);
        return items.OfType<JsonObject>()
            .Select(item => new ConfigurationRecordRow(
                item,
                persistedSet?.Contains(item[key]?.ToString() ?? "") == true,
                key,
                section))
            .ToArray();
    }

    public JsonObject? GetSectionObject(string section) => _draft?[section] as JsonObject;

    public bool SetSectionField(string section, JsonObject record, ConfigurationField field, object value)
    {
        try
        {
            RequireForm();
            var rebuild = WriteFieldValue(section, record, field, value);
            if (SelectedRecord is not null && ReferenceEquals(SelectedRecord.Data, record))
                SelectedRecord.RefreshLabel();
            SynchronizeSource();
            if (rebuild) RaiseDraftAndEditorChanged();
            else DraftChanged?.Invoke();
            return rebuild;
        }
        catch (Exception ex)
        {
            ReportError(ex.Message);
            return false;
        }
    }

    public bool ToggleBoolean(string section, JsonObject record, string path)
    {
        try
        {
            RequireForm();
            var field = new ConfigurationField(path, path, ConfigurationFieldKind.Boolean);
            var next = !ReadFieldChecked(record, field);
            WriteFieldValue(section, record, field, next);
            if (SelectedRecord is not null && ReferenceEquals(SelectedRecord.Data, record))
                SelectedRecord.RefreshLabel();
            SynchronizeSource();
            DraftChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            ReportError(ex.Message);
            return false;
        }
    }

    public void AddRecordTo(string section, JsonObject? template = null)
    {
        try
        {
            RequireForm();
            var array = _draft![section] as JsonArray ?? throw new InvalidOperationException("This section does not contain a record collection.");
            var data = template ?? CreateRecord(section);
            array.Add((JsonNode)data);
            if (section == SelectedSection) RefreshRecords(data[section == "commands" ? "name" : "id"]?.ToString());
            SynchronizeSource();
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    public Task RemoveRecordAndSaveAsync(string section, ConfigurationRecordRow row) => RemoveRecordAndSaveCoreAsync(section, row);

    public async Task<bool> RemoveRecordAndSaveWithResultAsync(string section, ConfigurationRecordRow row)
    {
        if (IsBusy) return false;
        IsBusy = true;
        IsErrorStatus = false;
        JsonObject? prevDraft = null;
        var prevKey = LastCommittedRecordKey;
        var saved = false;
        try
        {
            RequireForm();
            var array = _draft![section] as JsonArray ?? throw new InvalidOperationException("This section does not contain a record collection.");
            prevDraft = (JsonObject)_draft.DeepClone();
            var key = section == "commands" ? "name" : "id";
            var targetKey = row.Data[key]?.ToString();
            var idx = FindRecordIndex(array, row.Data, key, targetKey);
            if (idx < 0)
                throw new InvalidOperationException("The edited record no longer exists in this draft.");
            array.RemoveAt(idx);
            if (!string.IsNullOrEmpty(targetKey) && string.Equals(LastCommittedRecordKey, targetKey, StringComparison.Ordinal))
                LastCommittedRecordKey = "";
            SynchronizeSource();
            saved = await SaveCoreAsync();
        }
        catch (Exception ex)
        {
            if (prevDraft is not null)
            {
                _draft = prevDraft;
                LastCommittedRecordKey = prevKey;
                SynchronizeSource();
                RefreshRecords();
                RaiseDraftAndEditorChanged();
            }
            ReportError(ex.Message);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
        if (saved) RaiseConfigurationSaved();
        return true;
    }

    private Task RemoveRecordAndSaveCoreAsync(string section, ConfigurationRecordRow row) => RemoveRecordAndSaveWithResultAsync(section, row);

    public async Task<bool> ToggleBooleanAndSaveAsync(string section, JsonObject record, string path)
    {
        if (IsBusy) return false;
        IsBusy = true;
        IsErrorStatus = false;
        JsonObject? prevDraft = null;
        var saved = false;
        try
        {
            RequireForm();
            var array = _draft![section] as JsonArray ?? throw new InvalidOperationException("This section does not contain a record collection.");
            var key = section == "commands" ? "name" : "id";
            var targetKey = record[key]?.ToString();
            var idx = FindRecordIndex(array, record, key, targetKey);
            if (idx < 0 || array[idx] is not JsonObject targetRecord)
                throw new InvalidOperationException("The edited record no longer exists in this draft.");

            prevDraft = (JsonObject)_draft.DeepClone();
            var field = new ConfigurationField(path, path, ConfigurationFieldKind.Boolean);
            var next = !ReadFieldChecked(targetRecord, field);
            WriteFieldValue(section, targetRecord, field, next);
            if (SelectedRecord is not null && ReferenceEquals(SelectedRecord.Data, targetRecord))
                SelectedRecord.RefreshLabel();
            SynchronizeSource();
            saved = await SaveCoreAsync(section == SelectedSection ? targetKey : null);
        }
        catch (Exception ex)
        {
            if (prevDraft is not null)
            {
                _draft = prevDraft;
                SynchronizeSource();
                RefreshRecords();
                RaiseDraftAndEditorChanged();
            }
            ReportError(ex.Message);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
        if (saved) RaiseConfigurationSaved();
        return true;
    }

    private static int FindRecordIndex(JsonArray array, JsonObject data, string key, string? keyValue)
    {
        for (var i = 0; i < array.Count; i++)
        {
            if (ReferenceEquals(array[i], data)) return i;
        }
        if (!string.IsNullOrEmpty(keyValue))
        {
            for (var i = 0; i < array.Count; i++)
            {
                if (string.Equals(array[i]?[key]?.ToString(), keyValue, StringComparison.Ordinal)) return i;
            }
        }
        return -1;
    }

    public void RemoveRecordFrom(string section, ConfigurationRecordRow row)
    {
        try
        {
            RequireForm();
            var array = _draft![section] as JsonArray ?? throw new InvalidOperationException("This section does not contain a record collection.");
            array.Remove(row.Data);
            if (section == SelectedSection) RefreshRecords();
            SynchronizeSource();
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    public void DiscardDraftChanges()
    {
        if (_baseline is null) return;
        _draft = (JsonObject)_baseline.DeepClone();
        SynchronizeSource();
        RefreshRecords();
        SetStatus("Discarded unsaved edits in the current draft.");
        RaiseDraftAndEditorChanged();
    }

    public void ApplySmtpPreset(string preset)
    {
        try
        {
            RequireForm();
            var pr = _draft!["password_reset"] as JsonObject ?? new JsonObject();
            _draft["password_reset"] = pr;
            var smtp = pr["smtp"] as JsonObject ?? new JsonObject();
            pr["smtp"] = smtp;
            switch (preset)
            {
                case "qq":
                    smtp["enabled"] = true;
                    smtp["host"] = "smtp.qq.com";
                    smtp["port"] = 465;
                    smtp["security"] = "ssl";
                    smtp["recipient_domain"] = "qq.com";
                    SetStatus("Applied QQ Mail preset (smtp.qq.com:465 SSL). Enter your email and QQ authorization code below.");
                    break;
                case "163":
                    smtp["enabled"] = true;
                    smtp["host"] = "smtp.163.com";
                    smtp["port"] = 465;
                    smtp["security"] = "ssl";
                    smtp["recipient_domain"] = "163.com";
                    SetStatus("Applied 163 Mail preset (smtp.163.com:465 SSL). Enter your email and authorization code below.");
                    break;
                default:
                    smtp["enabled"] = true;
                    smtp["port"] = 587;
                    smtp["security"] = "starttls";
                    SetStatus("Applied custom STARTTLS preset (port 587). Enter SMTP host and credentials.");
                    break;
            }
            SynchronizeSource();
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    public async Task SaveAndRestartCoreAsync(Func<Task>? restartCoreAsync = null)
    {
        if (IsBusy) return;
        if (IsDirty && !await SaveAsync()) return;
        if (IsDirty || restartCoreAsync is null) return;
        await restartCoreAsync();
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
            SetStatus("Advanced JSON copied to the forms. Save to persist the configuration.");
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    public void DiscardAdvancedDraft()
    {
        SectionsText = _draftText;
        OnPropertyChanged(nameof(HasAdvancedDraft));
        OnPropertyChanged(nameof(IsDirty));
        RaiseDraftAndEditorChanged();
    }

    public async Task<bool> SaveAsync()
    {
        var didSave = false;
        var ok = await RunAsync(async () => didSave = await SaveCoreAsync());
        if (ok && didSave) RaiseConfigurationSaved();
        return ok;
    }

    private async Task<bool> SaveCoreAsync(string? preferredKey = null)
    {
        RequireCurrent();
        IsSaving = true;
        var prevRevision = _revision;
        try
        {
            var current = HasAdvancedDraft
                ? JsonNode.Parse(SectionsText) as JsonObject ?? throw new InvalidDataException("Sections must be a JSON object.")
                : _draft!;
            ValidateShape(current);
            var changes = new JsonObject();
            foreach (var name in Names)
                if (!JsonNode.DeepEquals(current[name], _baseline![name])) changes[name] = current[name]?.DeepClone();
            if (changes.Count == 0) { SetStatus("No sections have changed."); return false; }

            if (_api.IsAuthenticated)
            {
                if (!IsLiveHttpMode)
                {
                    var live = await _api.GetConfigSectionsAsync();
                    if (!string.Equals(live.Revision, prevRevision, StringComparison.Ordinal))
                        throw new InvalidOperationException("Core's live configuration changed while offline. Reload and merge before saving.");
                    _revision = live.Revision;
                }
                var saved = await _api.PatchConfigSectionsAsync(changes, _revision);
                IsLiveHttpMode = true;
                RestartRequired = saved.RestartRequired;
                _loadedSessionVersion = _api.ConnectionVersion;
                Receive(saved.Revision, saved.Config, preferredKey);
                SetStatus(saved.RestartRequired
                    ? "Saved to Core database & config.yaml. Restart Core to switch database or listener transport."
                    : "Saved to Core cache & database and activated immediately.");
            }
            else
            {
                var settings = await _settingsStore.LoadAsync();
                var saved = await _configStore.SaveSectionsAsync(changes, _revision, settings.CliExecutablePath);
                IsLiveHttpMode = false;
                RestartRequired = false;
                _loadedSessionVersion = -1;
                Receive(saved.Revision, saved.Sections, preferredKey);
                SetStatus("Core is offline. Saved to local config.yaml; changes will load on next Core start.");
            }
            return true;
        }
        catch
        {
            _revision = prevRevision;
            throw;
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
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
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
            RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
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
            SynchronizeSource(); RaiseDraftAndEditorChanged();
        }
        catch (Exception ex) { ReportError(ex.Message); }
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
            if (rebuild) RaiseDraftAndEditorChanged();
            else DraftChanged?.Invoke();
        }
        catch (Exception ex) { ReportError(ex.Message); }
    }

    public JsonObject CreateModalDraft(string section)
    {
        RequireForm();
        return CreateRecord(section);
    }

    private static string BuildCollisionSecretName(string original)
    {
        var stem = Path.GetFileNameWithoutExtension(original);
        var ext = Path.GetExtension(original);
        var suffix = $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}";
        var maxStem = Math.Max(1, 63 - suffix.Length - ext.Length - 1);
        return $"{stem[..Math.Min(maxStem, stem.Length)]}-{suffix}{ext}";
    }

    private async Task<LocalSecretResult> CreateManagedSecretAsync(string name, string rawValue, bool allowRenameOnCollision)
    {
        if (!_api.IsAuthenticated)
            return await _configStore.CreateSecretAsync(name, rawValue, allowRenameOnCollision);

        var trimmedName = name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName)
            || !ValidSecretNameRegex().IsMatch(trimmedName)
            || trimmedName.EndsWith('.')
            || ReservedWindowsNameRegex().IsMatch(trimmedName.Split('.')[0]))
        {
            throw new InvalidDataException("Choose a portable credential name without a reserved device name or trailing dot.");
        }

        var normalizedValue = string.IsNullOrWhiteSpace(rawValue) ? null : rawValue.Trim();
        var candidate = trimmedName;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                var created = await _api.CreateSecretAsync(candidate, normalizedValue);
                return new LocalSecretResult(created.Reference, created.Value);
            }
            catch (CoreApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict && allowRenameOnCollision && attempt < 3)
            {
                candidate = BuildCollisionSecretName(trimmedName);
            }
        }
        throw new InvalidOperationException("Failed to create a unique secret name after multiple conflicts.");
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

        var created = await CreateManagedSecretAsync(candidate, secret, allowRenameOnCollision: true);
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

    public async Task CommitRecordModalAsync(string section, JsonObject modalRecord, ConfigurationRecordRow? existingRow, string rawSecret, bool generateRandom, bool saveNow = true)
    {
        RequireForm();
        if (section is "database" or "binding" or "rendering" or "password_reset") throw new InvalidOperationException("This section does not contain a record collection.");
        var key = section == "commands" ? "name" : "id";
        var recordId = modalRecord[key]?.ToString()?.Trim() ?? "";
        if (recordId.Length == 0) throw new InvalidDataException("Record ID cannot be empty.");
        modalRecord[key] = recordId;

        var candidate = (JsonObject)modalRecord.DeepClone();
        await ResolveInlineSecretAsync(section, candidate, rawSecret, generateRandom);

        var existingKey = existingRow?.Data[key]?.ToString();
        var prevDraft = (JsonObject)_draft!.DeepClone();
        var prevKey = LastCommittedRecordKey;
        var saved = false;
        try
        {
            var array = _draft![section]!.AsArray();
            if (existingRow is null)
            {
                array.Add((JsonNode)candidate);
            }
            else
            {
                var idx = FindRecordIndex(array, existingRow.Data, key, existingKey);
                if (idx >= 0) array[idx] = candidate;
                else throw new InvalidOperationException("The edited record no longer exists in this draft.");
            }
            LastCommittedRecordKey = recordId;
            SynchronizeSource();
            var preferredKey = section == SelectedSection ? recordId : null;
            if (saveNow)
            {
                saved = await SaveCoreAsync(preferredKey);
            }
            else
            {
                if (section == SelectedSection) RefreshRecords(preferredKey);
                RaiseDraftAndEditorChanged();
                SetStatus("Changes staged in draft. Save changed sections to persist.");
            }
        }
        catch
        {
            _draft = prevDraft;
            LastCommittedRecordKey = prevKey;
            SynchronizeSource();
            RefreshRecords();
            RaiseDraftAndEditorChanged();
            throw;
        }
        if (saved) RaiseConfigurationSaved();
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
        SetStatus(DatabaseProbeStatus);
    });

    public Task SaveSmtpSecretAsync() => RunAsync(async () =>
    {
        RequireForm();
        var raw = SmtpSecretInput.Trim();
        if (string.IsNullOrEmpty(raw))
            throw new InvalidDataException("Enter the SMTP authorization code or password first (at least 8 characters).");
        var created = await CreateManagedSecretAsync("password_reset.smtp", raw, allowRenameOnCollision: true);
        var pr = _draft!["password_reset"] as JsonObject ?? new JsonObject();
        _draft["password_reset"] = pr;
        WritePath(pr, "smtp.password", JsonValue.Create(created.Reference));
        SmtpSecretInput = "";
        CreatedSecret = created.Reference;
        CreatedSecretValue = "";
        SynchronizeSource();
        RaiseDraftAndEditorChanged();
        SmtpProbeStatus = LocalizationService.Current.IsChinese
            ? $"SMTP 凭据已创建并填入引用 {created.Reference}。保存配置后生效。"
            : $"SMTP secret created as {created.Reference}. Save configuration to persist.";
        SetStatus(SmtpProbeStatus);
    });

    public Task TestSmtpAsync() => RunAsync(async () =>
    {
        RequireForm();
        if (!_api.IsAuthenticated)
            throw new InvalidOperationException("Connect to Core before testing SMTP.");

        var pr = _draft?["password_reset"] as JsonObject;
        var smtp = pr?["smtp"] as JsonObject;
        var host = (smtp?["host"]?.ToString() ?? "").Trim();
        if (string.IsNullOrEmpty(host))
            throw new InvalidDataException("Enter the SMTP server host first.");
        var port = int.TryParse(smtp?["port"]?.ToString(), out var parsedPort) && parsedPort > 0 ? parsedPort : 465;
        var security = (smtp?["security"]?.ToString() ?? "ssl").Trim();
        var username = (smtp?["username"]?.ToString() ?? "").Trim();
        var passwordRef = (smtp?["password"]?.ToString() ?? "").Trim();
        var fromAddress = (smtp?["from_address"]?.ToString() ?? "").Trim();
        var fromName = (smtp?["from_name"]?.ToString() ?? "").Trim();
        var recipientDomain = (smtp?["recipient_domain"]?.ToString() ?? "qq.com").Trim();
        var allowInsecure = bool.TryParse(smtp?["allow_insecure_remote"]?.ToString(), out var allow) && allow;
        var inlinePassword = SmtpSecretInput.Trim();
        var testRecipient = SmtpTestRecipient.Trim();

        var request = new PasswordResetTestSmtpRequest
        {
            Host = host,
            Port = port,
            Security = string.IsNullOrEmpty(security) ? "ssl" : security,
            Username = username,
            Password = string.IsNullOrEmpty(inlinePassword) ? null : inlinePassword,
            PasswordRef = string.IsNullOrEmpty(inlinePassword) && !string.IsNullOrEmpty(passwordRef) ? passwordRef : null,
            FromAddress = fromAddress,
            FromName = fromName,
            RecipientDomain = recipientDomain,
            AllowInsecureRemote = allowInsecure,
            TestRecipient = string.IsNullOrEmpty(testRecipient) ? null : testRecipient
        };

        var result = await _api.TestPasswordResetSmtpAsync(request);
        if (!result.Ok)
            throw new InvalidDataException("Core reported that the SMTP test did not succeed.");

        var zh = LocalizationService.Current.IsChinese;
        SmtpProbeStatus = string.IsNullOrEmpty(testRecipient)
            ? (zh ? $"SMTP 连接与登录验证成功 ({host}:{port})。" : $"SMTP connection and login verified ({host}:{port}).")
            : (zh ? $"SMTP 测试邮件已发送至 {testRecipient}。" : $"SMTP test email sent to {testRecipient}.");
        SetStatus(SmtpProbeStatus);
    });

    public Task<bool> SaveDatabaseSecretAsync(string secretName, string rawValue) => RunAsync(async () =>
    {
        RequireForm();
        var raw = rawValue.Trim();
        if (string.IsNullOrEmpty(raw))
            throw new InvalidDataException("Enter the database DSN value first (at least 8 characters).");
        var targetName = string.IsNullOrWhiteSpace(secretName) ? "database.dsn" : secretName.Trim();
        var created = await CreateManagedSecretAsync(targetName, raw, allowRenameOnCollision: false);
        var db = _draft!["database"] as JsonObject ?? new JsonObject();
        _draft["database"] = db;
        WritePath(db, "dsn", JsonValue.Create(created.Reference));
        CreatedSecret = created.Reference;
        CreatedSecretValue = "";
        SynchronizeSource();
        RaiseDraftAndEditorChanged();
        SetStatus("Credential reference filled into the current record. Save configuration to persist.");
    });

    public Task CreateSecretAsync(string value) => RunAsync(async () =>
    {
        var created = await CreateManagedSecretAsync(SecretName, value, allowRenameOnCollision: false);
        CreatedSecret = created.Reference;
        CreatedSecretValue = created.Value;
        SetStatus(_api.IsAuthenticated
            ? "Credential created by Core. Copy it if required, then clear it from this view."
            : "Credential created directly in secrets/. Copy its reference to the connection form; the value is hidden by default.");
    });

    public void ClearSecret() { CreatedSecret = ""; CreatedSecretValue = ""; }

    public void FillCreatedSecret()
    {
        try
        {
            RequireForm();
            if (!SupportsSecrets || CurrentRecord is null || string.IsNullOrEmpty(CreatedSecret)) return;
            var targetField = SelectedSection switch
            {
                "database" => "dsn",
                "password_reset" => "smtp.password",
                _ => "token"
            };
            WritePath(CurrentRecord, targetField, JsonValue.Create(CreatedSecret));
            SelectedRecord?.RefreshLabel();
            SynchronizeSource();
            RaiseDraftAndEditorChanged();
            SetStatus("Credential reference filled into the current record. Save configuration to persist.");
        }
        catch (Exception ex) { ReportError(ex.Message); }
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
