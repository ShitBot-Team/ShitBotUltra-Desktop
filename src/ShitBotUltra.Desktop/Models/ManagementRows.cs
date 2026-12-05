using CommunityToolkit.Mvvm.ComponentModel;

namespace shitbotteam.ultra.desktop.Models;

public sealed record ManagementNode(string Id, string ServerId);
public sealed record ManagementNetwork(string Id, string IdentityMode, ManagementNode[] Nodes, string[] Routes)
{
    public string Label => Id + " · " + IdentityMode;
}
public sealed record PlayerListRow(string Name, string Uuid, bool Online, string NodeId, long TotalSeconds, string LastSeen)
{
    public string State => Online ? Services.LocalizationService.Current.Text("Online") : Services.LocalizationService.Current.Text("Offline");
    public string Played => TimeSpan.FromSeconds(Math.Max(0, TotalSeconds)).ToString(@"d\.hh\:mm");
}
public sealed record BindingListRow(string NetworkId, string Name, string Uuid, string OwnerPlatform, string OwnerScope, string OwnerId, string CreatedAt)
{
    public bool IsBound => OwnerId.Length != 0;
    public string Owner => IsBound ? OwnerPlatform + " / " + OwnerScope + " / " + OwnerId : Services.LocalizationService.Current.Text("Whitelist without an account");
}
public sealed record IdentityOption(string Id, string Text)
{
    public string Label => Services.LocalizationService.Current.Text(Text);
}
public sealed record ActionOption(string Id, string Text, bool ChangesState)
{
    public string Label => Services.LocalizationService.Current.Text(Text);
}
public sealed record ActionNode(string Id, string NetworkId, string ServerId, string IdentityMode, string[] Actions)
{
    public string Label => Id + " · " + NetworkId + " / " + ServerId;
}
public partial class GrantChoice : ObservableObject
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string NetworkId { get; init; } = "";
    [ObservableProperty] private bool selected;
}
