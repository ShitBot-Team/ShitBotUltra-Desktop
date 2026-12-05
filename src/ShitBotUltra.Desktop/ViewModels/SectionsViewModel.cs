using System.Collections.ObjectModel;
using System.Globalization;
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
        new("nodes", "Game servers"), new("connections", "Bot adapters"),
        new("routes", "Message routes"), new("commands", "Conversation commands"),
        new("tasks", "Task configuration"), new("binding", "Binding rules"),
        new("rendering", "Rendering settings")
    ];
    private static readonly string[] Names = ["connections", "nodes", "routes", "commands", "tasks", "binding", "rendering"];
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    private static readonly string[] GameActions = ["chat.send", "player.kick", "command.execute", "inventory.read", "tps.read", "permission.check", "placeholder.resolve"];
    private readonly CoreApiClient _api;
    private long _session = -1;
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
    [ObservableProperty] private string statusMessage = "Connect to Core to load configuration.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;
    public ObservableCollection<ConfigurationRecordRow> Records { get; } = [];
    public ObservableCollection<ObservedConversationChoice> Conversations { get; } = [];
    public bool CanEdit => !IsBusy;
    public bool HasDocument => _draft is not null;
    public bool IsCollection => SelectedSection is not ("binding" or "rendering");
    public bool IsSingleObject => HasDocument && !IsCollection;
    public bool HasSelectedRecord => SelectedRecord is not null;
    public bool SupportsSecrets => SelectedSection is "nodes" or "connections";
    public bool CanFillCreatedSecret => SupportsSecrets && CurrentRecord is not null && !string.IsNullOrEmpty(CreatedSecret) && !HasAdvancedDraft;
    public bool HasAdvancedDraft => _draft is not null && DisplayFormatters.NormalizeLineEndings(SectionsText) != _draftText;
    public bool IsDirty => _baseline is not null && (HasAdvancedDraft || !JsonNode.DeepEquals(_draft, _baseline));
    public bool IsCurrentSession => _session == _api.ConnectionVersion && _api.IsAuthenticated;
    public JsonObject? CurrentRecord => IsCollection ? SelectedRecord?.Data : _draft?[SelectedSection] as JsonObject;
    public event Action? EditorChanged;

    public SectionsViewModel(CoreApiClient api) => _api = api;

    partial void OnSelectedSectionChanged(string value)
    {
        RefreshRecords();
        OnPropertyChanged(nameof(IsCollection));
        OnPropertyChanged(nameof(IsSingleObject));
        OnPropertyChanged(nameof(SupportsSecrets));
        OnPropertyChanged(nameof(CanFillCreatedSecret));
        EditorChanged?.Invoke();
    }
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
        if (!_api.IsAuthenticated) { StatusMessage = "Connect to Core to load configuration."; return; }
        if (IsDirty && !discardDraft)
            throw new InvalidOperationException("An unsaved draft is open. Save it or explicitly discard it before reloading.");
        var session = _api.ConnectionVersion;
        var result = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/config/sections", session)
            ?? throw new InvalidDataException("Core returned no configuration sections.");
        _session = session;
        Receive(result);
        StatusMessage = "Configuration loaded. Edit forms and save once; changed sections share one revision.";
        await LoadConversationsCoreAsync();
    });

    private void Receive(JsonElement result, string? preferredKey = null)
    {
        _revision = result.GetProperty("revision").GetString() ?? "";
        var config = JsonNode.Parse(result.GetProperty("config").GetRawText())?.AsObject()
            ?? throw new InvalidDataException("Core returned invalid configuration sections.");
        var sections = new JsonObject();
        foreach (var name in Names)
            sections[name] = config[name]?.DeepClone() ?? (name is "binding" or "rendering" ? (JsonNode)new JsonObject() : new JsonArray());
        ValidateShape(sections);
        _baseline = (JsonObject)sections.DeepClone();
        _draft = sections;
        _persisted.Clear();
        foreach (var name in Names.Where(n => n is not ("binding" or "rendering")))
            _persisted[name] = sections[name]!.AsArray().OfType<JsonObject>()
                .Select(item => item[name == "commands" ? "name" : "id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
        SynchronizeSource();
        RefreshRecords(preferredKey);
        OnPropertyChanged(nameof(HasDocument));
        OnPropertyChanged(nameof(IsSingleObject));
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
        _draftText = DisplayFormatters.NormalizeLineEndings(_draft?.ToJsonString(Pretty));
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
            var result = await _api.ManagementRequestAsync(HttpMethod.Patch, "api/v1/config/sections", _session, changes, _revision)
                ?? throw new InvalidDataException("Core returned no saved configuration.");
            Receive(result, preferredKey);
            StatusMessage = result.TryGetProperty("restart_required", out var flag) && flag.ValueKind == JsonValueKind.True
                ? "Configuration saved. Restart Core to activate these changes." : "Configuration saved.";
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
            _draft![SelectedSection]!.AsArray().Add(data);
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

    public static string ReadFieldValue(JsonObject? record, ConfigurationField field) => ReadPath(record, field.Path)?.ToString() ?? field.DefaultValue;
    public static bool ReadFieldChecked(JsonObject? record, ConfigurationField field) => bool.TryParse(ReadFieldValue(record, field), out var value) && value;
    public static string[] ReadFieldList(JsonObject? record, ConfigurationField field) => ReadPath(record, field.Path) is JsonArray array
        ? array.Select(item => item?.ToString() ?? "").ToArray() : [];

    public string FieldValue(ConfigurationField field) => ReadFieldValue(CurrentRecord, field);
    public bool FieldChecked(ConfigurationField field) => ReadFieldChecked(CurrentRecord, field);
    public string[] FieldList(ConfigurationField field) => ReadFieldList(CurrentRecord, field);

    public bool WriteFieldValue(string section, JsonObject record, ConfigurationField field, object value)
    {
        if (field.ReadOnly) return false;
        switch (value)
        {
            case bool boolean when boolean == ReadFieldChecked(record, field):
                return false;
            case string[] list when list.SequenceEqual(ReadFieldList(record, field), StringComparer.Ordinal):
                return false;
            case string text when DisplayFormatters.NormalizeLineEndings(text) == DisplayFormatters.NormalizeLineEndings(ReadFieldValue(record, field)):
                return false;
        }
        if (field.Kind == ConfigurationFieldKind.Flags && value is string flags
            && (!uint.TryParse(flags, NumberStyles.None, CultureInfo.InvariantCulture, out var mask) || mask == 0))
            throw new InvalidDataException("Select at least one event type; an explicit bitmask must be an unsigned 32-bit integer.");
        JsonNode? node = value switch
        {
            bool boolean => JsonValue.Create(boolean),
            string[] list => new JsonArray(list.Select(item => (JsonNode?)JsonValue.Create(item)).ToArray()),
            string text when field.Kind is ConfigurationFieldKind.Integer or ConfigurationFieldKind.Flags && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => JsonValue.Create(number),
            string text => JsonValue.Create(text),
            _ => throw new InvalidOperationException("Unsupported form value.")
        };
        WritePath(record, field.Path, node);
        if (section == "connections" && field.Path == "type")
        {
            var connType = value as string;
            record["endpoint"] = connType is "qq.official" or "discord" ? "" : "ws://127.0.0.1:3001";
            record["options"] = connType == "qq.official"
                ? new JsonObject { ["sandbox"] = false, ["intents"] = 33554432, ["shard"] = new JsonArray(0, 1) }
                : connType == "discord"
                    ? new JsonObject { ["intents"] = 37377, ["shard"] = new JsonArray(0, 1) }
                    : new JsonObject();
            record["account_id"] = "";
        }
        if (section == "routes" && field.Path == "connection_id")
        {
            var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == value as string);
            record["conversation"] = NewConversation(connection);
            if (connection?["type"]?.ToString() == "qq.official")
            { record["unbind_on_leave"] = false; record["to_bot"] = false; record["notifications"] = false; }
            else if (connection?["type"]?.ToString() == "discord")
            { record["unbind_on_leave"] = false; }
        }
        if (section == "routes" && field.Path == "conversation.platform")
        {
            var conversation = record["conversation"]!.AsObject();
            conversation["kind"] = value as string == "qq.channel" ? "channel" : "group";
            conversation["id"] = "";
        }
        if (section == "routes" && field.Path == "conversation.kind")
            record["conversation"]!["id"] = "";
        if (section == "tasks" && field.Path == "schedule.kind")
        {
            var schedule = record["schedule"]!.AsObject();
            if (value as string == "daily") { schedule.Remove("every_seconds"); schedule["at"] = "07:00"; schedule["timezone"] = "Asia/Shanghai"; }
            else { schedule.Remove("at"); schedule.Remove("timezone"); schedule["every_seconds"] = 300; }
        }
        if (section == "tasks" && field.Path == "action.kind")
        {
            var action = record["action"]!.AsObject();
            action.Remove("node_id"); action.Remove("route_id");
            if (value as string == "bot.message") action["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "";
            else action["node_id"] = Items("nodes").FirstOrDefault(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == value as string))?["id"]?.ToString() ?? "";
        }
        return field.Path is "type" or "connection_id" or "conversation.platform" or "conversation.kind" or "node_ids" or "schedule.kind" or "action.kind";
    }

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
        if (!generateRandom && (Encoding.UTF8.GetByteCount(secret) is < 32 or > 4096 || secret.IndexOfAny(['\r', '\n', '\0']) >= 0))
            throw new InvalidDataException("Credential content must contain 32-4096 UTF-8 bytes and no line breaks.");

        var rawId = (record["id"]?.ToString() ?? section).Trim();
        var baseName = Regex.Replace(rawId, "[^A-Za-z0-9_.-]", "-", RegexOptions.CultureInvariant).Trim('.');
        if (string.IsNullOrEmpty(baseName) || Regex.IsMatch(baseName.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            baseName = section + "-secret";
        var candidate = baseName[..Math.Min(56, baseName.Length)] + ".token";

        JsonElement? result;
        try
        {
            result = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/secrets", _session, new { name = candidate, value = secret });
        }
        catch (CoreApiException ex) when (ex.Code == "REVISION_CONFLICT" || ex.StatusCode == HttpStatusCode.Conflict)
        {
            var alt = $"{baseName[..Math.Min(40, baseName.Length)]}-{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}.token";
            result = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/secrets", _session, new { name = alt, value = secret });
        }

        if (result is null) throw new InvalidDataException("Core returned no credential.");
        var reference = result.Value.GetProperty("reference").GetString() ?? "";
        var value = result.Value.GetProperty("value").GetString() ?? "";
        record["token"] = reference;
        CreatedSecret = reference;
        CreatedSecretValue = value;
        return value;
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
        if (section is "binding" or "rendering") throw new InvalidOperationException("This section does not contain a record collection.");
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
                array.Add(candidate);
            }
            else
            {
                var idx = -1;
                for (var i = 0; i < array.Count; i++)
                {
                    if (ReferenceEquals(array[i], existingRow.Data)) { idx = i; break; }
                }
                if (idx >= 0) array[idx] = candidate;
                else array.Add(candidate);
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

    public Task CreateSecretAsync(string value) => RunAsync(async () =>
    {
        var name = SecretName;
        if (!Regex.IsMatch(name, "^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant) || name.EndsWith('.')
            || Regex.IsMatch(name.Split('.')[0], "^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidDataException("Choose a portable credential name without a reserved device name or trailing dot.");
        var secret = value.Trim();
        if (secret.Length > 0 && (Encoding.UTF8.GetByteCount(secret) is < 32 or > 4096 || secret.IndexOfAny(['\r', '\n', '\0']) >= 0))
            throw new InvalidDataException("Credential content must contain 32-4096 UTF-8 bytes and no line breaks.");
        var result = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/secrets", _api.ConnectionVersion,
            new { name, value = secret }) ?? throw new InvalidDataException("Core returned no credential.");
        CreatedSecret = result.GetProperty("reference").GetString() ?? "";
        CreatedSecretValue = result.GetProperty("value").GetString() ?? "";
        StatusMessage = "Credential created. Copy its reference to the connection form; the value is hidden by default.";
    });

    public void ClearSecret() { CreatedSecret = ""; CreatedSecretValue = ""; }

    public void FillCreatedSecret()
    {
        try
        {
            RequireForm();
            if (!SupportsSecrets || CurrentRecord is null || string.IsNullOrEmpty(CreatedSecret)) return;
            WritePath(CurrentRecord, "token", JsonValue.Create(CreatedSecret));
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
    private static void ValidateShape(JsonObject value)
    {
        if (value.Count != Names.Length || Names.Any(name => !value.ContainsKey(name)))
            throw new InvalidDataException("Keep the seven original section names; Core saves only the sections you change.");
        foreach (var name in Names)
        {
            if (name is "binding" or "rendering")
            { if (value[name] is not JsonObject) throw new InvalidDataException(name + " must be a JSON object."); }
            else if (value[name] is not JsonArray array || array.Any(item => item is not JsonObject))
                throw new InvalidDataException(name + " must be an array of objects.");
        }
    }
    private static JsonNode? ReadPath(JsonObject? record, string path)
    {
        JsonNode? node = record;
        foreach (var part in path.Split('.'))
        {
            node = node switch
            {
                JsonObject obj => obj[part],
                JsonArray array when int.TryParse(part, out var index) && index >= 0 && index < array.Count => array[index],
                _ => null
            };
            if (node is null) break;
        }
        return node;
    }
    private static void WritePath(JsonObject record, string path, JsonNode? value)
    {
        // Editing either shard component preserves the protocol's two-value pair.
        if (path.StartsWith("options.shard.", StringComparison.Ordinal))
        {
            if (record["options"] is not JsonObject) record["options"] = new JsonObject();
            if (record["options"]!["shard"] is null) record["options"]!["shard"] = new JsonArray(0, 1);
        }
        var parts = path.Split('.');
        JsonNode node = record;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var part = parts[i];
            if (node is JsonObject obj)
            {
                obj[part] ??= int.TryParse(parts[i + 1], out _) ? new JsonArray() : new JsonObject();
                node = obj[part]!;
            }
            else if (node is JsonArray array && int.TryParse(part, out var index))
            {
                while (array.Count <= index) array.Add(null);
                array[index] ??= int.TryParse(parts[i + 1], out _) ? new JsonArray() : new JsonObject();
                node = array[index]!;
            }
            else throw new InvalidDataException("The selected field has an incompatible JSON shape. Repair it in the advanced editor.");
        }
        if (node is JsonObject final) final[parts[^1]] = value;
        else if (node is JsonArray array && int.TryParse(parts[^1], out var index))
        { while (array.Count <= index) array.Add(null); array[index] = value; }
        else throw new InvalidDataException("The selected field has an incompatible JSON shape.");
    }

    private string NextId(string section, string prefix)
    {
        var key = section == "commands" ? "name" : "id";
        var existing = Items(section).Select(item => item[key]?.ToString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < 10000; index++)
        {
            var candidate = $"{prefix}-{index}";
            if (!existing.Contains(candidate)) return candidate;
        }
        return prefix;
    }

    private JsonObject CreateRecord(string section)
    {
        var firstNode = Items("nodes").FirstOrDefault();
        var firstConnection = Items("connections").FirstOrDefault();
        return section switch
        {
            "nodes" => new JsonObject
            {
                ["id"] = NextId("nodes", "node"), ["network_id"] = firstNode?["network_id"]?.ToString() ?? "main", ["server_id"] = "survival",
                ["token"] = "", ["identity_mode"] = firstNode?["identity_mode"]?.ToString() ?? "online",
                ["session_authority"] = !Items("nodes").Any(item => item["network_id"]?.ToString() == (firstNode?["network_id"]?.ToString() ?? "main") && item["session_authority"]?.ToString() == "true"),
                ["login_gate"] = true, ["actions"] = new JsonArray("chat.send", "inventory.read", "tps.read")
            },
            "connections" => new JsonObject { ["id"] = NextId("connections", "bot"), ["type"] = "onebot.v11", ["enabled"] = false, ["endpoint"] = "ws://127.0.0.1:3001", ["account_id"] = "", ["token"] = "", ["allow_insecure_remote"] = false, ["options"] = new JsonObject() },
            "routes" => NewRoute(firstConnection, firstNode),
            "commands" => new JsonObject { ["name"] = NextId("commands", "cmd"), ["node_id"] = firstNode?["id"]?.ToString() ?? "", ["template"] = "", ["arguments"] = new JsonArray(), ["roles"] = new JsonArray("moderator"), ["require_binding"] = true, ["cooldown_seconds"] = 10 },
            "tasks" => new JsonObject { ["id"] = NextId("tasks", "task"), ["name"] = LocalizationService.Current.Text("New task"), ["enabled"] = false, ["schedule"] = new JsonObject { ["kind"] = "interval", ["every_seconds"] = 300 }, ["action"] = new JsonObject { ["kind"] = "bot.message", ["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "", ["text"] = "" } },
            _ => throw new InvalidOperationException("This section does not contain a record collection.")
        };
    }
    private static JsonObject NewConversation(JsonObject? connection)
    {
        var type = connection?["type"]?.ToString();
        return type switch
        {
            "qq.official" => new JsonObject { ["platform"] = "qq.official", ["scope"] = connection?["account_id"]?.ToString() ?? "", ["kind"] = "group", ["id"] = "" },
            "discord" => new JsonObject { ["platform"] = "discord", ["scope"] = connection?["account_id"]?.ToString() ?? "", ["kind"] = "channel", ["id"] = "" },
            _ => new JsonObject { ["platform"] = "qq.numeric", ["scope"] = "global", ["kind"] = "group", ["id"] = "" }
        };
    }
    private JsonObject NewRoute(JsonObject? connection, JsonObject? node)
    {
        var official = connection?["type"]?.ToString() == "qq.official";
        return new JsonObject
        {
            ["id"] = NextId("routes", "route"), ["connection_id"] = connection?["id"]?.ToString() ?? "", ["conversation"] = NewConversation(connection),
            ["node_ids"] = node is null ? new JsonArray() : new JsonArray(node["id"]?.ToString()),
            ["to_game"] = true, ["to_bot"] = !official, ["commands"] = true, ["notifications"] = !official,
            ["unbind_on_leave"] = false, ["bot_prefix"] = "", ["game_prefix"] = ""
        };
    }

    public IReadOnlyList<ConfigurationField> GetFields() =>
        GetFields(SelectedSection, CurrentRecord, SelectedRecord?.Persisted == true);

    public IReadOnlyList<ConfigurationField> GetFields(string section, JsonObject? record, bool persisted)
    {
        if (record is null) return [];
        var id = new ConfigurationField(section == "commands" ? "name" : "id", "Record ID", ReadOnly: persisted,
            Hint: "Saved IDs stay stable. Use the advanced editor to rename related references together.");
        switch (section)
        {
            case "nodes":
                return [id, T("network_id", "Game network ID", placeholder: "main"), T("server_id", "Server ID", placeholder: "survival"),
                    T("token", "Node credential reference", "Use file:NAME or env:NAME; create the credential below.", "file:node-survival.token"),
                    new("identity_mode", "Player identity mode", ConfigurationFieldKind.Choice, Choices: [
                        new("online", "Online verification"), new("forwarded", "Proxy forwarded"), new("offline", "Offline mode")]),
                    B("session_authority", "Own online player sessions", "Exactly one node in each identity network must own sessions."),
                    B("login_gate", "Check bindings at login"),
                    new("actions", "Allowed game actions", ConfigurationFieldKind.Choices, Choices: GameActions.Select(a => new ConfigurationChoice(a, DisplayFormatters.ActionLabel(a))).ToArray())];
            case "connections":
                var connType = record["type"]?.ToString() ?? "onebot.v11";
                var official = connType == "qq.official";
                var discord = connType == "discord";
                var remoteAPI = official || discord;
                var fields = new List<ConfigurationField>
                {
                    id, new("type", "Adapter protocol", ConfigurationFieldKind.Choice, ReadOnly: persisted, Choices: [
                        new("onebot.v11", "OneBot v11"), new("qq.official", "QQ Official Bot"), new("discord", "Discord Bot")]),
                    B("enabled", "Enable this connection"),
                    new("account_id", official ? "Official application AppID" : discord ? "Discord application / bot ID" : "Bot account ID",
                        ReadOnly: persisted && remoteAPI, Placeholder: official ? "AppID" : discord ? "Application ID" : "123456789"),
                    T("token", official ? "AppSecret credential reference" : discord ? "Bot Token credential reference" : "Access Token credential reference",
                        "Use file:NAME or env:NAME; never put a secret into options.", discord ? "file:discord.token" : "file:bot.token"),
                    T("endpoint", remoteAPI ? "API origin (optional)" : "Forward WebSocket URL",
                        official ? "Leave empty to select the official production or sandbox API."
                            : discord ? "Leave empty to use https://discord.com."
                            : "Use ws for loopback or wss for remote connections.",
                        official ? "https://api.bot.qq.com" : discord ? "https://discord.com" : "ws://127.0.0.1:3001")
                };
                if (official)
                    fields.AddRange([
                        B("options.sandbox", "Use official sandbox"),
                        new("options.intents", "Event subscriptions", ConfigurationFieldKind.Flags,
                            "Select only the event permissions granted to this application. Additional authorized bits can be entered in the advanced bitmask.", "33554432",
                            Choices: [new("33554432", "QQ groups and C2C messages"), new("1073741824", "Channel mentions"), new("4096", "Channel private messages")]),
                        I("options.shard.0", "Shard index", "0"), I("options.shard.1", "Shard count", "1")
                    ]);
                else if (discord)
                    fields.AddRange([
                        new("options.intents", "Gateway intents", ConfigurationFieldKind.Flags,
                            "Select the required Discord Gateway intents. Ensure Message Content Intent is enabled in the Discord Developer Portal.", "37377",
                            Choices: [new("1", "Guilds"), new("512", "Guild messages"), new("4096", "Direct messages"), new("32768", "Message content")]),
                        I("options.shard.0", "Shard index", "0"), I("options.shard.1", "Shard count", "1")
                    ]);
                else fields.Add(B("allow_insecure_remote", "Allow a remote unencrypted connection"));
                return fields;
            case "routes":
                var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == record["connection_id"]?.ToString());
                var officialRoute = connection?["type"]?.ToString() == "qq.official";
                var discordRoute = connection?["type"]?.ToString() == "discord";
                var onebotRoute = connection?["type"]?.ToString() == "onebot.v11";
                var platform = record["conversation"]?["platform"]?.ToString() ?? "";
                var selectedNodes = record["node_ids"] is JsonArray selected ? selected.Select(item => item?.ToString()).ToArray() : [];
                var routeNetwork = Items("nodes").FirstOrDefault(item => selectedNodes.Contains(item["id"]?.ToString()))?["network_id"]?.ToString();
                var routeNodes = Items("nodes").Where(item => routeNetwork is null || item["network_id"]?.ToString() == routeNetwork)
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray();
                var connectionChoices = Items("connections").Select(item => new ConfigurationChoice(
                    item["id"]?.ToString() ?? "",
                    $"{item["id"]} · {DisplayFormatters.ProtocolLabel(item["type"]?.ToString())}")).ToArray();
                var kindKeys = platform == "qq.channel" ? new[] { "channel", "private" }
                    : officialRoute || onebotRoute ? new[] { "group", "private" }
                    : discordRoute ? new[] { "channel", "thread", "private" }
                    : new[] { "group", "private", "channel", "thread" };
                return [id, new("connection_id", "Bot connection", ConfigurationFieldKind.Choice, Choices: connectionChoices),
                    officialRoute ? C("conversation.platform", "Identity platform", ["qq.official", "qq.channel"])
                        : new("conversation.platform", "Identity platform", ReadOnly: onebotRoute || discordRoute),
                    new("conversation.scope", "Application / identity scope", ReadOnly: officialRoute || onebotRoute || discordRoute,
                        Hint: "Official scope is AppID. Discord uses Bot/App ID. OneBot uses global. These identities are not interchangeable."),
                    new("conversation.kind", "Conversation type", ConfigurationFieldKind.Choice, Choices: kindKeys.Select(k => new ConfigurationChoice(k, DisplayFormatters.ConversationKindLabel(k))).ToArray()),
                    T("conversation.id", "Conversation ID", "Use the complete discovered address. An official group OpenID is not a numeric QQ group number."),
                    new("node_ids", "Target nodes", ConfigurationFieldKind.Choices, "Choose nodes in one identity network. Clear the selection to switch networks.", Choices: routeNodes),
                    B("to_game", "Forward bot messages to game"), B("to_bot", "Forward game messages to bot"),
                    B("commands", "Allow conversation commands"), B("notifications", "Send game notifications"),
                    new("unbind_on_leave", "Unbind on member departure", ConfigurationFieldKind.Boolean,
                        discordRoute ? "Discord routes do not support channel-scoped member departure signals." : "Official QQ has no supported per-conversation member departure signal.",
                        ReadOnly: (officialRoute || discordRoute) && record["unbind_on_leave"]?.ToString() != "true"),
                    T("bot_prefix", "Bot to game prefix", placeholder: "[QQ] "), T("game_prefix", "Game to bot prefix", placeholder: "[MC] ")];
            case "commands":
                return [id, new("node_id", "Target node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                    .Where(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == "command.execute"))
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray()),
                    T("template", "Game command template", "Use {0}, {1} for validated arguments and {player} only when binding is required. Do not add a leading slash.", "say {player}: {0}"),
                    new("arguments", "Argument patterns (one per line)", ConfigurationFieldKind.StringList, "Core validates each argument using Go regular expressions."),
                    new("roles", "Allowed roles", ConfigurationFieldKind.Choices, "Built-in adapters normalize administrators to moderator. No selected role means all users.",
                        Choices: [new("owner", "Group owner"), new("moderator", "Administrator"), new("member", "Member")]),
                    B("require_binding", "Require exactly one bound player"), I("cooldown_seconds", "Cooldown (seconds)", "10")];
            case "tasks":
                var daily = record["schedule"]?["kind"]?.ToString() == "daily";
                var botMessage = record["action"]?["kind"]?.ToString() == "bot.message";
                var taskFields = new List<ConfigurationField> { id, T("name", "Task name"), B("enabled", "Enable this task"),
                    new("schedule.kind", "Schedule", ConfigurationFieldKind.Choice, Choices: [new("interval", "Fixed interval"), new("daily", "Daily time")]) };
                if (daily) taskFields.AddRange([T("schedule.at", "Daily time (HH:MM)", placeholder: "20:00"), T("schedule.timezone", "IANA timezone", "For example Asia/Shanghai or Etc/UTC; do not use Local.", "Asia/Shanghai")]);
                else taskFields.Add(I("schedule.every_seconds", "Interval (seconds)", "300", "60 to 604800 seconds. Missed occurrences are not replayed."));
                taskFields.Add(new("action.kind", "Task action", ConfigurationFieldKind.Choice,
                    Choices: new[] { "bot.message", "chat.send", "command.execute" }.Select(a => new ConfigurationChoice(a, DisplayFormatters.ActionLabel(a))).ToArray()));
                taskFields.Add(botMessage
                    ? new("action.route_id", "Target message route", ConfigurationFieldKind.Choice,
                        Choices: Items("routes").Select(r => new ConfigurationChoice(r["id"]?.ToString() ?? "", $"{r["id"]} · {r["connection_id"]}")).ToArray())
                    : new("action.node_id", "Target game node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                        .Where(item => item["actions"] is JsonArray actions && actions.Any(action => action?.ToString() == record["action"]?["kind"]?.ToString()))
                        .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", $"{item["server_id"]} ({item["network_id"]}) · {item["id"]}")).ToArray()));
                taskFields.Add(T("action.text", "Message / game command", "Bot tasks are active sends and need platform permission. Game commands have no leading slash."));
                return taskFields;
            case "binding":
                return [B("enabled", "Enable bindings"), B("kick_on_unbind", "Kick player on unbind"),
                    I("code_ttl_seconds", "Code lifetime (seconds)", "300"), I("max_attempts", "Maximum attempts", "5"),
                    I("attempt_window_seconds", "Attempt window (seconds)", "600"), I("max_players_per_identity", "Maximum players per identity", "3")];
            case "rendering":
                return [T("browser_path", "Chromium executable path"), T("browser_version", "Exact browser product version", "Configure both browser path and exact CDP product version, or leave both empty."),
                    I("concurrency", "Concurrent renders", "2"), I("queue_size", "Render queue size", "8"), I("timeout_seconds", "Render timeout (seconds)", "30"),
                    T("online_template", "Online players template"), T("profile_template", "Player profile template"),
                    T("inventory_template", "Inventory template"), T("performance_template", "Performance template")];
            default: return [];
        }
    }

    private static ConfigurationChoice[] NamedChoices(string[] values) => values.Select(value => new ConfigurationChoice(value, value)).ToArray();
    private static ConfigurationField T(string path, string label, string hint = "", string placeholder = "") => new(path, label, Hint: hint, Placeholder: placeholder);
    private static ConfigurationField I(string path, string label, string defaultValue, string hint = "") => new(path, label, ConfigurationFieldKind.Integer, hint, defaultValue);
    private static ConfigurationField B(string path, string label, string hint = "") => new(path, label, ConfigurationFieldKind.Boolean, hint);
    private static ConfigurationField C(string path, string label, string[] choices, bool readOnly = false) => new(path, label, ConfigurationFieldKind.Choice, ReadOnly: readOnly, Choices: NamedChoices(choices));
}
