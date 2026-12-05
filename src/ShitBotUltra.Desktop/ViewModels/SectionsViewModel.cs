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
        new("nodes", "Game servers"), new("connections", "Bot adapters"),
        new("routes", "Message routes"), new("commands", "Conversation commands"),
        new("tasks", "Task configuration"), new("binding", "Binding rules"),
        new("rendering", "Rendering settings")
    ];
    private static readonly string[] Names = ["connections", "nodes", "routes", "commands", "tasks", "binding", "rendering"];
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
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
