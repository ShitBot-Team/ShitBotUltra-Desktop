using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class PlayersViewModel : ManagementViewModel
{
    [ObservableProperty] private ManagementNetwork? selectedNetwork;
    [ObservableProperty] private PlayerListRow? selectedPlayer;
    [ObservableProperty] private string inventoryName = "";
    [ObservableProperty] private string inventoryServer = "";
    [ObservableProperty] private string inventory = "";
    [ObservableProperty] private bool onlineOnly = true;
    [ObservableProperty] private string filter = "";
    [ObservableProperty] private string pageText = "";
    private readonly List<PlayerListRow> _players = [];
    private int _offset;
    public bool IsDirty => false;
    public ObservableCollection<ManagementNetwork> Networks { get; } = [];
    public ObservableCollection<PlayerListRow> Players { get; } = [];
    public ObservableCollection<string> Servers { get; } = [];
    public PlayersViewModel(CoreApiClient api) : base(api) { }
    partial void OnFilterChanged(string value) => FilterRows();
    partial void OnSelectedNetworkChanged(ManagementNetwork? value)
    {
        Players.Clear(); _players.Clear(); _offset = 0;
        SelectedPlayer = null; InventoryName = ""; Inventory = ""; InventoryServer = "";
        Servers.Clear();
        if (value is not null) foreach (var id in value.Nodes.Select(node => node.ServerId).Distinct()) Servers.Add(id);
        if (Servers.Count == 1) InventoryServer = Servers[0];
    }
    partial void OnSelectedPlayerChanged(PlayerListRow? value)
    {
        Inventory = "";
        if (value is null) return;
        InventoryName = value.Name;
        InventoryServer = SelectedNetwork?.Nodes.FirstOrDefault(node => node.Id == value.NodeId)?.ServerId
            ?? (Servers.Count == 1 ? Servers[0] : "");
    }
    partial void OnInventoryNameChanged(string value) => Inventory = "";
    partial void OnInventoryServerChanged(string value) => Inventory = "";
    public Task RefreshAsync() => RunAsync(async () =>
    {
        var session = Api.ConnectionVersion;
        var networks = await ReadNetworksAsync(session);
        var id = Session == session ? SelectedNetwork?.Id : null;
        Networks.Clear(); foreach (var item in networks) Networks.Add(item);
        SelectedNetwork = Networks.FirstOrDefault(item => item.Id == id) ?? Networks.FirstOrDefault();
        Session = session; await LoadCoreAsync();
    });
    public Task LoadAsync() => RunAsync(async () => { RequireCurrent(); await LoadCoreAsync(); });
    public Task PreviousAsync() => RunAsync(async () => { RequireCurrent(); _offset = Math.Max(0, _offset - 100); await LoadCoreAsync(); });
    public Task NextAsync() => RunAsync(async () => { RequireCurrent(); if (_players.Count == 100) { _offset += 100; await LoadCoreAsync(); } });
    public Task ChangeOnlineAsync() => RunAsync(async () => { RequireCurrent(); _offset = 0; await LoadCoreAsync(); });
    private async Task LoadCoreAsync()
    {
        Players.Clear(); _players.Clear(); SelectedPlayer = null; Inventory = "";
        if (SelectedNetwork is null) { StatusMessage = "No configured Core networks. Configure a node first."; return; }
        var result = await Api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/players?network_id=" + Query(SelectedNetwork.Id) + "&online=" + OnlineOnly.ToString().ToLowerInvariant() + "&limit=100&offset=" + _offset, Session)
            ?? throw new InvalidDataException("Core returned no players.");
        foreach (var item in result.GetProperty("items").EnumerateArray())
        {
            var player = item.GetProperty("player");
            _players.Add(new PlayerListRow(StringValue(player, "name"), StringValue(player, "uuid"), item.GetProperty("online").GetBoolean(),
                StringValue(item, "node_id"), item.GetProperty("total_seconds").GetInt64(), StringValue(item, "last_seen_at")));
        }
        FilterRows(); PageText = $"Page {_offset / 100 + 1} · {_players.Count} records";
        StatusMessage = "Player snapshot loaded. Filters and exports apply to this page only.";
    }
    private void FilterRows()
    {
        Players.Clear();
        foreach (var row in _players.Where(item => (item.Name + " " + item.Uuid + " " + item.NodeId).Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))) Players.Add(row);
    }
    public Task ReadInventoryAsync() => RunAsync(async () =>
    {
        RequireCurrent(); Inventory = "";
        if (SelectedNetwork is null || InventoryName.Length == 0 || !Servers.Contains(InventoryServer))
            throw new InvalidOperationException("Choose a network, player and server first.");
        var result = await Api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/inventory?network_id=" + Query(SelectedNetwork.Id) + "&server_id=" + Query(InventoryServer) + "&player_name=" + Query(InventoryName), Session)
            ?? throw new InvalidDataException("Core returned no inventory snapshot.");
        Inventory = Json(result); StatusMessage = "Saved inventory snapshot loaded. Live collection is available under Remote actions.";
    });
    public string ExportPlayers() { RequireCurrent(); return JsonSerializer.Serialize(new { network_id = SelectedNetwork?.Id, items = Players.ToArray() }, Pretty); }
    public string ExportInventory() { RequireCurrent(); if (Inventory.Length == 0) throw new InvalidOperationException("Read an inventory snapshot first."); return Inventory; }
}
