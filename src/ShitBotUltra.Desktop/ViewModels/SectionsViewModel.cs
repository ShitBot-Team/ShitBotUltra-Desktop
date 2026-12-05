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
    [ObservableProperty] private string createdSecret = "";
    [ObservableProperty] private string createdSecretValue = "";
    [ObservableProperty] private string conversationStatus = "Receive a message in the target conversation, then refresh discovery.";
    [ObservableProperty] private string statusMessage = "Connect to Core to load configuration.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    public ObservableCollection<ConfigurationRecordRow> Records { get; } = [];
    public ObservableCollection<ObservedConversationChoice> Conversations { get; } = [];
    public bool CanEdit => !IsBusy;
    public bool HasDocument => _draft is not null;
    public bool IsCollection => SelectedSection is not ("binding" or "rendering");
    public bool HasAdvancedDraft => _draft is not null && SectionsText != _draftText;
    public bool IsDirty => _baseline is not null && (HasAdvancedDraft || !JsonNode.DeepEquals(_draft, _baseline));
    public bool IsCurrentSession => _session == _api.ConnectionVersion && _api.IsAuthenticated;
    public JsonObject? CurrentRecord => IsCollection ? SelectedRecord?.Data : _draft?[SelectedSection] as JsonObject;
    public event Action? EditorChanged;

    public SectionsViewModel(CoreApiClient api) => _api = api;

    partial void OnSelectedSectionChanged(string value)
    {
        RefreshRecords();
        OnPropertyChanged(nameof(IsCollection));
        EditorChanged?.Invoke();
    }
    partial void OnSelectedRecordChanged(ConfigurationRecordRow? value) => EditorChanged?.Invoke();
    partial void OnSectionsTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasAdvancedDraft));
        OnPropertyChanged(nameof(IsDirty));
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

    private void Receive(JsonElement result)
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
        RefreshRecords();
        OnPropertyChanged(nameof(HasDocument));
        EditorChanged?.Invoke();
    }

    private void RefreshRecords()
    {
        Records.Clear();
        SelectedRecord = null;
        if (_draft?[SelectedSection] is JsonArray items)
        {
            var key = SelectedSection == "commands" ? "name" : "id";
            foreach (var item in items.OfType<JsonObject>())
                Records.Add(new ConfigurationRecordRow(item, _persisted.GetValueOrDefault(SelectedSection)?.Contains(item[key]?.ToString() ?? "") == true, key));
            SelectedRecord = Records.FirstOrDefault();
        }
    }

    private void SynchronizeSource()
    {
        _draftText = _draft?.ToJsonString(Pretty) ?? "";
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
        EditorChanged?.Invoke();
    }

    public Task SaveAsync() => RunAsync(async () =>
    {
        RequireCurrent();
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
        Receive(result);
        StatusMessage = result.TryGetProperty("restart_required", out var flag) && flag.ValueKind == JsonValueKind.True
            ? "Configuration saved. Restart Core to activate these changes." : "Configuration saved.";
    });

    public void AddRecord()
    {
        try
        {
            RequireForm();
            if (!IsCollection) return;
            var data = CreateRecord(SelectedSection);
            _draft![SelectedSection]!.AsArray().Add(data);
            var row = new ConfigurationRecordRow(data, false, SelectedSection == "commands" ? "name" : "id");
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
                Conversations.Add(new ObservedConversationChoice(connection + " · " + conversation["kind"] + " · " + conversation["id"], connection, conversation));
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
            var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == choice.ConnectionId)
                ?? throw new InvalidOperationException("The discovered connection is not present in this configuration draft.");
            if (connection["type"]?.ToString() == "qq.official" && choice.Conversation["scope"]?.ToString() != connection["account_id"]?.ToString())
                throw new InvalidOperationException("The discovered conversation belongs to a different application scope.");
            CurrentRecord["connection_id"] = choice.ConnectionId;
            CurrentRecord["conversation"] = choice.Conversation.DeepClone();
            if (connection["type"]?.ToString() == "qq.official") CurrentRecord["unbind_on_leave"] = false;
            SynchronizeSource(); EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    public string FieldValue(ConfigurationField field) => ReadPath(CurrentRecord, field.Path)?.ToString() ?? field.DefaultValue;
    public bool FieldChecked(ConfigurationField field) => bool.TryParse(FieldValue(field), out var value) && value;
    public string[] FieldList(ConfigurationField field) => ReadPath(CurrentRecord, field.Path) is JsonArray array
        ? array.Select(item => item?.ToString() ?? "").ToArray() : [];

    public void SetField(ConfigurationField field, object value)
    {
        try
        {
            RequireForm();
            if (field.ReadOnly) return;
            var record = CurrentRecord ?? throw new InvalidOperationException("Select a record first.");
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
            if (SelectedSection == "connections" && field.Path == "type")
            {
                record["endpoint"] = value as string == "qq.official" ? "" : "ws://127.0.0.1:3001";
                record["options"] = value as string == "qq.official" ? new JsonObject { ["sandbox"] = false, ["intents"] = 33554432, ["shard"] = new JsonArray(0, 1) } : new JsonObject();
                record["account_id"] = "";
            }
            if (SelectedSection == "routes" && field.Path == "connection_id")
            {
                var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == value as string);
                record["conversation"] = NewConversation(connection);
                if (connection?["type"]?.ToString() == "qq.official")
                { record["unbind_on_leave"] = false; record["to_bot"] = false; record["notifications"] = false; }
            }
            if (SelectedSection == "routes" && field.Path == "conversation.platform")
            {
                var conversation = record["conversation"]!.AsObject();
                conversation["kind"] = value as string == "qq.channel" ? "channel" : "group";
                conversation["id"] = "";
            }
            if (SelectedSection == "routes" && field.Path == "conversation.kind")
                record["conversation"]!["id"] = "";
            if (SelectedSection == "tasks" && field.Path == "schedule.kind")
            {
                var schedule = record["schedule"]!.AsObject();
                if (value as string == "daily") { schedule.Remove("every_seconds"); schedule["at"] = "07:00"; schedule["timezone"] = "Asia/Shanghai"; }
                else { schedule.Remove("at"); schedule.Remove("timezone"); schedule["every_seconds"] = 300; }
            }
            if (SelectedSection == "tasks" && field.Path == "action.kind")
            {
                var action = record["action"]!.AsObject();
                action.Remove("node_id"); action.Remove("route_id");
                if (value as string == "bot.message") action["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "";
                else action["node_id"] = Items("nodes").FirstOrDefault(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == value as string))?["id"]?.ToString() ?? "";
            }
            SelectedRecord?.RefreshLabel();
            SynchronizeSource();
            if (field.Path is "type" or "connection_id" or "conversation.platform" or "conversation.kind" or "node_ids" or "schedule.kind" or "action.kind") EditorChanged?.Invoke();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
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

    private JsonObject CreateRecord(string section)
    {
        var firstNode = Items("nodes").FirstOrDefault();
        var firstConnection = Items("connections").FirstOrDefault();
        return section switch
        {
            "nodes" => new JsonObject
            {
                ["id"] = "", ["network_id"] = firstNode?["network_id"]?.ToString() ?? "main", ["server_id"] = "survival",
                ["token"] = "", ["identity_mode"] = firstNode?["identity_mode"]?.ToString() ?? "online",
                ["session_authority"] = !Items("nodes").Any(item => item["network_id"]?.ToString() == (firstNode?["network_id"]?.ToString() ?? "main") && item["session_authority"]?.ToString() == "true"),
                ["login_gate"] = true, ["actions"] = new JsonArray("chat.send", "inventory.read", "tps.read")
            },
            "connections" => new JsonObject { ["id"] = "", ["type"] = "onebot.v11", ["enabled"] = false, ["endpoint"] = "ws://127.0.0.1:3001", ["account_id"] = "", ["token"] = "", ["allow_insecure_remote"] = false, ["options"] = new JsonObject() },
            "routes" => NewRoute(firstConnection, firstNode),
            "commands" => new JsonObject { ["name"] = "", ["node_id"] = "", ["template"] = "", ["arguments"] = new JsonArray(), ["roles"] = new JsonArray("moderator"), ["require_binding"] = true, ["cooldown_seconds"] = 10 },
            "tasks" => new JsonObject { ["id"] = "", ["name"] = "", ["enabled"] = false, ["schedule"] = new JsonObject { ["kind"] = "interval", ["every_seconds"] = 300 }, ["action"] = new JsonObject { ["kind"] = "bot.message", ["route_id"] = Items("routes").FirstOrDefault()?["id"]?.ToString() ?? "", ["text"] = "" } },
            _ => throw new InvalidOperationException("This section does not contain a record collection.")
        };
    }
    private static JsonObject NewConversation(JsonObject? connection) => new()
    {
        ["platform"] = connection?["type"]?.ToString() == "qq.official" ? "qq.official" : "qq.numeric",
        ["scope"] = connection?["type"]?.ToString() == "qq.official" ? connection["account_id"]?.ToString() ?? "" : "global",
        ["kind"] = "group", ["id"] = ""
    };
    private static JsonObject NewRoute(JsonObject? connection, JsonObject? node)
    {
        var official = connection?["type"]?.ToString() == "qq.official";
        return new JsonObject
        {
            ["id"] = "", ["connection_id"] = connection?["id"]?.ToString() ?? "", ["conversation"] = NewConversation(connection),
            ["node_ids"] = node is null ? new JsonArray() : new JsonArray(node["id"]?.ToString()),
            ["to_game"] = true, ["to_bot"] = !official, ["commands"] = true, ["notifications"] = !official,
            ["unbind_on_leave"] = false, ["bot_prefix"] = "", ["game_prefix"] = ""
        };
    }

    public IReadOnlyList<ConfigurationField> GetFields()
    {
        var record = CurrentRecord;
        if (record is null) return [];
        var persisted = SelectedRecord?.Persisted == true;
        var id = new ConfigurationField(SelectedSection == "commands" ? "name" : "id", "Record ID", ReadOnly: persisted,
            Hint: "Saved IDs stay stable. Use the advanced editor to rename related references together.");
        switch (SelectedSection)
        {
            case "nodes":
                return [id, T("network_id", "Game network ID"), T("server_id", "Server ID"),
                    T("token", "Node credential reference", "Use file:NAME or env:NAME; create the credential below."),
                    C("identity_mode", "Player identity mode", ["online", "forwarded", "offline"]),
                    B("session_authority", "Own online player sessions", "Exactly one node in each identity network must own sessions."),
                    B("login_gate", "Check bindings at login"),
                    new("actions", "Allowed game actions", ConfigurationFieldKind.Choices, Choices: NamedChoices(GameActions))];
            case "connections":
                var official = record["type"]?.ToString() == "qq.official";
                var fields = new List<ConfigurationField>
                {
                    id, C("type", "Adapter protocol", ["onebot.v11", "qq.official"], persisted),
                    B("enabled", "Enable this connection"),
                    new("account_id", official ? "Official application AppID" : "Bot account ID", ReadOnly: persisted && official),
                    T("token", official ? "AppSecret credential reference" : "Access Token credential reference", "Use file:NAME or env:NAME; never put a secret into options."),
                    T("endpoint", official ? "API origin (optional)" : "Forward WebSocket URL", official
                        ? "Leave empty to select the official production or sandbox API." : "Use ws for loopback or wss for remote connections.")
                };
                if (official)
                    fields.AddRange([
                        B("options.sandbox", "Use official sandbox"),
                        new("options.intents", "Event subscriptions", ConfigurationFieldKind.Flags,
                            "Select only the event permissions granted to this application. Additional authorized bits can be entered in the advanced bitmask.", "33554432",
                            Choices: [new("33554432", "QQ groups and C2C messages"), new("1073741824", "Channel mentions"), new("4096", "Channel private messages")]),
                        I("options.shard.0", "Shard index", "0"), I("options.shard.1", "Shard count", "1")
                    ]);
                else fields.Add(B("allow_insecure_remote", "Allow a remote unencrypted connection"));
                return fields;
            case "routes":
                var connection = Items("connections").FirstOrDefault(item => item["id"]?.ToString() == record["connection_id"]?.ToString());
                var officialRoute = connection?["type"]?.ToString() == "qq.official";
                var onebotRoute = connection?["type"]?.ToString() == "onebot.v11";
                var platform = record["conversation"]?["platform"]?.ToString() ?? "";
                var selectedNodes = record["node_ids"] is JsonArray selected ? selected.Select(item => item?.ToString()).ToArray() : [];
                var routeNetwork = Items("nodes").FirstOrDefault(item => selectedNodes.Contains(item["id"]?.ToString()))?["network_id"]?.ToString();
                var routeNodes = Items("nodes").Where(item => routeNetwork is null || item["network_id"]?.ToString() == routeNetwork)
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", item["id"] + " · " + item["network_id"])).ToArray();
                return [id, new("connection_id", "Bot connection", ConfigurationFieldKind.Choice, Choices: RecordChoices("connections", "id")),
                    officialRoute ? C("conversation.platform", "Identity platform", ["qq.official", "qq.channel"])
                        : new("conversation.platform", "Identity platform", ReadOnly: onebotRoute),
                    new("conversation.scope", "Application / identity scope", ReadOnly: officialRoute || onebotRoute,
                        Hint: "Official scope is AppID. OneBot uses global. These identities are not interchangeable."),
                    C("conversation.kind", "Conversation type", platform == "qq.channel" ? ["channel", "private"] : officialRoute || onebotRoute ? ["group", "private"] : ["group", "private", "channel", "thread"]),
                    T("conversation.id", "Conversation ID", "Use the complete discovered address. An official group OpenID is not a numeric QQ group number."),
                    new("node_ids", "Target nodes", ConfigurationFieldKind.Choices, "Choose nodes in one identity network. Clear the selection to switch networks.", Choices: routeNodes),
                    B("to_game", "Forward bot messages to game"), B("to_bot", "Forward game messages to bot"),
                    B("commands", "Allow conversation commands"), B("notifications", "Send game notifications"),
                    new("unbind_on_leave", "Unbind on member departure", ConfigurationFieldKind.Boolean,
                        "Official QQ has no supported per-conversation member departure signal.", ReadOnly: officialRoute && record["unbind_on_leave"]?.ToString() != "true"),
                    T("bot_prefix", "Bot to game prefix"), T("game_prefix", "Game to bot prefix")];
            case "commands":
                return [id, new("node_id", "Target node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                    .Where(item => item["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == "command.execute"))
                    .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", item["id"]?.ToString() ?? "")).ToArray()),
                    T("template", "Game command template", "Use {0}, {1} for validated arguments and {player} only when binding is required. Do not add a leading slash."),
                    new("arguments", "Argument patterns (one per line)", ConfigurationFieldKind.StringList, "Core validates each argument using Go regular expressions."),
                    new("roles", "Allowed roles", ConfigurationFieldKind.Choices, "Built-in adapters normalize administrators to moderator. No selected role means all users.", Choices: NamedChoices(["owner", "moderator", "member"])),
                    B("require_binding", "Require exactly one bound player"), I("cooldown_seconds", "Cooldown (seconds)", "10")];
            case "tasks":
                var daily = record["schedule"]?["kind"]?.ToString() == "daily";
                var botMessage = record["action"]?["kind"]?.ToString() == "bot.message";
                var taskFields = new List<ConfigurationField> { id, T("name", "Task name"), B("enabled", "Enable this task"),
                    C("schedule.kind", "Schedule", ["interval", "daily"]) };
                if (daily) taskFields.AddRange([T("schedule.at", "Daily time (HH:MM)"), T("schedule.timezone", "IANA timezone", "For example Asia/Shanghai or Etc/UTC; do not use Local.")]);
                else taskFields.Add(I("schedule.every_seconds", "Interval (seconds)", "300", "60 to 604800 seconds. Missed occurrences are not replayed."));
                taskFields.Add(C("action.kind", "Task action", ["bot.message", "chat.send", "command.execute"]));
                taskFields.Add(botMessage
                    ? new("action.route_id", "Target message route", ConfigurationFieldKind.Choice, Choices: RecordChoices("routes", "id"))
                    : new("action.node_id", "Target game node", ConfigurationFieldKind.Choice, Choices: Items("nodes")
                        .Where(item => item["actions"] is JsonArray actions && actions.Any(action => action?.ToString() == record["action"]?["kind"]?.ToString()))
                        .Select(item => new ConfigurationChoice(item["id"]?.ToString() ?? "", item["id"]?.ToString() ?? "")).ToArray()));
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

    private IReadOnlyList<ConfigurationChoice> RecordChoices(string section, string key) => Items(section)
        .Select(item => new ConfigurationChoice(item[key]?.ToString() ?? "", item[key]?.ToString() ?? "")).ToArray();
    private static ConfigurationChoice[] NamedChoices(string[] values) => values.Select(value => new ConfigurationChoice(value, value)).ToArray();
    private static ConfigurationField T(string path, string label, string hint = "") => new(path, label, Hint: hint);
    private static ConfigurationField I(string path, string label, string defaultValue, string hint = "") => new(path, label, ConfigurationFieldKind.Integer, hint, defaultValue);
    private static ConfigurationField B(string path, string label, string hint = "") => new(path, label, ConfigurationFieldKind.Boolean, hint);
    private static ConfigurationField C(string path, string label, string[] choices, bool readOnly = false) => new(path, label, ConfigurationFieldKind.Choice, ReadOnly: readOnly, Choices: NamedChoices(choices));
}
