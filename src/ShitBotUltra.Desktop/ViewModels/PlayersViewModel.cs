using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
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
    [ObservableProperty] private string inventorySummary = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInventoryVisibility))]
    [NotifyPropertyChangedFor(nameof(NoInventoryVisibility))]
    private bool hasInventory;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInventoryItemsVisibility))]
    [NotifyPropertyChangedFor(nameof(EmptyInventoryVisibility))]
    private bool hasInventoryItems;
    [ObservableProperty] private bool onlineOnly = true;
    [ObservableProperty] private string filter = "";
    [ObservableProperty] private string pageText = "";
    private readonly List<PlayerListRow> _players = [];
    private int _offset;
    public bool IsDirty => false;
    public Visibility HasInventoryVisibility => HasInventory ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NoInventoryVisibility => HasInventory ? Visibility.Collapsed : Visibility.Visible;
    public Visibility HasInventoryItemsVisibility => HasInventory && HasInventoryItems ? Visibility.Visible : Visibility.Collapsed;
    public Visibility EmptyInventoryVisibility => HasInventory && !HasInventoryItems ? Visibility.Visible : Visibility.Collapsed;
    public ObservableCollection<ManagementNetwork> Networks { get; } = [];
    public ObservableCollection<PlayerListRow> Players { get; } = [];
    public ObservableCollection<string> Servers { get; } = [];
    public ObservableCollection<InventoryItemRow> InventoryItems { get; } = [];
    public PlayersViewModel(CoreApiClient api) : base(api) { }
    partial void OnFilterChanged(string value) => FilterRows();
    partial void OnSelectedNetworkChanged(ManagementNetwork? value)
    {
        Players.Clear(); _players.Clear(); _offset = 0;
        SelectedPlayer = null; InventoryName = ""; ClearInventoryView(); InventoryServer = "";
        Servers.Clear();
        if (value is not null) foreach (var id in value.Nodes.Select(node => node.ServerId).Distinct()) Servers.Add(id);
        if (Servers.Count == 1) InventoryServer = Servers[0];
    }
    partial void OnSelectedPlayerChanged(PlayerListRow? value)
    {
        ClearInventoryView();
        if (value is null) return;
        InventoryName = value.Name;
        InventoryServer = SelectedNetwork?.Nodes.FirstOrDefault(node => node.Id == value.NodeId)?.ServerId
            ?? (Servers.Count == 1 ? Servers[0] : "");
    }
    partial void OnInventoryNameChanged(string value) => ClearInventoryView();
    partial void OnInventoryServerChanged(string value) => ClearInventoryView();
    private void ClearInventoryView()
    {
        Inventory = "";
        InventorySummary = "";
        InventoryItems.Clear();
        HasInventory = false;
        HasInventoryItems = false;
    }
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
        Players.Clear(); _players.Clear(); SelectedPlayer = null; ClearInventoryView();
        if (SelectedNetwork is null) { StatusMessage = "No configured Core networks. Configure a node first."; return; }
        var result = await Api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/players?network_id=" + Query(SelectedNetwork.Id) + "&online=" + OnlineOnly.ToString().ToLowerInvariant() + "&limit=100&offset=" + _offset, Session)
            ?? throw new InvalidDataException("Core returned no players.");
        foreach (var item in result.GetProperty("items").EnumerateArray())
        {
            var player = item.GetProperty("player");
            var nodeId = StringValue(item, "node_id");
            var serverName = SelectedNetwork.Nodes.FirstOrDefault(n => n.Id == nodeId)?.ServerId ?? "";
            _players.Add(new PlayerListRow(StringValue(player, "name"), StringValue(player, "uuid"), item.GetProperty("online").GetBoolean(),
                nodeId, serverName, item.GetProperty("total_seconds").GetInt64(), StringValue(item, "last_seen_at")));
        }
        FilterRows(); PageText = $"Page {_offset / 100 + 1} · {_players.Count} rows (100 per page)";
        StatusMessage = "Player snapshot loaded. Filters and exports apply to this page only.";
    }
    private void FilterRows()
    {
        Players.Clear();
        foreach (var row in _players.Where(item => (item.Name + " " + item.Uuid + " " + item.ServerDisplay + " " + item.NodeId).Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase))) Players.Add(row);
    }
    public Task ReadInventoryAsync() => RunAsync(async () =>
    {
        RequireCurrent(); ClearInventoryView();
        if (SelectedNetwork is null || InventoryName.Length == 0 || !Servers.Contains(InventoryServer))
            throw new InvalidOperationException("Choose a network, player and server first.");
        var result = await Api.ManagementRequestAsync(HttpMethod.Get,
            "api/v1/inventory?network_id=" + Query(SelectedNetwork.Id) + "&server_id=" + Query(InventoryServer) + "&player_name=" + Query(InventoryName), Session)
            ?? throw new InvalidDataException("Core returned no inventory snapshot.");
        Inventory = Json(result);
        ParseInventoryVisual(result);
        StatusMessage = "Saved inventory snapshot loaded. Live collection is available under Remote actions.";
    });
    private void ParseInventoryVisual(JsonElement snapshot)
    {
        var playerName = snapshot.TryGetProperty("player", out var p) && p.ValueKind == JsonValueKind.Object ? StringValue(p, "name") : InventoryName;
        var captured = DisplayFormatters.FormatTimestamp(StringValue(snapshot, "captured_at"));
        InventoryItems.Clear();
        if (snapshot.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            JsonElement list = default;
            var hasList = (data.TryGetProperty("items", out list) && list.ValueKind == JsonValueKind.Array)
                || (data.TryGetProperty("slots", out list) && list.ValueKind == JsonValueKind.Array);
            if (hasList)
            {
                var index = 0;
                foreach (var entry in list.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Object)
                    {
                        var slot = entry.TryGetProperty("slot", out var sProp) && sProp.ValueKind == JsonValueKind.Number ? sProp.ToString() : index.ToString();
                        var label = StringValue(entry, "display_name");
                        if (string.IsNullOrWhiteSpace(label)) label = StringValue(entry, "name");
                        if (string.IsNullOrWhiteSpace(label)) label = StringValue(entry, "id");
                        if (!string.IsNullOrWhiteSpace(label))
                        {
                            long count = 1;
                            if (entry.TryGetProperty("count", out var cProp) && cProp.ValueKind == JsonValueKind.Number && cProp.TryGetInt64(out var c1)) count = c1;
                            else if (entry.TryGetProperty("amount", out var aProp) && aProp.ValueKind == JsonValueKind.Number && aProp.TryGetInt64(out var c2)) count = c2;
                            InventoryItems.Add(new InventoryItemRow(
                                LocalizationService.Current.IsChinese ? $"槽位 {slot}" : $"Slot {slot}",
                                label,
                                $"× {count}",
                                false));
                        }
                    }
                    index++;
                }
            }
        }
        HasInventory = true;
        HasInventoryItems = InventoryItems.Count > 0;
        InventorySummary = LocalizationService.Current.IsChinese
            ? $"玩家：{playerName} · 服务器：{InventoryServer} · 采集时间：{captured} · 共 {InventoryItems.Count} 项物品"
            : $"Player: {playerName} · Server: {InventoryServer} · Captured: {captured} · {InventoryItems.Count} items";
    }
    public string ExportPlayers() { RequireCurrent(); return JsonSerializer.Serialize(new { network_id = SelectedNetwork?.Id, items = Players.ToArray() }, Pretty); }
    public string ExportInventory() { RequireCurrent(); if (Inventory.Length == 0) throw new InvalidOperationException("Read an inventory snapshot first."); return Inventory; }
}
