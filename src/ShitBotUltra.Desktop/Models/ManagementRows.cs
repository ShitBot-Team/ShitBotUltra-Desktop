using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.Models;

public sealed record ManagementNode(string Id, string ServerId);
public sealed record ManagementNetwork(string Id, string IdentityMode, ManagementNode[] Nodes, string[] Routes)
{
    public string Label => $"{Id} · {DisplayFormatters.IdentityModeLabel(IdentityMode)}";
}
public sealed record PlayerListRow(string Name, string Uuid, bool Online, string NodeId, string ServerName, long TotalSeconds, string LastSeen)
{
    public string Avatar => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public string State => LocalizationService.Current.Text(Online ? "Online" : "Offline");
    public bool IsOffline => !Online;
    public string Played => DisplayFormatters.FormatDuration(TotalSeconds);
    public string LastSeenDisplay => DisplayFormatters.FormatTimestamp(LastSeen);
    public string ServerDisplay => string.IsNullOrWhiteSpace(ServerName) ? (string.IsNullOrWhiteSpace(NodeId) ? "—" : NodeId) : ServerName;
}
public sealed record InventoryItemRow(string SlotLabel, string DisplayName, string CountText, bool IsEmpty)
{
    public bool HasCount => !IsEmpty && !string.IsNullOrEmpty(CountText);
}
public sealed record BindingListRow(string NetworkId, string Name, string Uuid, string OwnerPlatform, string OwnerScope, string OwnerId, string CreatedAt)
{
    public string Avatar => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public bool IsBound => OwnerId.Length != 0;
    public bool IsWhitelistOnly => !IsBound;
    public string KindLabel => LocalizationService.Current.Text(IsBound ? "Bound" : "Whitelist only");
    public string Owner => DisplayFormatters.FormatOwner(OwnerPlatform, OwnerScope, OwnerId);
    public string ScopeHint => IsBound && OwnerScope.Length != 0 && OwnerScope != "global" ? $"AppID: {OwnerScope}" : "";
    public bool HasScopeHint => !string.IsNullOrEmpty(ScopeHint);
    public string CreatedDisplay => DisplayFormatters.FormatTimestamp(CreatedAt);
}
public sealed record IdentityOption(string Id, string Text)
{
    public string Label => LocalizationService.Current.Text(Text);
}
public sealed record ActionOption(string Id, string Text, bool ChangesState)
{
    public string Label => LocalizationService.Current.Text(Text);
}
public sealed record ActionNode(string Id, string NetworkId, string ServerId, string IdentityMode, string[] Actions)
{
    public string Label => string.IsNullOrWhiteSpace(ServerId)
        ? $"{Id} ({NetworkId})"
        : $"{ServerId} ({NetworkId}) · {Id}";
}
public sealed record DashboardNetworkRow(
    string Id,
    string IdentityMode,
    int Nodes,
    int ConnectedNodes,
    int Players,
    int Online,
    int Bound,
    int WhitelistOnly)
{
    public string IdentityModeLabel => DisplayFormatters.IdentityModeLabel(IdentityMode);
    public string OnlineDisplay => LocalizationService.Current.IsChinese ? $"在线 {Online}" : $"{Online} online";
    public string PlayersDisplay => LocalizationService.Current.IsChinese ? $"玩家 {Players}" : $"{Players} players";
    public string BoundDisplay => LocalizationService.Current.IsChinese ? $"已绑定 {Bound} · 白名单 {WhitelistOnly}" : $"Bound {Bound} · Whitelist {WhitelistOnly}";
    public string NodesDisplay => $"{ConnectedNodes} / {Nodes}";
    public bool AllNodesOnline => Nodes > 0 && ConnectedNodes == Nodes;
    public bool ShowWarning => !AllNodesOnline;
}
public partial class GrantChoice : ObservableObject
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string NetworkId { get; init; } = "";
    [ObservableProperty] private bool selected;
}

public sealed record PasswordResetRecordRow(
    string Id,
    string PlayerName,
    string NetworkId,
    string NodeId,
    string DeliveryMode,
    string Status,
    bool IsSuccess,
    bool RequireForceChange,
    string DetailText,
    string TimeDisplay)
{
    public bool IsFailed => !IsSuccess;
    public string StatusLabel => LocalizationService.Current.Text(IsSuccess ? "Succeeded" : "Failed");
    public string ForceChangeLabel => LocalizationService.Current.Text(RequireForceChange ? "Force change" : "No force change");
    public string SummaryLine => string.Join(" · ", new[]
    {
        string.IsNullOrWhiteSpace(NodeId) ? NetworkId : $"{NetworkId}/{NodeId}",
        DisplayFormatters.PasswordDeliveryModeLabel(DeliveryMode),
        ForceChangeLabel,
        TimeDisplay
    }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public bool HasDetail => !string.IsNullOrWhiteSpace(DetailText);

    public static PasswordResetRecordRow From(PasswordResetRecord record)
    {
        var ok = string.Equals(record.Status, "success", StringComparison.OrdinalIgnoreCase);
        var detail = string.Join(" · ", new[] { record.ErrorCode, record.Message }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var time = record.CompletedAt != default ? record.CompletedAt : record.CreatedAt;
        return new PasswordResetRecordRow(
            record.Id,
            record.PlayerName,
            record.NetworkId,
            record.NodeId,
            record.DeliveryMode,
            record.Status,
            ok,
            record.RequireForceChange,
            detail,
            DisplayFormatters.FormatTimestamp(time, includeSeconds: true));
    }
}

public sealed record PlayerRecoveryEmailRow(
    string NetworkId,
    string PlayerName,
    string Email,
    string UpdatedDisplay)
{
    public static PlayerRecoveryEmailRow From(PlayerRecoveryEmail item) =>
        new(item.NetworkId, item.PlayerName, item.Email, DisplayFormatters.FormatTimestamp(item.UpdatedAt));
}
