using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public partial class GroupsViewModel : ManagementViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedGroup))]
    [NotifyPropertyChangedFor(nameof(SelectedGroupSummary))]
    [NotifyPropertyChangedFor(nameof(SelectedGroupPolicySummary))]
    private ServerGroupDetail? selectedGroup;

    [ObservableProperty] private BlacklistEntry? selectedBlacklist;
    [ObservableProperty] private string blacklistPlayerName = "";
    [ObservableProperty] private string blacklistPlayerUuid = "";
    [ObservableProperty] private string blacklistReason = "";
    [ObservableProperty] private bool blacklistKick = true;

    [ObservableProperty] private string simCommand = "";
    [ObservableProperty] private string simNodeId = "";
    [ObservableProperty] private string simRouteId = "";
    [ObservableProperty] private string simUserId = "10001";
    [ObservableProperty] private string simRole = "member";
    [ObservableProperty] private string simArgs = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSimResult))]
    private string simResultText = "";

    public ObservableCollection<ServerGroupDetail> Groups { get; } = [];
    public ObservableCollection<BlacklistEntry> Blacklist { get; } = [];
    public ObservableCollection<CommandDiagnostic> Diagnostics { get; } = [];
    public event Action? GroupsReloaded;
    public IdentityOption[] RoleChoices { get; } =
    [
        new("member", "Member"),
        new("moderator", "Administrator"),
        new("owner", "Group owner")
    ];

    public bool HasSelectedGroup => SelectedGroup is not null;
    public bool HasBlacklist => Blacklist.Count > 0;
    public bool NoBlacklist => Blacklist.Count == 0;
    public bool HasDiagnostics => Diagnostics.Count > 0;
    public bool NoDiagnostics => Diagnostics.Count == 0;
    public bool HasSimResult => !string.IsNullOrWhiteSpace(SimResultText);

    public string SelectedGroupSummary => SelectedGroup?.SummaryLine ?? string.Empty;
    public string SelectedGroupPolicySummary
    {
        get
        {
            if (SelectedGroup is null) return string.Empty;
            var b = SelectedGroup.Binding;
            return LocalizationService.Current.IsChinese
                ? $"绑定上限 {b.MaxPlayersPerIdentity} 人 · 验证码 {b.CodeTtlSeconds}s · 最多尝试 {b.MaxAttempts} 次/{b.AttemptWindowSeconds}s · 解绑踢出：{(b.KickOnUnbind ? "是" : "否")}"
                : $"Max {b.MaxPlayersPerIdentity}/account · Code {b.CodeTtlSeconds}s · {b.MaxAttempts} tries/{b.AttemptWindowSeconds}s · Kick on unbind: {(b.KickOnUnbind ? "Yes" : "No")}";
        }
    }

    public GroupsViewModel(CoreApiClient api) : base(api)
    {
        LocalizationService.Current.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(SelectedGroupSummary));
            OnPropertyChanged(nameof(SelectedGroupPolicySummary));
        };
    }

    partial void OnSelectedGroupChanged(ServerGroupDetail? value)
    {
        Blacklist.Clear();
        Diagnostics.Clear();
        SimResultText = "";
        NotifyCollectionFlags();
        if (value is not null && Session == Api.ConnectionVersion && Api.IsAuthenticated)
        {
            SimNodeId = value.Nodes.FirstOrDefault()?.Id ?? "";
            _ = LoadGroupWorkspaceAsync(value.Id);
        }
    }

    public Task RefreshAsync(string? preferredGroupId = null) => RunAsync(async () =>
    {
        var session = Api.ConnectionVersion;
        var res = await Api.GetGroupsAsync();
        var previousId = !string.IsNullOrEmpty(preferredGroupId)
            ? preferredGroupId
            : (Session == session ? SelectedGroup?.Id : null);
        Groups.Clear();
        foreach (var item in res.Items) Groups.Add(item);
        Session = session;
        SelectedGroup = Groups.FirstOrDefault(g => g.Id == previousId) ?? Groups.FirstOrDefault();
        if (SelectedGroup is not null) await LoadGroupWorkspaceCoreAsync(SelectedGroup.Id);
        GroupsReloaded?.Invoke();
        StatusMessage = LocalizationService.Current.Text("Server groups and isolation policies loaded.");
    });

    private async Task LoadGroupWorkspaceAsync(string groupId) => await RunAsync(async () =>
    {
        RequireCurrent();
        await LoadGroupWorkspaceCoreAsync(groupId);
    });

    private async Task LoadGroupWorkspaceCoreAsync(string groupId)
    {
        var bl = await Api.ListBlacklistAsync(groupId, 100, 0);
        Blacklist.Clear();
        foreach (var item in bl.Items) Blacklist.Add(item);

        var diag = await Api.DiagnoseGroupCommandsAsync(groupId);
        Diagnostics.Clear();
        foreach (var item in diag.Items) Diagnostics.Add(item);
        NotifyCollectionFlags();
    }

    public Task AddBlacklistAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        var group = SelectedGroup ?? throw new InvalidOperationException("Select a server group first.");
        var name = BlacklistPlayerName.Trim();
        if (string.IsNullOrEmpty(name)) throw new InvalidDataException("Enter a player name for the group blacklist.");
        await Api.AddBlacklistAsync(group.Id, new BlacklistAddRequest(name, BlacklistPlayerUuid.Trim(), BlacklistReason.Trim(), BlacklistKick));
        BlacklistPlayerName = "";
        BlacklistPlayerUuid = "";
        BlacklistReason = "";
        await LoadGroupWorkspaceCoreAsync(group.Id);
        StatusMessage = LocalizationService.Current.Text("Blacklist entry added to group.");
    });

    public Task RemoveBlacklistAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        var group = SelectedGroup ?? throw new InvalidOperationException("Select a server group first.");
        var entry = SelectedBlacklist ?? throw new InvalidOperationException("Select a blacklist entry first.");
        await Api.RemoveBlacklistAsync(group.Id, entry.PlayerName);
        await LoadGroupWorkspaceCoreAsync(group.Id);
        StatusMessage = LocalizationService.Current.Text("Blacklist entry removed.");
    });

    public Task SimulateCommandAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        var group = SelectedGroup ?? throw new InvalidOperationException("Select a server group first.");
        var cmd = SimCommand.Trim().TrimStart('/');
        if (string.IsNullOrEmpty(cmd)) throw new InvalidDataException("Enter a command name to simulate.");
        var args = SimArgs.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var res = await Api.SimulateGroupCommandAsync(group.Id, new CommandSimulationRequest(
            cmd, SimNodeId.Trim(), SimRouteId.Trim(), SimUserId.Trim(), SimRole, args));
        var zh = LocalizationService.Current.IsChinese;
        SimResultText = res.Allowed
            ? (zh ? $"允许执行 · 节点路由 {res.RouteId} · 渲染命令: /{res.Rendered}" : $"Allowed · route {res.RouteId} · /{res.Rendered}")
            : (zh ? $"已拦截/未匹配 · 原因: {res.Reason}" : $"Denied · {res.Reason}");
        StatusMessage = SimResultText;
    });

    private void NotifyCollectionFlags()
    {
        OnPropertyChanged(nameof(HasBlacklist));
        OnPropertyChanged(nameof(NoBlacklist));
        OnPropertyChanged(nameof(HasDiagnostics));
        OnPropertyChanged(nameof(NoDiagnostics));
    }
}
