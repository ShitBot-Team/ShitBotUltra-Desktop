using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class GroupMasterEntry : ObservableObject
{
    public string Id { get; init; } = "";
    [ObservableProperty] private string title = "";
    [ObservableProperty] private string subtitle = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasBadge))] private string badgeText = "";
    public bool HasBadge => !string.IsNullOrEmpty(BadgeText);
    public bool IsDraftOnly { get; set; }
    public bool IsLiveOnly { get; set; }
    public ServerGroupDetail? LiveGroup { get; set; }
    public ConfigurationRecordRow? DraftRow { get; set; }
}

public sealed partial class GroupsPage : UserControl, IDraftPage
{
    private static readonly ConfigurationField IdentityModeField =
        new("identity_mode", "Player identity mode", ConfigurationFieldKind.Choice, DefaultValue: "offline");

    private static readonly ConfigurationField WhitelistField =
        new("whitelist_enabled", "Enable whitelist for this group", ConfigurationFieldKind.Boolean);

    private readonly SectionsViewModel _sections;
    private readonly ObservableCollection<GroupMasterEntry> _masterEntries = [];
    private bool _loadedOnce;
    private bool _loaded;
    private bool _subscribed;
    private bool _syncingMasterSelection;
    private bool _renderingPolicy;
    private bool _editingPolicyInline;
    private bool _handlingGroupAction;
    private string _activeTab = "blacklist";
    private string? _selectedGroupId;
    private ConfigurationRecordRow? _selectedDraftRow;
    private ServerGroupDetail? _selectedLiveGroup;
    private JsonObject? _policyRenderedRecord;
    private bool _policyRenderedIsChinese;

    public LocalizationService I18n => LocalizationService.Current;
    public GroupsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public GroupsPage(GroupsViewModel viewModel, SectionsViewModel sections)
    {
        ViewModel = viewModel;
        _sections = sections;
        DataContext = ViewModel;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;
        GroupMasterList.ItemsSource = _masterEntries;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _loaded = true;
        _sections.SelectedSection = "server_groups";
        if (!_subscribed)
        {
            _sections.DraftChanged += OnSectionsDraftChanged;
            _sections.ConfigurationSaved += OnSectionsConfigurationSaved;
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ViewModel.GroupsReloaded += OnGroupsReloaded;
            I18n.LanguageChanged += OnLanguageChanged;
            _subscribed = true;
        }

        SyncStatusBanner();
        SyncTabState();

        await _sections.EnsureLoadedAsync();
        if (!_loaded) return;
        if (ViewModel.IsConnected && (!_loadedOnce || ViewModel.Groups.Count == 0))
        {
            _loadedOnce = true;
            await ViewModel.RefreshAsync();
        }
        if (!_loaded) return;

        RebuildGroupList();
        RenderPolicyEditor(force: true);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _loaded = false;
        _policyRenderedRecord = null;
        if (!_subscribed) return;
        _sections.DraftChanged -= OnSectionsDraftChanged;
        _sections.ConfigurationSaved -= OnSectionsConfigurationSaved;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.GroupsReloaded -= OnGroupsReloaded;
        I18n.LanguageChanged -= OnLanguageChanged;
        _subscribed = false;
    }

    private async void OnSectionsConfigurationSaved()
    {
        if (!_loaded || !ViewModel.IsConnected || _handlingGroupAction) return;
        var committedKey = _sections.ConsumeLastCommittedRecordKey();
        var preferredId = !string.IsNullOrEmpty(committedKey)
            && _sections.GetCollectionRows("server_groups").Any(r => string.Equals(r.Data["id"]?.ToString(), committedKey, StringComparison.Ordinal))
            ? committedKey
            : _selectedGroupId;
        if (!string.IsNullOrEmpty(preferredId))
            _selectedGroupId = preferredId;
        await ViewModel.RefreshAsync(preferredId);
    }

    private void OnGroupsReloaded()
    {
        RebuildGroupList();
        RenderPolicyEditor(force: true);
    }

