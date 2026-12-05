using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class BindingsViewModel : ManagementViewModel
{
    [ObservableProperty] private ManagementNetwork? selectedNetwork;
    [ObservableProperty] private BindingListRow? selectedBinding;
    [ObservableProperty] private string playerName = "";
    [ObservableProperty] private string playerUuid = "";
    [ObservableProperty] private string ownerKind = "whitelist";
    [ObservableProperty] private string ownerPlatform = "qq.numeric";
    [ObservableProperty] private string ownerScope = "global";
    [ObservableProperty] private string ownerId = "";
    [ObservableProperty] private string filter = "";
    [ObservableProperty] private string recordFilter = "all";
    [ObservableProperty] private string pageText = "";
    [ObservableProperty] private bool isSaving;
    private readonly List<BindingListRow> _records = [];
    private int _offset;
    public ObservableCollection<ManagementNetwork> Networks { get; } = [];
    public ObservableCollection<BindingListRow> Bindings { get; } = [];
    public ObservableCollection<IdentityOption> OfficialApplications { get; } = [];
    public ObservableCollection<IdentityOption> ScopedApplications { get; } = [];
    [ObservableProperty] private string selectedAppId = "";
    public bool UsesScopedIdentity => OwnerKind is "official" or "channel" or "discord";
    public Visibility OfficialHintVisibility => UsesScopedIdentity ? Visibility.Visible : Visibility.Collapsed;
    public string PlayerUuidHeader => SelectedNetwork?.IdentityMode == "offline"
        ? LocalizationService.Current.Text("Player UUID (optional)")
        : LocalizationService.Current.Text("Player UUID");
    partial void OnSelectedAppIdChanged(string value) { if (UsesScopedIdentity && value.Length != 0) OwnerScope = value; }
    public IdentityOption[] IdentityKinds { get; } =
    [
        new("whitelist", "Whitelist without an account"), new("numeric", "OneBot QQ account"),
        new("official", "QQ official group / C2C account"), new("channel", "QQ official channel account"),
        new("discord", "Discord account"), new("custom", "Custom platform identity")
    ];
    public IdentityOption[] RecordFilters { get; } =
    [
        new("all", "All records"), new("bound", "Bound accounts"), new("whitelist", "Whitelist only")
    ];
    public bool IsDirty => PlayerName.Length != 0 || PlayerUuid.Length != 0 || OwnerId.Length != 0;
    public bool HasOwner => OwnerKind != "whitelist";
    public bool CanEditPlatform => OwnerKind == "custom";
    public bool CanEditScope => OwnerKind != "numeric";
    public BindingsViewModel(CoreApiClient api) : base(api) { }
    partial void OnOwnerKindChanged(string value)
    {
        OwnerId = "";
        OwnerPlatform = value switch { "official" => "qq.official", "channel" => "qq.channel", "discord" => "discord", "numeric" => "qq.numeric", _ => "" };
        var matchingApp = ScopedApplications.FirstOrDefault(item =>
            (value == "discord" && item.Id.StartsWith("discord:", StringComparison.Ordinal))
            || (value is "official" or "channel" && item.Id.StartsWith("qq:", StringComparison.Ordinal)));
        SelectedAppId = matchingApp is null ? "" : matchingApp.Id[(matchingApp.Id.IndexOf(':') + 1)..];
        OwnerScope = value == "numeric" ? "global" : value is "official" or "channel" or "discord" ? SelectedAppId : "";
        OnPropertyChanged(nameof(UsesScopedIdentity));
        OnPropertyChanged(nameof(OfficialHintVisibility));
        OnPropertyChanged(nameof(HasOwner)); OnPropertyChanged(nameof(CanEditPlatform)); OnPropertyChanged(nameof(CanEditScope));
    }
    partial void OnSelectedNetworkChanged(ManagementNetwork? value)
    {
        _offset = 0; _records.Clear(); Bindings.Clear(); SelectedBinding = null;
        OnPropertyChanged(nameof(PlayerUuidHeader));
    }
    partial void OnFilterChanged(string value) => FilterRows();
    partial void OnRecordFilterChanged(string value) => FilterRows();
    public Task RefreshAsync() => RunAsync(async () =>
    {
        var session = Api.ConnectionVersion;
        var networks = await ReadNetworksAsync(session);
        OfficialApplications.Clear();
        ScopedApplications.Clear();
        try
        {
            var settings = await Api.ManagementRequestAsync(HttpMethod.Get, "api/v1/config/sections", session);
            if (settings is not null)
                foreach (var connection in settings.Value.GetProperty("config").GetProperty("connections").EnumerateArray())
                {
                    var type = StringValue(connection, "type");
                    var app = StringValue(connection, "account_id");
                    var id = StringValue(connection, "id");
                    if (type == "qq.official" && app.Length != 0)
                    {
                        if (!OfficialApplications.Any(item => item.Id == app))
                            OfficialApplications.Add(new IdentityOption(app, id + " · AppID " + app));
                        ScopedApplications.Add(new IdentityOption("qq:" + app, id + " · AppID " + app));
                    }
                    else if (type == "discord" && app.Length != 0)
                    {
                        ScopedApplications.Add(new IdentityOption("discord:" + app, id + " · Discord ID " + app));
                    }
                }
        }
        catch (CoreApiException ex) when (ex.StatusCode is not (System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden))
        {
            // Optional suggestions do not block whitelist recovery when a file
            // was edited into invalid YAML while the Core snapshot still runs.
        }
        if (!OfficialApplications.Any(item => item.Id == SelectedAppId)) SelectedAppId = OfficialApplications.FirstOrDefault()?.Id ?? "";
        var networkId = Session == session ? SelectedNetwork?.Id : null;
        Networks.Clear(); foreach (var item in networks) Networks.Add(item);
        SelectedNetwork = Networks.FirstOrDefault(item => item.Id == networkId) ?? Networks.FirstOrDefault();
        Session = session; await LoadCoreAsync();
    });
    public Task LoadAsync() => RunAsync(async () => { RequireCurrent(); await LoadCoreAsync(); });
    public Task PreviousAsync() => RunAsync(async () => { RequireCurrent(); _offset = Math.Max(0, _offset - 100); await LoadCoreAsync(); });
    public Task NextAsync() => RunAsync(async () => { RequireCurrent(); if (_records.Count == 100) { _offset += 100; await LoadCoreAsync(); } });
    private async Task LoadCoreAsync()
    {
        _records.Clear(); Bindings.Clear(); SelectedBinding = null;
        if (SelectedNetwork is null) { StatusMessage = "No configured Core networks. Configure a node first."; return; }
        var value = await Api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/bindings?network_id=" + Query(SelectedNetwork.Id) + "&limit=100&offset=" + _offset, Session)
            ?? throw new InvalidDataException("Core returned no bindings.");
        var items = value.GetProperty("items");
        if (items.GetArrayLength() == 0 && _offset > 0) { _offset = Math.Max(0, _offset - 100); await LoadCoreAsync(); return; }
        foreach (var item in items.EnumerateArray())
        {
            var player = item.GetProperty("player");
            var hasOwner = item.TryGetProperty("owner", out var owner) && owner.ValueKind == JsonValueKind.Object;
            _records.Add(new BindingListRow(StringValue(item, "network_id"), StringValue(player, "name"), StringValue(player, "uuid"),
                hasOwner ? StringValue(owner, "platform") : "", hasOwner ? StringValue(owner, "scope") : "", hasOwner ? StringValue(owner, "id") : "", StringValue(item, "created_at")));
        }
        FilterRows(); PageText = $"Page {_offset / 100 + 1} · {_records.Count} rows (100 per page)";
        StatusMessage = "Bindings loaded. Platform, application scope and account ID remain separate identities.";
    }
    private void FilterRows()
    {
        Bindings.Clear();
        var query = Filter.Trim();
        foreach (var row in _records)
        {
            if (RecordFilter == "bound" && !row.IsBound) continue;
            if (RecordFilter == "whitelist" && row.IsBound) continue;
            if (query.Length > 0 && !(row.Name + " " + row.Uuid + " " + row.Owner + " " + row.OwnerId).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            Bindings.Add(row);
        }
    }
    public Task AddAsync() => RunAsync(AddCoreAsync);
    public async Task AddCoreAsync()
    {
        RequireCurrent();
        IsSaving = true;
        try
        {
            var network = SelectedNetwork ?? throw new InvalidOperationException("Choose a network first.");
            if (PlayerName.Length == 0 || PlayerName.Trim() != PlayerName) throw new InvalidDataException("Enter the exact player name without leading or trailing spaces.");
            if ((PlayerUuid.Length != 0 && !Guid.TryParse(PlayerUuid, out _)) || (network.IdentityMode != "offline" && PlayerUuid.Length == 0))
                throw new InvalidDataException("Online and forwarded identities require a valid player UUID.");
            var body = new Dictionary<string, object>
            {
                ["network_id"] = network.Id,
                ["player"] = new { name = PlayerName, uuid = PlayerUuid, identity_mode = network.IdentityMode }
            };
            if (HasOwner)
            {
                if (new[] { OwnerPlatform, OwnerScope, OwnerId }.Any(value => value.Length == 0 || value.Trim() != value || value.Any(char.IsControl)))
                    throw new InvalidDataException("A bound account needs a platform, scope and opaque ID.");
                if (OwnerKind == "numeric" && !OwnerId.All(char.IsAsciiDigit)) throw new InvalidDataException("OneBot accounts use numeric QQ IDs.");
                body["owner"] = new { platform = OwnerPlatform, scope = OwnerScope, id = OwnerId };
            }
            await Api.ManagementRequestAsync(HttpMethod.Post, "api/v1/bindings", Session, body);
            ResetDraft(); _offset = 0; await LoadCoreAsync(); StatusMessage = "Binding or whitelist record added.";
        }
        finally { IsSaving = false; }
    }
    public Task RemoveAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        IsSaving = true;
        try
        {
            var row = SelectedBinding ?? throw new InvalidOperationException("Choose a binding record first.");
            await Api.ManagementRequestAsync(HttpMethod.Delete,
                "api/v1/bindings/" + CoreApiClient.ManagementSegment(row.NetworkId) + "/" + CoreApiClient.ManagementSegment(row.Name), Session);
            await LoadCoreAsync(); StatusMessage = "Record revoked. Core applies the configured kick-on-unbind policy.";
        }
        finally { IsSaving = false; }
    });
    public void ClearDraft() { PlayerName = ""; PlayerUuid = ""; OwnerId = ""; }
    public void ResetDraft() { OwnerKind = "whitelist"; ClearDraft(); }
    public string ExportBindings() { RequireCurrent(); return JsonSerializer.Serialize(new { network_id = SelectedNetwork?.Id, items = Bindings.ToArray() }, Pretty); }
}
