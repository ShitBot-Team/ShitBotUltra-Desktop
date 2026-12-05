using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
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
    public Visibility OnlineVisibility => Online ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OfflineVisibility => Online ? Visibility.Collapsed : Visibility.Visible;
    public string Played => DisplayFormatters.FormatDuration(TotalSeconds);
    public string LastSeenDisplay => DisplayFormatters.FormatTimestamp(LastSeen);
    public string ServerDisplay => string.IsNullOrWhiteSpace(ServerName) ? (string.IsNullOrWhiteSpace(NodeId) ? "—" : NodeId) : ServerName;
}
public sealed record InventoryItemRow(string SlotLabel, string DisplayName, string CountText, bool IsEmpty)
{
    public Visibility CountVisibility => !IsEmpty && !string.IsNullOrEmpty(CountText) ? Visibility.Visible : Visibility.Collapsed;
}
public sealed record BindingListRow(string NetworkId, string Name, string Uuid, string OwnerPlatform, string OwnerScope, string OwnerId, string CreatedAt)
{
    public string Avatar => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public bool IsBound => OwnerId.Length != 0;
    public string KindLabel => LocalizationService.Current.Text(IsBound ? "Bound" : "Whitelist only");
    public Visibility BoundVisibility => IsBound ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WhitelistVisibility => IsBound ? Visibility.Collapsed : Visibility.Visible;
    public string Owner => DisplayFormatters.FormatOwner(OwnerPlatform, OwnerScope, OwnerId);
    public string ScopeHint => IsBound && OwnerScope.Length != 0 && OwnerScope != "global" ? $"AppID: {OwnerScope}" : "";
    public Visibility ScopeVisibility => string.IsNullOrEmpty(ScopeHint) ? Visibility.Collapsed : Visibility.Visible;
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
    public Visibility HealthyVisibility => AllNodesOnline ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WarningVisibility => AllNodesOnline ? Visibility.Collapsed : Visibility.Visible;
}
public partial class GrantChoice : ObservableObject
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string NetworkId { get; init; } = "";
    [ObservableProperty] private bool selected;
}
