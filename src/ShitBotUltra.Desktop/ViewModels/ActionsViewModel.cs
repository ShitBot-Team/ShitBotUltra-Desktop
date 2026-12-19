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
    [ObservableProperty] private PlayerListRow? selectedOnlinePlayer;
    [ObservableProperty] private string text = "";
    [ObservableProperty] private string playerName = "";
    [ObservableProperty] private string playerUuid = "";
    [ObservableProperty] private string reason = "Administrator action";
    [ObservableProperty] private string permissionNode = "";
    [ObservableProperty] private string placeholderText = "";
    [ObservableProperty] private string parameters = "{}";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasResult))] [NotifyPropertyChangedFor(nameof(NoResult))] private string result = "";
    [ObservableProperty] private string resultSummary = "";
    [ObservableProperty] private bool isExecuting;
    public ObservableCollection<ActionNode> Nodes { get; } = [];
    public ObservableCollection<ActionOption> Actions { get; } = [];
    public ObservableCollection<PlayerListRow> OnlinePlayers { get; } = [];
    public bool IsDirty => DisplayFormatters.NormalizeLineEndings(Text).Length != 0
        || PlayerName.Length != 0
        || PlayerUuid.Length != 0
        || PermissionNode.Length != 0
        || PlaceholderText.Length != 0
        || DisplayFormatters.NormalizeLineEndings(Parameters) != "{}";
    public bool UsesText => SelectedAction?.Id is "chat.send" or "command.execute";
    public bool UsesPlayer => SelectedAction?.Id is "player.kick" or "inventory.read" or "permission.check" or "placeholder.resolve";
    public bool UsesReason => SelectedAction?.Id == "player.kick";
    public bool UsesPermission => SelectedAction?.Id == "permission.check";
    public bool UsesPlaceholder => SelectedAction?.Id == "placeholder.resolve";
    public bool UsesParameters => false;
    public bool HasResult => !string.IsNullOrEmpty(Result);
    public bool NoResult => string.IsNullOrEmpty(Result);
    public ActionsViewModel(CoreApiClient api) : base(api) { }
    partial void OnSelectedNodeChanged(ActionNode? value)
    {
        SelectedAction = null; Actions.Clear(); OnlinePlayers.Clear(); SelectedOnlinePlayer = null; Result = ""; ResultSummary = "";
        if (value is not null)
        {
            foreach (var action in Definitions.Where(item => value.Actions.Contains(item.Id))) Actions.Add(action);
            _ = LoadOnlinePlayersForNodeAsync(value);
        }
    }
    partial void OnSelectedOnlinePlayerChanged(PlayerListRow? value)
    {
        if (value is null) return;
        PlayerName = value.Name;
        PlayerUuid = value.Uuid;
    }
    partial void OnSelectedActionChanged(ActionOption? value)
    {
        Result = "";
        ResultSummary = "";
        OnPropertyChanged(nameof(UsesText));
        OnPropertyChanged(nameof(UsesPlayer));
        OnPropertyChanged(nameof(UsesReason));
        OnPropertyChanged(nameof(UsesPermission));
        OnPropertyChanged(nameof(UsesPlaceholder));
        OnPropertyChanged(nameof(UsesParameters));
    }
    private async Task LoadOnlinePlayersForNodeAsync(ActionNode node)
    {
        try
        {
            if (Session != Api.ConnectionVersion || !Api.IsAuthenticated) return;
            var res = await Api.ManagementRequestAsync(HttpMethod.Get,
                "api/v1/players?network_id=" + Query(node.NetworkId) + "&online=true&limit=100&offset=0", Session);
            if (res is null || SelectedNode?.Id != node.Id) return;
            OnlinePlayers.Clear();
            foreach (var item in res.Value.GetProperty("items").EnumerateArray())
            {
                var p = item.GetProperty("player");
                OnlinePlayers.Add(new PlayerListRow(
                    StringValue(p, "name"), StringValue(p, "uuid"), true,
                    StringValue(item, "node_id"), node.ServerId,
                    item.GetProperty("total_seconds").GetInt64(), StringValue(item, "last_seen_at")));
            }
        }
        catch
        {
            // Optional quick-pick list never blocks manual action inputs.
        }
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
        RequireCurrent(); Result = ""; ResultSummary = "";
        IsExecuting = true;
        try
        {
            var node = SelectedNode ?? throw new InvalidOperationException("Choose an online node first.");
            var action = SelectedAction ?? throw new InvalidOperationException("Choose an allowed action first.");
            JsonElement payload;
            if (action.Id is "chat.send" or "command.execute")
            {
                var cleanText = DisplayFormatters.NormalizeLineEndings(Text);
                if (string.IsNullOrWhiteSpace(cleanText)) throw new InvalidDataException("Enter a game message or console command.");
                payload = action.Id == "chat.send"
                    ? JsonSerializer.SerializeToElement(new ActionTextPayload(cleanText, "desktop:" + Guid.NewGuid().ToString("N")), CoreJsonContext.Default.ActionTextPayload)
                    : JsonSerializer.SerializeToElement(new ActionCommandPayload(cleanText, "admin:desktop"), CoreJsonContext.Default.ActionCommandPayload);
            }
            else if (action.Id is "player.kick" or "inventory.read" or "permission.check" or "placeholder.resolve")
            {
                if (PlayerName.Length == 0 || PlayerName.Trim() != PlayerName) throw new InvalidDataException("Enter the exact player name without leading or trailing spaces.");
                if ((PlayerUuid.Length != 0 && !Guid.TryParse(PlayerUuid, out _)) || (node.IdentityMode != "offline" && PlayerUuid.Length == 0))
                    throw new InvalidDataException("Online and forwarded identities require a valid player UUID.");
                var player = new ActionPlayerRef(PlayerName, PlayerUuid, node.IdentityMode);
                if (action.Id == "player.kick")
                {
                    payload = JsonSerializer.SerializeToElement(new ActionKickPayload(player, Reason), CoreJsonContext.Default.ActionKickPayload);
                }
                else if (action.Id == "inventory.read")
                {
                    payload = JsonSerializer.SerializeToElement(new ActionPlayerPayload(player), CoreJsonContext.Default.ActionPlayerPayload);
                }
                else if (action.Id == "permission.check")
                {
                    var nodePerm = PermissionNode.Trim();
                    if (string.IsNullOrEmpty(nodePerm)) throw new InvalidDataException("Enter a permission node to check.");
                    payload = JsonSerializer.SerializeToElement(new ActionPermissionCheckPayload(player, nodePerm), CoreJsonContext.Default.ActionPermissionCheckPayload);
                }
                else
                {
                    var expr = PlaceholderText.Trim();
                    if (string.IsNullOrEmpty(expr)) throw new InvalidDataException("Enter placeholder text to resolve.");
                    payload = JsonSerializer.SerializeToElement(new ActionPlaceholderResolvePayload(player, PlaceholderText), CoreJsonContext.Default.ActionPlaceholderResolvePayload);
                }
            }
            else payload = action.Id == "tps.read"
                ? JsonSerializer.SerializeToElement(new EmptyObjectRequest(), CoreJsonContext.Default.EmptyObjectRequest)
                : ParseObject(Parameters);
            var value = await Api.ManagementRequestAsync(HttpMethod.Post,
                "api/v1/nodes/" + CoreApiClient.ManagementSegment(node.Id) + "/actions", Session, new ActionExecuteEnvelope(action.Id, payload));
            Result = value is null ? "{}" : Json(value.Value);
            ResultSummary = FormatActionResult(action.Id, value);
            StatusMessage = "The node returned a result. Failed or unknown actions are never retried automatically.";
        }
        finally { IsExecuting = false; }
    });

    private static string FormatActionResult(string actionId, JsonElement? envelope)
    {
        var zh = LocalizationService.Current.IsChinese;
        if (envelope is null || envelope.Value.ValueKind != JsonValueKind.Object)
            return zh ? "节点已确认执行。" : "Action confirmed by the node.";
        var payload = envelope.Value.TryGetProperty("result", out var inner) ? inner : envelope.Value;
        if (actionId == "tps.read" && payload.ValueKind == JsonValueKind.Object)
        {
            var lines = new List<string>();
            if (payload.TryGetProperty("tps", out var tps) && tps.ValueKind == JsonValueKind.Number)
                lines.Add($"TPS: {tps.GetDouble():0.00}");
            if (payload.TryGetProperty("mspt", out var mspt) && mspt.ValueKind == JsonValueKind.Number)
                lines.Add($"MSPT: {mspt.GetDouble():0.00} ms");
            if (payload.TryGetProperty("online_players", out var online) && payload.TryGetProperty("max_players", out var max))
                lines.Add(zh ? $"在线玩家：{online} / {max}" : $"Players: {online} / {max}");
            if (payload.TryGetProperty("used_memory_bytes", out var used) && used.TryGetInt64(out var usedBytes) && usedBytes > 0)
            {
                var maxMem = payload.TryGetProperty("max_memory_bytes", out var m) && m.TryGetInt64(out var mBytes) && mBytes > 0
                    ? $" / {DisplayFormatters.FormatByteSize(mBytes)}" : "";
                lines.Add((zh ? "游戏内存：" : "Memory: ") + DisplayFormatters.FormatByteSize(usedBytes) + maxMem);
            }
            if (lines.Count > 0) return string.Join(" · ", lines);
        }
        if (actionId == "inventory.read" && payload.ValueKind == JsonValueKind.Object)
        {
            var count = 0;
            if (payload.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            {
                if (data.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array) count = items.GetArrayLength();
                else if (data.TryGetProperty("slots", out var slots) && slots.ValueKind == JsonValueKind.Array) count = slots.GetArrayLength();
            }
            return zh ? $"已采集实时背包快照（{count} 个槽位记录）。" : $"Captured live inventory snapshot ({count} slot entries).";
        }
        if (actionId == "permission.check" && payload.ValueKind == JsonValueKind.Object)
        {
            var perm = payload.TryGetProperty("permission", out var pProp) && pProp.ValueKind == JsonValueKind.String ? pProp.GetString() ?? "" : "";
            var allowed = payload.TryGetProperty("allowed", out var aProp) && aProp.ValueKind == JsonValueKind.True;
            var source = payload.TryGetProperty("source", out var sProp) && sProp.ValueKind == JsonValueKind.String ? sProp.GetString() ?? "" : "";
            var decision = zh ? (allowed ? "允许" : "拒绝") : (allowed ? "Allowed" : "Denied");
            var srcPart = string.IsNullOrWhiteSpace(source) ? "" : (zh ? $" · 来源：{source}" : $" · Source: {source}");
            return zh ? $"权限 {perm}：{decision}{srcPart}" : $"Permission {perm}: {decision}{srcPart}";
        }
        if (actionId == "placeholder.resolve" && payload.ValueKind == JsonValueKind.Object)
        {
            var resolved = payload.TryGetProperty("result", out var rProp) && rProp.ValueKind == JsonValueKind.String ? rProp.GetString() ?? "" : "";
            return zh ? $"解析结果：{resolved}" : $"Resolved: {resolved}";
        }
        return zh ? "游戏节点已完成该动作并返回响应。" : "The game node completed the action.";
    }
}
