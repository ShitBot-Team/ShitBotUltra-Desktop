using System.Collections.ObjectModel;
using System.Text.Json;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public sealed record PluginRow(string Id, string State)
{
    public string StateLabel => State is "running" or "enabled"
        ? LocalizationService.Current.Text("Enabled")
        : LocalizationService.Current.Text(string.IsNullOrWhiteSpace(State) ? "Disabled" : State);
    public Visibility EnabledVisibility => State is "running" or "enabled" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DisabledVisibility => State is "running" or "enabled" ? Visibility.Collapsed : Visibility.Visible;
}

public sealed record PluginVersionOption(string Revision, string Label);

public partial class PluginsViewModel : ObservableObject
{
    private readonly CoreApiClient _api;
    private long _session = -1;
    private string _revision = string.Empty;
    private string _activeRevision = string.Empty;
    private string _savedDraft = string.Empty;
    private readonly Dictionary<string, JsonElement> _manifests = new(StringComparer.Ordinal);
    private JsonElement _networks;
    private bool _synchronizingGrants;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfigure))]
    [NotifyPropertyChangedFor(nameof(EnabledBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(DisabledBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(PluginStateText))]
    private bool pluginEnabled;
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    [ObservableProperty] private string selectedId = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPluginVisibility))]
    [NotifyPropertyChangedFor(nameof(PluginHeading))]
    private string currentId = string.Empty;
    [ObservableProperty] private string versionRevision = string.Empty;
    [ObservableProperty] private string metadata = string.Empty;
    [ObservableProperty] private string configuration = "{}";
    [ObservableProperty] private string grant = "{\"capabilities\":[],\"networks\":[],\"routes\":[],\"nodes\":[]}";
    [ObservableProperty] private string providerName = string.Empty;
    [ObservableProperty] private string providerRequest = "{}";
    [ObservableProperty] private string providerResult = string.Empty;
    [ObservableProperty] private string pluginOverview = string.Empty;
    [ObservableProperty] private string statusMessage = "Connect to Core and refresh the plugin list.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;

    public ObservableCollection<PluginRow> Plugins { get; } = [];
    public ObservableCollection<PluginVersionOption> Versions { get; } = [];
    public bool CanEdit => !IsBusy;
    public bool CanConfigure => !IsBusy && !PluginEnabled;
    public Visibility HasPluginVisibility => string.IsNullOrEmpty(CurrentId) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility OverviewVisibility => string.IsNullOrWhiteSpace(PluginOverview) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility EnabledBadgeVisibility => !string.IsNullOrEmpty(CurrentId) && PluginEnabled ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DisabledBadgeVisibility => !string.IsNullOrEmpty(CurrentId) && !PluginEnabled ? Visibility.Visible : Visibility.Collapsed;
    public string PluginStateText => PluginEnabled ? LocalizationService.Current.Text("Enabled") : LocalizationService.Current.Text("Disabled");
    public string PluginHeading
    {
        get
        {
            if (string.IsNullOrEmpty(CurrentId))
                return LocalizationService.Current.Text("Plugin details and permissions");
            if (_manifests.TryGetValue(VersionRevision, out var manifest))
            {
                var name = JsonText(manifest, "name");
                if (!string.IsNullOrEmpty(name)) return name;
            }
            return CurrentId;
        }
    }

    public ObservableCollection<GrantChoice> CapabilityChoices { get; } = [];
    public ObservableCollection<GrantChoice> NetworkChoices { get; } = [];
    public ObservableCollection<GrantChoice> NodeChoices { get; } = [];
    public ObservableCollection<GrantChoice> RouteChoices { get; } = [];
    public ObservableCollection<string> Providers { get; } = [];
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanConfigure));
    partial void OnPluginOverviewChanged(string value) => OnPropertyChanged(nameof(OverviewVisibility));
    partial void OnVersionRevisionChanged(string value)
    {
        OnPropertyChanged(nameof(PluginHeading));
        UpdateOverview();
        if (!_synchronizingGrants) ReadGrantChoices(true);
    }
    partial void OnGrantChanged(string value) { if (!_synchronizingGrants) ReadGrantChoices(false); }
    public bool IsDirty => !string.IsNullOrEmpty(CurrentId) && Draft() != _savedDraft;
    private string Draft() => JsonSerializer.Serialize(new[]
    {
        VersionRevision,
        DisplayFormatters.NormalizeLineEndings(Configuration),
        DisplayFormatters.NormalizeLineEndings(Grant)
    });

    public PluginsViewModel(CoreApiClient api)
    {
        _api = api;
        LocalizationService.Current.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(PluginHeading));
            OnPropertyChanged(nameof(PluginStateText));
            UpdateOverview();
            ReadGrantChoices(false);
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

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        await RefreshListAsync(session);
        StatusMessage = "Plugin list refreshed.";
    });

    private async Task RefreshListAsync(long session)
    {
        var value = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/plugins", session)
            ?? throw new InvalidDataException("Core returned no plugin list.");
        Plugins.Clear();
        foreach (var item in value.GetProperty("items").EnumerateArray())
            Plugins.Add(new PluginRow(item.GetProperty("id").GetString() ?? "", item.TryGetProperty("state", out var state) ? state.GetString() ?? "" : ""));
    }

    public Task OpenAsync() => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(SelectedId)) throw new InvalidOperationException("Select a plugin first.");
        var session = _api.ConnectionVersion;
        var value = await _api.ManagementRequestAsync(HttpMethod.Get, Path(SelectedId), session)
            ?? throw new InvalidDataException("Core returned no plugin details.");
        var networks = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/networks", session)
            ?? throw new InvalidDataException("Core returned no networks.");
        _networks = networks.GetProperty("items").Clone();
        _session = session;
        Apply(value);
        StatusMessage = "Plugin loaded. Review its declared capabilities before granting permissions.";
    });

    public Task ImportAsync(string file) => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        var value = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/plugins", session, uploadPath: file)
            ?? throw new InvalidDataException("Core returned no plugin details.");
        await RefreshListAsync(session);
        SelectedId = value.GetProperty("id").GetString() ?? "";
        StatusMessage = "Package imported. Select and load it to review permissions; import does not enable it.";
    }, isSaving: true);

    public Task EnableAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        if (PluginEnabled) throw new InvalidOperationException("Disable the plugin before changing its version, configuration or grants.");
        using var config = JsonDocument.Parse(Configuration);
        using var grants = JsonDocument.Parse(Grant);
        if (config.RootElement.ValueKind != JsonValueKind.Object || grants.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Configuration and grant must be JSON objects.");
        var body = new { version_revision = VersionRevision, grant = grants.RootElement.Clone(), configuration = config.RootElement.Clone() };
        var value = await _api.ManagementRequestAsync(HttpMethod.Post, Path(CurrentId) + "/enable", _session, body, _revision)
            ?? throw new InvalidDataException("Core returned no plugin details.");
        Apply(value);
        await RefreshListAsync(_session);
        StatusMessage = "Plugin enable request completed.";
    }, isSaving: true);

    public Task DisableAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        var value = await _api.ManagementRequestAsync(HttpMethod.Post, Path(CurrentId) + "/disable", _session, revision: _revision)
            ?? throw new InvalidDataException("Core returned no plugin details.");
        ApplyPreservingDraft(value);
        await RefreshListAsync(_session);
        StatusMessage = "Plugin disabled. Local configuration and grant drafts were preserved.";
    }, isSaving: true);

    public Task RemoveAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        await _api.ManagementRequestAsync(HttpMethod.Delete, Path(CurrentId), _session, revision: _revision);
        CurrentId = ""; _revision = ""; _activeRevision = ""; _savedDraft = ""; Metadata = ""; PluginOverview = "";
        PluginEnabled = false; VersionRevision = "";
        Versions.Clear(); _manifests.Clear(); Providers.Clear();
        FillChoices(CapabilityChoices, []); FillChoices(NetworkChoices, []);
        FillChoices(NodeChoices, []); FillChoices(RouteChoices, []);
        await RefreshListAsync(_session);
        StatusMessage = "Plugin package removed. Core retains plugin data according to its policy.";
    }, isSaving: true);

    public Task ProviderAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        if (!PluginEnabled || VersionRevision != _activeRevision || !Providers.Contains(ProviderName)) throw new InvalidOperationException("Choose a declared provider of the running plugin first.");
        using var request = JsonDocument.Parse(ProviderRequest);
        var value = await _api.ManagementRequestAsync(HttpMethod.Post,
            Path(CurrentId) + "/providers/" + CoreApiClient.ManagementSegment(ProviderName), _session,
            request.RootElement.Clone());
        ProviderResult = value is null ? "" : JsonSerializer.Serialize(value.Value, Pretty);
        StatusMessage = "Provider returned data.";
    });

    private void Apply(JsonElement value)
    {
        CurrentId = value.GetProperty("id").GetString() ?? "";
        _revision = value.GetProperty("revision").GetString() ?? "";
        PluginEnabled = value.GetProperty("enabled").GetBoolean();
        var active = value.GetProperty("active_revision").GetString() ?? "";
        _activeRevision = active;
        Versions.Clear(); _manifests.Clear();
        foreach (var item in value.GetProperty("versions").EnumerateArray())
        {
            var revision = item.GetProperty("revision").GetString() ?? "";
            var manifest = item.GetProperty("manifest").Clone();
            _manifests[revision] = manifest;
            Versions.Add(new PluginVersionOption(revision, FormatVersionLabel(item, manifest, revision, revision == active)));
        }
        VersionRevision = string.IsNullOrEmpty(active) ? Versions.FirstOrDefault()?.Revision ?? "" : active;
        Configuration = value.TryGetProperty("configuration", out var config) && config.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Serialize(config, Pretty) : "{}";
        Grant = value.TryGetProperty("grant", out var grantValue) && grantValue.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Serialize(grantValue, Pretty) : "{\"capabilities\":[],\"networks\":[],\"routes\":[],\"nodes\":[]}";
        Metadata = JsonSerializer.Serialize(value, Pretty);
        UpdateOverview(value);
        ReadGrantChoices(false);
        _savedDraft = Draft();
    }

    private void ApplyPreservingDraft(JsonElement value)
    {
        var version = VersionRevision; var config = Configuration; var grantValue = Grant;
        Apply(value);
        VersionRevision = version; Configuration = config; Grant = grantValue;
    }

    private void UpdateOverview(JsonElement? pluginValue = null)
    {
        if (string.IsNullOrEmpty(CurrentId))
        {
            PluginOverview = string.Empty;
            return;
        }

        var zh = LocalizationService.Current.IsChinese;
        var parts = new List<string>();
        if (_manifests.TryGetValue(VersionRevision, out var manifest))
        {
            var ver = JsonText(manifest, "version");
            var author = JsonText(manifest, "author");
            var license = JsonText(manifest, "license");
            if (!string.IsNullOrEmpty(ver)) parts.Add(zh ? $"版本 {ver}" : $"v{ver}");
            if (!string.IsNullOrEmpty(author)) parts.Add(zh ? $"作者: {author}" : $"Author: {author}");
            if (!string.IsNullOrEmpty(license)) parts.Add(license);
            if (manifest.TryGetProperty("commands", out var cmds) && cmds.ValueKind == JsonValueKind.Array && cmds.GetArrayLength() > 0)
                parts.Add(zh ? $"注册指令 {cmds.GetArrayLength()} 条" : $"{cmds.GetArrayLength()} commands");
            if (manifest.TryGetProperty("events", out var evs) && evs.ValueKind == JsonValueKind.Array && evs.GetArrayLength() > 0)
                parts.Add(zh ? $"订阅事件 {evs.GetArrayLength()} 类" : $"{evs.GetArrayLength()} event filters");
        }
        if (pluginValue is { } pv)
        {
            var lastError = JsonText(pv, "last_error");
            if (!string.IsNullOrEmpty(lastError)) parts.Add((zh ? "最近错误: " : "Last error: ") + lastError);
        }
        PluginOverview = string.Join(" · ", parts);
    }

    private static string FormatVersionLabel(JsonElement item, JsonElement manifest, string revision, bool isActive)
    {
        var zh = LocalizationService.Current.IsChinese;
        var ver = JsonText(manifest, "version");
        var imported = item.TryGetProperty("imported_at", out var ts) ? DisplayFormatters.FormatTimestamp(ts.GetString()) : "";
        var shortRev = revision[..Math.Min(8, revision.Length)];
        var primary = string.IsNullOrEmpty(ver) ? shortRev : $"v{ver}";
        var parts = new List<string> { primary };
        if (!string.IsNullOrEmpty(imported) && imported != "—") parts.Add(imported);
        if (isActive) parts.Add(zh ? "当前运行" : "Active");
        return string.Join(" · ", parts);
    }

    private static string JsonText(JsonElement obj, string prop)
        => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static HashSet<string> GrantIds(JsonElement grant, string key) => grant.TryGetProperty(key, out var values) && values.ValueKind == JsonValueKind.Array
        ? values.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? "").ToHashSet(StringComparer.Ordinal)
        : new HashSet<string>(StringComparer.Ordinal);

    private void FillChoices(ObservableCollection<GrantChoice> choices, IEnumerable<GrantChoice> values)
    {
        foreach (var choice in choices) choice.PropertyChanged -= OnChoiceChanged;
        choices.Clear();
        foreach (var choice in values) { choice.PropertyChanged += OnChoiceChanged; choices.Add(choice); }
    }
    private void ReadGrantChoices(bool restrictVersion)
    {
        if (_synchronizingGrants || !_manifests.TryGetValue(VersionRevision, out var manifest)) return;
        try
        {
            using var doc = JsonDocument.Parse(Grant);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            _synchronizingGrants = true;
            var granted = doc.RootElement;
            var caps = GrantIds(granted, "capabilities");
            var networks = GrantIds(granted, "networks");
            var nodes = GrantIds(granted, "nodes");
            var routes = GrantIds(granted, "routes");
            var declared = manifest.TryGetProperty("capabilities", out var declaration) && declaration.ValueKind == JsonValueKind.Array
                ? declaration.EnumerateArray().Select(item => item.GetString() ?? "").ToArray() : [];
            FillChoices(CapabilityChoices, declared.Select(id => new GrantChoice { Id = id, Label = DisplayFormatters.CapabilityLabel(id), Selected = caps.Contains(id) }));
            var networkValues = _networks.ValueKind == JsonValueKind.Array ? _networks.EnumerateArray().ToArray() : [];
            FillChoices(NetworkChoices, networkValues.Select(item =>
            {
                var id = item.GetProperty("id").GetString() ?? "";
                var mode = JsonText(item, "identity_mode");
                var label = string.IsNullOrEmpty(mode) ? id : $"{id} · {DisplayFormatters.IdentityModeLabel(mode)}";
                return new GrantChoice { Id = id, Label = label, Selected = networks.Contains(id) };
            }));
            FillChoices(NodeChoices, networkValues.Where(item => networks.Contains(item.GetProperty("id").GetString() ?? "")).SelectMany(item =>
            {
                var network = item.GetProperty("id").GetString() ?? "";
                return item.GetProperty("nodes").EnumerateArray().Select(node =>
                {
                    var id = node.GetProperty("id").GetString() ?? "";
                    var server = JsonText(node, "server_id");
                    var name = !string.IsNullOrEmpty(server) && server != id ? $"{server} ({id})" : id;
                    return new GrantChoice { Id = id, NetworkId = network, Label = name + " · " + network, Selected = nodes.Contains(id) };
                });
            }));
            FillChoices(RouteChoices, networkValues.Where(item => networks.Contains(item.GetProperty("id").GetString() ?? "")).SelectMany(item =>
            {
                var network = item.GetProperty("id").GetString() ?? "";
                return item.GetProperty("routes").EnumerateArray().Select(route => { var id = route.GetString() ?? ""; return new GrantChoice { Id = id, NetworkId = network, Label = id + " · " + network, Selected = routes.Contains(id) }; });
            }));
            Providers.Clear();
            if (manifest.TryGetProperty("providers", out var providers) && providers.ValueKind == JsonValueKind.Array)
                foreach (var provider in providers.EnumerateArray()) Providers.Add(provider.GetString() ?? "");
            if (!Providers.Contains(ProviderName)) ProviderName = Providers.FirstOrDefault() ?? "";
            if (restrictVersion) WriteGrantChoices();
        }
        catch (JsonException) { /* Advanced JSON stays intact until it can be parsed. */ }
        finally { _synchronizingGrants = false; }
    }
    private void WriteGrantChoices()
    {
        Grant = JsonSerializer.Serialize(new
        {
            capabilities = CapabilityChoices.Where(item => item.Selected).Select(item => item.Id).ToArray(),
            networks = NetworkChoices.Where(item => item.Selected).Select(item => item.Id).ToArray(),
            nodes = NodeChoices.Where(item => item.Selected).Select(item => item.Id).ToArray(),
            routes = RouteChoices.Where(item => item.Selected).Select(item => item.Id).ToArray()
        }, Pretty);
    }
    private void OnChoiceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_synchronizingGrants || args.PropertyName != nameof(GrantChoice.Selected)) return;
        var networkChanged = sender is GrantChoice choice && NetworkChoices.Contains(choice);
        _synchronizingGrants = true;
        try { WriteGrantChoices(); }
        finally { _synchronizingGrants = false; }
        if (networkChanged) ReadGrantChoices(true);
    }

    private void RequireCurrent()
    {
        if (string.IsNullOrWhiteSpace(CurrentId) || string.IsNullOrWhiteSpace(_revision))
            throw new InvalidOperationException("Load a plugin first.");
        if (_session != _api.ConnectionVersion)
            throw new InvalidOperationException("The Core connection changed. Keep your draft and load the plugin again before changing it.");
    }

    private static string Path(string id) => "api/v1/plugins/" + CoreApiClient.ManagementSegment(id);
}
