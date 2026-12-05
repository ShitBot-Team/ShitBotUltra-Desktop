using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class ActionsViewModel : ManagementViewModel
{
    private static readonly ActionOption[] Definitions =
    [
        new("chat.send", "Send game message", true), new("player.kick", "Kick player", true),
        new("command.execute", "Run game console command", true), new("inventory.read", "Collect inventory snapshot", false),
        new("tps.read", "Read Minecraft performance", false), new("permission.check", "Check game permission", false),
        new("placeholder.resolve", "Resolve placeholders", false)
    ];
    [ObservableProperty] private ActionNode? selectedNode;
    [ObservableProperty] private ActionOption? selectedAction;
    [ObservableProperty] private string text = "";
    [ObservableProperty] private string playerName = "";
    [ObservableProperty] private string playerUuid = "";
    [ObservableProperty] private string reason = "Administrator action";
    [ObservableProperty] private string parameters = "{}";
    [ObservableProperty] private string result = "";
    public ObservableCollection<ActionNode> Nodes { get; } = [];
    public ObservableCollection<ActionOption> Actions { get; } = [];
    public bool IsDirty => Text.Length != 0 || PlayerName.Length != 0 || PlayerUuid.Length != 0 || Parameters != "{}";
    public bool UsesText => SelectedAction?.Id is "chat.send" or "command.execute";
    public bool UsesPlayer => SelectedAction?.Id is "player.kick" or "inventory.read";
    public bool UsesReason => SelectedAction?.Id == "player.kick";
    public bool UsesParameters => SelectedAction?.Id is "permission.check" or "placeholder.resolve";
    public ActionsViewModel(CoreApiClient api) : base(api) { }
    partial void OnSelectedNodeChanged(ActionNode? value)
    {
        SelectedAction = null; Actions.Clear(); Result = "";
        if (value is not null) foreach (var action in Definitions.Where(item => value.Actions.Contains(item.Id))) Actions.Add(action);
    }
    partial void OnSelectedActionChanged(ActionOption? value)
    {
        Result = "";
        OnPropertyChanged(nameof(UsesText)); OnPropertyChanged(nameof(UsesPlayer)); OnPropertyChanged(nameof(UsesReason)); OnPropertyChanged(nameof(UsesParameters));
    }
    public Task RefreshAsync() => RunAsync(async () =>
    {
        var session = Api.ConnectionVersion;
        var networks = await ReadNetworksAsync(session);
        var value = await Api.ManagementRequestAsync(HttpMethod.Get, "api/v1/connections", session)
            ?? throw new InvalidDataException("Core returned no connections.");
        Nodes.Clear(); SelectedNode = null;
        foreach (var item in value.GetProperty("nodes").EnumerateArray())
        {
            if (!item.GetProperty("connected").GetBoolean()) continue;
            var capabilities = item.GetProperty("capabilities").EnumerateArray().Select(entry => entry.GetString() ?? "").ToArray();
            var allowed = item.GetProperty("allowed_actions").EnumerateArray().Select(entry => entry.GetString() ?? "").ToArray();
            var network = networks.FirstOrDefault(entry => entry.Id == StringValue(item, "network_id"));
            if (network is null) continue;
            var node = network.Nodes.FirstOrDefault(entry => entry.Id == StringValue(item, "id"));
            Nodes.Add(new ActionNode(StringValue(item, "id"), network.Id, node?.ServerId ?? "", network.IdentityMode, capabilities.Intersect(allowed).ToArray()));
        }
        Session = session; StatusMessage = "Only online nodes and actions allowed by both Core and the game node are listed.";
    });
    public Task ExecuteAsync() => RunAsync(async () =>
    {
        RequireCurrent(); Result = "";
        var node = SelectedNode ?? throw new InvalidOperationException("Choose an online node first.");
        var action = SelectedAction ?? throw new InvalidOperationException("Choose an allowed action first.");
        object body;
        if (action.Id is "chat.send" or "command.execute")
        {
            if (string.IsNullOrWhiteSpace(Text)) throw new InvalidDataException("Enter a game message or console command.");
            body = action.Id == "chat.send" ? new { text = Text, origin_id = "desktop:" + Guid.NewGuid().ToString("N") } : (object)new { command = Text, actor_id = "admin:desktop" };
        }
        else if (action.Id is "player.kick" or "inventory.read")
        {
            if (PlayerName.Length == 0 || PlayerName.Trim() != PlayerName) throw new InvalidDataException("Enter the exact player name without leading or trailing spaces.");
            if ((PlayerUuid.Length != 0 && !Guid.TryParse(PlayerUuid, out _)) || (node.IdentityMode != "offline" && PlayerUuid.Length == 0))
                throw new InvalidDataException("Online and forwarded identities require a valid player UUID.");
            var player = new { name = PlayerName, uuid = PlayerUuid, identity_mode = node.IdentityMode };
            body = action.Id == "player.kick" ? new { player, reason = Reason } : (object)new { player };
        }
        else body = action.Id == "tps.read" ? new { } : ParseObject(Parameters);
        var value = await Api.ManagementRequestAsync(HttpMethod.Post,
            "api/v1/nodes/" + CoreApiClient.ManagementSegment(node.Id) + "/actions", Session, new { type = action.Id, payload = body });
        Result = value is null ? "{}" : Json(value.Value);
        StatusMessage = "The node returned a result. Failed or unknown actions are never retried automatically.";
    });
}