    private void OnLanguageChanged()
    {
        SyncStatusBanner();
        SyncDraftOnlyNotice();
        RebuildGroupList();
        RenderPolicyEditor(force: true);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(GroupsViewModel.StatusMessage))
            SyncStatusBanner();
        if (e.PropertyName == nameof(GroupsViewModel.SelectedGroup) && !ViewModel.IsBusy)
            RebuildGroupList();
    }

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.HasDocument)
                or nameof(SectionsViewModel.HasAdvancedDraft)
                or nameof(SectionsViewModel.IsLiveHttpMode))
        {
            SyncDraftOnlyNotice();
            RebuildGroupList();
            RenderPolicyEditor(force: true);
        }
    }

    private void OnSectionsDraftChanged()
    {
        RebuildGroupList();
        if (!_editingPolicyInline)
            RenderPolicyEditor(force: true);
    }

    private void SyncStatusBanner()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
    }

    private void OnTabChipClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tab }) return;
        _activeTab = tab;
        SyncTabState();
    }

    private void SyncTabState()
    {
        TabBlacklistChip.Classes.Set("ultra-chip-active", _activeTab == "blacklist");
        TabPolicyChip.Classes.Set("ultra-chip-active", _activeTab == "policy");
        TabCommandsChip.Classes.Set("ultra-chip-active", _activeTab == "commands");

        BlacklistTabPanel.IsVisible = _activeTab == "blacklist";
        PolicyTabPanel.IsVisible = _activeTab == "policy";
        CommandsTabPanel.IsVisible = _activeTab == "commands";

        SyncDraftOnlyNotice();
    }

    private void SyncDraftOnlyNotice()
    {
        var show = _activeTab is "blacklist" or "commands"
            && _selectedDraftRow is not null
            && _selectedLiveGroup is null;
        DraftOnlyNotice.IsVisible = show;
        if (show)
        {
            DraftOnlyNoticeText.Text = I18n.Text(_sections.IsLiveHttpMode
                ? "This group is not yet loaded in the live runtime snapshot. Click Refresh to sync."
                : "Core is currently offline. Connect or start Core to manage this group's live blacklist and commands.");
        }
    }

    private void RebuildGroupList()
    {
        if (!_loaded) return;

        var draftRows = _sections.GetCollectionRows("server_groups");
        var liveGroups = ViewModel.Groups.ToList();
        var liveById = new Dictionary<string, ServerGroupDetail>(StringComparer.Ordinal);
        foreach (var group in liveGroups)
        {
            if (!string.IsNullOrEmpty(group.Id))
                liveById.TryAdd(group.Id, group);
        }
        var draftIds = new HashSet<string>(StringComparer.Ordinal);

        var nextEntries = new List<GroupMasterEntry>();
        foreach (var row in draftRows)
        {
            var id = row.Data["id"]?.ToString() ?? "";
            if (string.IsNullOrEmpty(id)) continue;
            draftIds.Add(id);
            liveById.TryGetValue(id, out var live);

            var name = row.Data["name"]?.ToString() ?? "";
            var title = string.IsNullOrWhiteSpace(name) || string.Equals(name, id, StringComparison.Ordinal)
                ? id
                : $"{name} ({id})";
            var subtitle = live?.SummaryLine ?? row.Subtitle;
            var badge = live is null
                ? I18n.Text(row.Persisted ? "Saved only" : "Draft")
                : row.StateBadge;

            nextEntries.Add(new GroupMasterEntry
            {
                Id = id,
                Title = title,
                Subtitle = subtitle,
                BadgeText = badge,
                IsDraftOnly = live is null,
                IsLiveOnly = false,
                LiveGroup = live,
                DraftRow = row
            });
        }

        foreach (var live in liveGroups)
        {
            if (draftIds.Contains(live.Id)) continue;
            nextEntries.Add(new GroupMasterEntry
            {
                Id = live.Id,
                Title = live.Label,
                Subtitle = live.SummaryLine,
                BadgeText = I18n.Text("Live"),
                IsDraftOnly = false,
                IsLiveOnly = true,
                LiveGroup = live,
                DraftRow = null
            });
        }

        _syncingMasterSelection = true;
        try
        {
            var sameShape = _masterEntries.Count == nextEntries.Count
                && _masterEntries.Zip(nextEntries, (a, b) => string.Equals(a.Id, b.Id, StringComparison.Ordinal)).All(eq => eq);

            if (sameShape)
            {
                for (var i = 0; i < nextEntries.Count; i++)
                {
                    var cur = _masterEntries[i];
                    var upd = nextEntries[i];
                    cur.Title = upd.Title;
                    cur.Subtitle = upd.Subtitle;
                    cur.BadgeText = upd.BadgeText;
                    cur.IsDraftOnly = upd.IsDraftOnly;
                    cur.IsLiveOnly = upd.IsLiveOnly;
                    cur.LiveGroup = upd.LiveGroup;
                    cur.DraftRow = upd.DraftRow;
                }
            }
            else
            {
                _masterEntries.Clear();
                foreach (var entry in nextEntries) _masterEntries.Add(entry);
            }

            if (string.IsNullOrEmpty(_selectedGroupId) && ViewModel.SelectedGroup is not null)
                _selectedGroupId = ViewModel.SelectedGroup.Id;

            var selected = (!string.IsNullOrEmpty(_selectedGroupId)
                ? _masterEntries.FirstOrDefault(item => string.Equals(item.Id, _selectedGroupId, StringComparison.Ordinal))
                : null) ?? _masterEntries.FirstOrDefault();

            GroupMasterList.SelectedItem = selected;
            ApplySelectedMasterEntry(selected, updateViewModelSelection: true);
        }
        finally
        {
            _syncingMasterSelection = false;
        }
    }

    private void OnMasterGroupSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingMasterSelection) return;
        var entry = GroupMasterList.SelectedItem as GroupMasterEntry;
        ApplySelectedMasterEntry(entry, updateViewModelSelection: true);
        RenderPolicyEditor(force: true);
    }

    private void ApplySelectedMasterEntry(GroupMasterEntry? entry, bool updateViewModelSelection)
    {
        _selectedGroupId = entry?.Id;
        _selectedDraftRow = entry?.DraftRow;
        _selectedLiveGroup = entry?.LiveGroup;

        EditGroupButton.IsEnabled = _selectedDraftRow is not null;
        RemoveGroupButton.IsEnabled = _selectedDraftRow is not null;
        SyncDraftOnlyNotice();

        if (updateViewModelSelection)
        {
            if (_selectedLiveGroup is not null)
            {
                if (!ReferenceEquals(ViewModel.SelectedGroup, _selectedLiveGroup))
                    ViewModel.SelectedGroup = _selectedLiveGroup;
            }
            else if (ViewModel.SelectedGroup is not null)
            {
                ViewModel.SelectedGroup = null;
            }
        }
    }

    private async void OnMasterGroupDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual v && v.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null && _selectedDraftRow is not null)
            await OpenGroupModalAsync(_selectedDraftRow);
    }

    private async void OnRefreshClicked(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnAddBlacklistClicked(object? sender, RoutedEventArgs e) => await ViewModel.AddBlacklistAsync();
    private async void OnRemoveBlacklistClicked(object? sender, RoutedEventArgs e) => await ViewModel.RemoveBlacklistAsync();
    private async void OnSimulateClicked(object? sender, RoutedEventArgs e) => await ViewModel.SimulateCommandAsync();

    private async void OnNewGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (!await EnsureSectionEditableAsync()) return;
        var existingIds = _sections.GetCollectionRows("server_groups")
            .Select(r => r.Data["id"]?.ToString() ?? "")
            .ToHashSet(StringComparer.Ordinal);

        _handlingGroupAction = true;
        try
        {
            if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "server_groups", null))
            {
                var committed = _sections.ConsumeLastCommittedRecordKey();
                if (!string.IsNullOrEmpty(committed))
                    _selectedGroupId = committed;
                else
                {
                    var created = _sections.GetCollectionRows("server_groups")
                        .FirstOrDefault(r => !existingIds.Contains(r.Data["id"]?.ToString() ?? ""));
                    if (created is not null)
                        _selectedGroupId = created.Data["id"]?.ToString();
                }
                if (ViewModel.IsConnected)
                    await ViewModel.RefreshAsync(_selectedGroupId);
                RebuildGroupList();
                RenderPolicyEditor(force: true);
            }
        }
        finally
        {
            _handlingGroupAction = false;
        }
    }

    private async void OnEditGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (_selectedDraftRow is not null)
            await OpenGroupModalAsync(_selectedDraftRow);
    }

    private async void OnRemoveGroupClicked(object? sender, RoutedEventArgs e)
    {
        if (_selectedDraftRow is null) return;
        if (_sections.HasAdvancedDraft)
        {
            _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
            return;
        }
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Remove the selected record?"),
            I18n.Text("This removes the record immediately. Core rejects deletion if another record still references it."),
            I18n.Text("Remove"),
            I18n.Text("Cancel")))
        {
            var removedId = _selectedGroupId;
            _handlingGroupAction = true;
            try
            {
                if (await _sections.RemoveRecordAndSaveWithResultAsync("server_groups", _selectedDraftRow))
                {
                    _sections.ConsumeLastCommittedRecordKey();
                    if (_selectedGroupId == removedId) _selectedGroupId = null;
                    if (ViewModel.IsConnected)
                        await ViewModel.RefreshAsync(_selectedGroupId);
                    RebuildGroupList();
                    RenderPolicyEditor(force: true);
                }
            }
            finally
            {
                _handlingGroupAction = false;
            }
        }
    }

    private async Task OpenGroupModalAsync(ConfigurationRecordRow row)
    {
        if (!await EnsureSectionEditableAsync()) return;
        _handlingGroupAction = true;
        try
        {
            if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "server_groups", row))
            {
                var committed = _sections.ConsumeLastCommittedRecordKey();
                if (!string.IsNullOrEmpty(committed))
                    _selectedGroupId = committed;
                if (ViewModel.IsConnected)
                    await ViewModel.RefreshAsync(_selectedGroupId);
                RebuildGroupList();
                RenderPolicyEditor(force: true);
            }
        }
        finally
        {
            _handlingGroupAction = false;
        }
    }

    private async Task<bool> EnsureSectionEditableAsync()
    {
        if (!_sections.HasDocument || !_sections.IsCurrentSession)
        {
            await _sections.EnsureLoadedAsync();
            if (!_sections.HasDocument)
            {
                _sections.ReportError("Load configuration for the current Core connection first.");
                return false;
            }
        }
        if (_sections.HasAdvancedDraft)
        {
            _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
            return false;
        }
        return true;
    }

    private void RenderPolicyEditor(bool force = false)
    {
        if (!_loaded) return;
        var row = _selectedDraftRow;
        if (!force
            && ReferenceEquals(_policyRenderedRecord, row?.Data)
            && _policyRenderedIsChinese == I18n.IsChinese)
        {
            return;
        }

        _renderingPolicy = true;
        try
        {
            _policyRenderedRecord = row?.Data;
            _policyRenderedIsChinese = I18n.IsChinese;
            PolicyContentHost.Children.Clear();

            if (!_sections.HasDocument)
            {
                PolicyGroupIdBadge.IsVisible = false;
                var loading = new TextBlock { Text = I18n.Text("Loading configuration...") };
                loading.Classes.Add("ultra-muted");
                PolicyContentHost.Children.Add(loading);
                return;
            }

            if (row is null)
            {
                if (_selectedLiveGroup is { } live)
                {
                    PolicyGroupIdBadge.IsVisible = true;
                    PolicyGroupIdText.Text = live.Id;

                    var info = new TextBlock
                    {
                        Text = I18n.Text("This network group currently uses default settings without an explicit entry in server_groups. Create a draft policy override to customize its identity mode, whitelist, and binding rules."),
                        TextWrapping = TextWrapping.Wrap
                    };
                    info.Classes.Add("ultra-muted");

                    var createBtn = new Button
                    {
                        Content = I18n.Text("+ Create group policy"),
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    createBtn.Classes.Add("ultra-primary");
                    createBtn.Click += async (_, _) =>
                    {
                        if (!await EnsureSectionEditableAsync()) return;
                        var template = new JsonObject
                        {
                            ["id"] = live.Id,
                            ["name"] = live.Name ?? "",
                            ["identity_mode"] = string.IsNullOrWhiteSpace(live.IdentityMode) ? "offline" : live.IdentityMode,
                            ["whitelist_enabled"] = live.WhitelistEnabled,
                            ["binding"] = new JsonObject
                            {
                                ["enabled"] = live.Binding.Enabled,
                                ["code_ttl_seconds"] = live.Binding.CodeTtlSeconds > 0 ? live.Binding.CodeTtlSeconds : 300,
                                ["max_attempts"] = live.Binding.MaxAttempts > 0 ? live.Binding.MaxAttempts : 5,
                                ["attempt_window_seconds"] = live.Binding.AttemptWindowSeconds > 0 ? live.Binding.AttemptWindowSeconds : 600,
                                ["max_players_per_identity"] = live.Binding.MaxPlayersPerIdentity > 0 ? live.Binding.MaxPlayersPerIdentity : 3,
                                ["kick_on_unbind"] = live.Binding.KickOnUnbind
                            },
                            ["notes"] = live.Notes ?? ""
                        };
                        _selectedGroupId = live.Id;
                        _sections.AddRecordTo("server_groups", template);
                        RebuildGroupList();
                        RenderPolicyEditor(force: true);
                    };

                    var box = new StackPanel { Spacing = 10 };
                    box.Children.Add(info);
                    box.Children.Add(createBtn);
                    var subcard = new Border { Child = box };
                    subcard.Classes.Add("ultra-subcard");
                    PolicyContentHost.Children.Add(subcard);
                }
                else
                {
                    PolicyGroupIdBadge.IsVisible = false;
                    var empty = new TextBlock
                    {
                        Text = I18n.Text("Select or create a server group on the left to edit its policy."),
                        TextWrapping = TextWrapping.Wrap
                    };
                    empty.Classes.Add("ultra-muted");
                    PolicyContentHost.Children.Add(empty);
                }
                return;
            }

            var groupId = row.Data["id"]?.ToString() ?? "";
            PolicyGroupIdBadge.IsVisible = !string.IsNullOrEmpty(groupId);
            PolicyGroupIdText.Text = groupId;

            if (_sections.HasAdvancedDraft)
            {
                var warn = new TextBlock
                {
                    Text = I18n.Text("Apply or discard the advanced JSON draft before editing forms."),
                    TextWrapping = TextWrapping.Wrap
                };
                warn.Bind(TextBlock.ForegroundProperty, warn.GetResourceObservable("UltraWarningBrush"));
                PolicyContentHost.Children.Add(warn);
            }

            var formContainer = new StackPanel
            {
                Spacing = 14,
                IsEnabled = !_sections.HasAdvancedDraft && _sections.IsCurrentSession
            };

            // Identity mode segmented pills
            var currentMode = SectionsViewModel.ReadFieldValue(row.Data, IdentityModeField);
            if (string.IsNullOrWhiteSpace(currentMode)) currentMode = "offline";

            var modeSection = new StackPanel { Spacing = 6 };
            modeSection.Children.Add(new TextBlock
            {
                Text = I18n.Text("Player identity mode"),
                FontWeight = FontWeight.SemiBold,
                FontSize = 12
            });

            var modePillsPanel = new WrapPanel { Orientation = Orientation.Horizontal };
            var modeButtons = new List<(string Value, Button Button)>();
            (string Value, string Label)[] modes =
            [
                ("online", "Online verification"),
                ("forwarded", "Proxy forwarded"),
                ("offline", "Offline mode")
            ];
            foreach (var mode in modes)
            {
                var btn = new Button
                {
                    Content = I18n.Text(mode.Label),
                    Margin = new Thickness(0, 0, 8, 4)
                };
                btn.Classes.Add("ultra-chip");
                btn.Classes.Set("ultra-chip-active", string.Equals(currentMode, mode.Value, StringComparison.Ordinal));
                btn.Click += (_, _) =>
                {
                    if (_renderingPolicy) return;
                    _editingPolicyInline = true;
                    try
                    {
                        _sections.SetSectionField("server_groups", row.Data, IdentityModeField, mode.Value);
                        var actual = SectionsViewModel.ReadFieldValue(row.Data, IdentityModeField);
                        foreach (var pair in modeButtons)
                            pair.Button.Classes.Set("ultra-chip-active", string.Equals(pair.Value, actual, StringComparison.Ordinal));
                    }
                    finally
                    {
                        _editingPolicyInline = false;
                    }
                };
                modeButtons.Add((mode.Value, btn));
                modePillsPanel.Children.Add(btn);
            }
            modeSection.Children.Add(modePillsPanel);
            formContainer.Children.Add(modeSection);

            // Whitelist switch
            var whitelistChecked = SectionsViewModel.ReadFieldChecked(row.Data, WhitelistField);
            var whitelistToggle = new ToggleSwitch
            {
                Content = I18n.Text("Enable whitelist for this group"),
                OnContent = "",
                OffContent = "",
                IsChecked = whitelistChecked
            };
            whitelistToggle.IsCheckedChanged += (_, _) =>
            {
                if (_renderingPolicy) return;
                var desired = whitelistToggle.IsChecked == true;
                var current = SectionsViewModel.ReadFieldChecked(row.Data, WhitelistField);
                if (desired == current) return;
                _editingPolicyInline = true;
                try
                {
                    if (!_sections.ToggleBoolean("server_groups", row.Data, "whitelist_enabled"))
                    {
                        _renderingPolicy = true;
                        try { whitelistToggle.IsChecked = current; }
                        finally { _renderingPolicy = false; }
                    }
                }
                finally
                {
                    _editingPolicyInline = false;
                }
            };
            formContainer.Children.Add(whitelistToggle);

            // Remaining fields via RecordEditorDialog.CreateFieldControl
            var fields = _sections.GetFields("server_groups", row.Data, row.Persisted)
                .Where(f => f.Path is not ("id" or "identity_mode" or "whitelist_enabled"))
                .ToList();

            var fieldsGrid = new Grid { ColumnSpacing = 14, RowSpacing = 12 };
            fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            fieldsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            for (var index = 0; index < fields.Count; index++)
            {
                if (index % 2 == 0)
                    fieldsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var control = RecordEditorDialog.CreateFieldControl(
                    I18n,
                    row.Data,
                    fields[index],
                    () => _renderingPolicy,
                    (field, value) =>
                    {
                        _editingPolicyInline = true;
                        try
                        {
                            if (_sections.SetSectionField("server_groups", row.Data, field, value))
                                RenderPolicyEditor(force: true);
                        }
                        finally
                        {
                            _editingPolicyInline = false;
                        }
                    },
                    () => RenderPolicyEditor(force: true));

                Grid.SetColumn(control, index % 2);
                Grid.SetRow(control, index / 2);
                fieldsGrid.Children.Add(control);
            }

            formContainer.Children.Add(fieldsGrid);

            var saveHint = new TextBlock
            {
                Text = I18n.Text("Policy edits apply immediately once you click Save in the toolbar above."),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            saveHint.Classes.Add("ultra-muted");
            formContainer.Children.Add(saveHint);

            PolicyContentHost.Children.Add(formContainer);
        }
        finally
        {
            _renderingPolicy = false;
        }
    }
}
