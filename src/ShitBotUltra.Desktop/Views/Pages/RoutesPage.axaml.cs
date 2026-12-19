using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Controls;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class RoutesPage : UserControl, IDraftPage
{
    private static readonly ConfigurationField NodeIdsField =
        new("node_ids", "Target nodes", ConfigurationFieldKind.Choices);

    private static readonly ConfigurationField ToGameField =
        new("to_game", "Forward bot -> game", ConfigurationFieldKind.Boolean);

    private static readonly ConfigurationField ToBotField =
        new("to_bot", "Forward game -> bot", ConfigurationFieldKind.Boolean);

    private static readonly ConfigurationField CommandsField =
        new("commands", "Allow commands", ConfigurationFieldKind.Boolean);

    private static readonly ConfigurationField NotificationsField =
        new("notifications", "Notifications", ConfigurationFieldKind.Boolean);

    private readonly SectionsViewModel _sections;
    private string _adapterFilter = "";
    private bool _loaded;
    private bool _subscribed;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public RoutesPage(SectionsViewModel sections)
    {
        _sections = sections;
        DataContext = _sections;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _loaded = true;
        _sections.SelectedSection = "routes";
        if (!_subscribed)
        {
            _sections.DraftChanged += OnStateChanged;
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            I18n.LanguageChanged += OnStateChanged;
            _subscribed = true;
        }

        await _sections.EnsureLoadedAsync();
        if (_loaded) RebuildView();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _loaded = false;
        if (!_subscribed) return;
        _sections.DraftChanged -= OnStateChanged;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        I18n.LanguageChanged -= OnStateChanged;
        _subscribed = false;
    }

    private void OnStateChanged() => RebuildView();

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.HasDocument) or nameof(SectionsViewModel.IsBusy))
        {
            RebuildView();
        }
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => RebuildCards();

    private async void OnAddRouteClicked(object? sender, RoutedEventArgs e) => await OpenEditorAsync(null);

    private async void OnDiscoverClicked(object? sender, RoutedEventArgs e)
    {
        if (!await EnsureFormEditableAsync()) return;

        var picked = await ConversationPickerDialog.ShowAsync(ModalDialog.RequireOwner(), _sections);
        if (picked is null) return;

        try
        {
            var draft = _sections.CreateModalDraft("routes");
            _sections.ApplyConversation(draft, picked);
            await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "routes", null, draft);
            RebuildView();
        }
        catch (Exception ex)
        {
            _sections.ReportError(ex.Message);
        }
    }

    private async Task<bool> EnsureFormEditableAsync()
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

    private async Task OpenEditorAsync(ConfigurationRecordRow? row)
    {
        if (!await EnsureFormEditableAsync()) return;
        if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "routes", row))
            RebuildView();
    }

    private void RebuildView()
    {
        if (!_loaded) return;
        RebuildAdapterChips();
        RebuildCards();
    }

    private void RebuildAdapterChips()
    {
        AdapterChipsHost.Children.Clear();

        var adapterIds = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var conn in _sections.GetCollectionRows("connections"))
        {
            var id = conn.Data["id"]?.ToString() ?? "";
            if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                adapterIds.Add(id);
        }
        foreach (var route in _sections.GetCollectionRows("routes"))
        {
            var connId = route.Data["connection_id"]?.ToString() ?? "";
            if (!string.IsNullOrWhiteSpace(connId) && seen.Add(connId))
                adapterIds.Add(connId);
        }

        if (!string.IsNullOrEmpty(_adapterFilter) && !seen.Contains(_adapterFilter))
            _adapterFilter = "";

        AdapterChipsHost.Children.Add(CreateAdapterFilterChip(I18n.Text("All adapters"), ""));
        foreach (var adapterId in adapterIds)
            AdapterChipsHost.Children.Add(CreateAdapterFilterChip(adapterId, adapterId));
    }

    private Button CreateAdapterFilterChip(string label, string filterValue)
    {
        var active = string.Equals(_adapterFilter, filterValue, StringComparison.Ordinal);
        var chip = new Button
        {
            Content = label,
            Margin = new Thickness(0, 0, 8, 6)
        };
        chip.Classes.Add("ultra-chip");
        chip.Classes.Set("ultra-chip-active", active);
        chip.Click += (_, _) =>
        {
            _adapterFilter = filterValue;
            RebuildView();
        };
        return chip;
    }

    private void RebuildCards()
    {
        if (!_loaded) return;
        RoutesCardsHost.Children.Clear();

        var rows = _sections.GetCollectionRows("routes");
        var cmdCount = 0;
        var notifyCount = 0;

        foreach (var row in rows)
        {
            if (SectionsViewModel.ReadFieldChecked(row.Data, CommandsField)) cmdCount++;
            if (SectionsViewModel.ReadFieldChecked(row.Data, NotificationsField)) notifyCount++;
        }

        ConfiguredCountText.Text = rows.Count.ToString();
        CommandsEnabledCountText.Text = cmdCount.ToString();
        NotificationsEnabledCountText.Text = notifyCount.ToString();

        if (!_sections.HasDocument)
        {
            RoutesCardsHost.Children.Add(BuildEmptyCard(
                I18n.Text("Loading configuration..."),
                showAdd: false,
                showClearFilter: false));
            return;
        }

        if (rows.Count == 0)
        {
            RoutesCardsHost.Children.Add(BuildEmptyCard(
                I18n.Text("No message routes configured yet. Click + Add message route or Discover conversations."),
                showAdd: true,
                showClearFilter: false));
            return;
        }

        var nodeServerMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in _sections.GetCollectionRows("nodes"))
        {
            var nodeId = node.Data["id"]?.ToString() ?? "";
            if (!string.IsNullOrEmpty(nodeId))
                nodeServerMap.TryAdd(nodeId, node.Data["server_id"]?.ToString() ?? "");
        }

        var query = SearchBox.Text?.Trim() ?? "";
        var matched = new List<ConfigurationRecordRow>(rows.Count);
        foreach (var row in rows)
        {
            var id = row.Data["id"]?.ToString() ?? "";
            var connectionId = row.Data["connection_id"]?.ToString() ?? "";
            var convKind = row.Data["conversation"]?["kind"]?.ToString() ?? "";
            var convId = row.Data["conversation"]?["id"]?.ToString() ?? "";
            var prefix = row.Data["command_prefix"]?.ToString() ?? "";
            var nodeIds = SectionsViewModel.ReadFieldList(row.Data, NodeIdsField);

            if (!string.IsNullOrEmpty(_adapterFilter)
                && !string.Equals(connectionId, _adapterFilter, StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(query))
            {
                var kindLabel = DisplayFormatters.ConversationKindLabel(convKind);
                var hit = id.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || connectionId.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || convId.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || convKind.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || kindLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || prefix.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || nodeIds.Any(n => n.Contains(query, StringComparison.OrdinalIgnoreCase));
                if (!hit) continue;
            }

            matched.Add(row);
        }

        if (matched.Count == 0)
        {
            RoutesCardsHost.Children.Add(BuildEmptyCard(
                I18n.Text("No message routes match the current filter."),
                showAdd: false,
                showClearFilter: true));
            return;
        }

        foreach (var row in matched)
            RoutesCardsHost.Children.Add(BuildRouteCard(row, nodeServerMap));
    }

    private Control BuildRouteCard(ConfigurationRecordRow row, IReadOnlyDictionary<string, string> nodeServerMap)
    {
        var id = row.Data["id"]?.ToString() ?? "";
        var connectionId = row.Data["connection_id"]?.ToString() ?? "";
        var convKind = row.Data["conversation"]?["kind"]?.ToString() ?? "";
        var convId = row.Data["conversation"]?["id"]?.ToString() ?? "";
        var convPlatform = row.Data["conversation"]?["platform"]?.ToString() ?? "";
        var commandPrefix = row.Data["command_prefix"]?.ToString() ?? "";
        var nodeIds = SectionsViewModel.ReadFieldList(row.Data, NodeIdsField);

        var toGame = SectionsViewModel.ReadFieldChecked(row.Data, ToGameField);
        var toBot = SectionsViewModel.ReadFieldChecked(row.Data, ToBotField);
        var commands = SectionsViewModel.ReadFieldChecked(row.Data, CommandsField);
        var notifications = SectionsViewModel.ReadFieldChecked(row.Data, NotificationsField);

        var titleText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(id) ? I18n.Text("New record") : id,
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };

        var titlePills = new WrapPanel { Orientation = Orientation.Horizontal };
        titlePills.Children.Add(new Border
        {
            Child = titleText,
            Margin = new Thickness(0, 0, 10, 4),
            VerticalAlignment = VerticalAlignment.Center
        });

        if (!string.IsNullOrWhiteSpace(commandPrefix))
        {
            titlePills.Children.Add(CreatePill(
                $"[{commandPrefix.Trim()}]",
                "UltraAccentSoftBrush",
                "UltraAccentBrush",
                bold: true));
        }

        if (!row.Persisted)
        {
            titlePills.Children.Add(CreatePill(
                I18n.Text("Draft"),
                "UltraWarningSoftBrush",
                "UltraWarningBrush",
                bold: true));
        }

        var connDisplay = string.IsNullOrWhiteSpace(connectionId) ? "—" : connectionId;
        var kindDisplay = DisplayFormatters.ConversationKindLabel(convKind);
        var convDisplay = string.IsNullOrWhiteSpace(convId) ? "—" : convId;
        var endpointLine = string.IsNullOrWhiteSpace(convPlatform)
            ? $"{connDisplay}  →  {kindDisplay} · {convDisplay}"
            : $"{connDisplay}  →  {kindDisplay} · {convDisplay} ({convPlatform})";

        var subtitleBlock = new TextBlock
        {
            Text = endpointLine,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        subtitleBlock.Classes.Add("ultra-muted");

        var headerLeft = new StackPanel { Spacing = 4 };
        headerLeft.Children.Add(titlePills);
        headerLeft.Children.Add(subtitleBlock);

        var bindBtn = new Button { Content = I18n.Text("Bind conversation") };
        bindBtn.Classes.Add("ultra-secondary");
        bindBtn.Click += async (_, _) =>
        {
            if (!await EnsureFormEditableAsync()) return;
            var picked = await ConversationPickerDialog.ShowAsync(ModalDialog.RequireOwner(), _sections);
            if (picked is null) return;

            _sections.SelectedSection = "routes";
            var targetRow = _sections.Records.FirstOrDefault(r => ReferenceEquals(r.Data, row.Data));
            if (targetRow is not null)
            {
                _sections.SelectedRecord = targetRow;
                _sections.UseConversation(picked);
                RebuildView();
            }
        };

        var editBtn = new Button { Content = I18n.Text("Edit") };
        editBtn.Classes.Add("ultra-secondary");
        editBtn.Click += async (_, _) => await OpenEditorAsync(row);

        var removeBtn = new Button { Content = I18n.Text("Remove") };
        removeBtn.Classes.Add("ultra-danger");
        removeBtn.Click += async (_, _) =>
        {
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
                await _sections.RemoveRecordAndSaveAsync("routes", row);
            }
        };

        var actionButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Top
        };
        actionButtons.Children.Add(bindBtn);
        actionButtons.Children.Add(editBtn);
        actionButtons.Children.Add(removeBtn);

        var headerGrid = new Grid { ColumnSpacing = 12 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(headerLeft, 0);
        Grid.SetColumn(actionButtons, 1);
        headerGrid.Children.Add(headerLeft);
        headerGrid.Children.Add(actionButtons);

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(headerGrid);

        // Target nodes chips
        if (nodeIds.Length > 0)
        {
            var nodesWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var nodeId in nodeIds)
            {
                var label = nodeServerMap.TryGetValue(nodeId, out var srv) && !string.IsNullOrWhiteSpace(srv) && srv != nodeId
                    ? $"{srv} ({nodeId})"
                    : nodeId;
                var chipText = new TextBlock { Text = label, FontSize = 11 };
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(10, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    BorderThickness = new Thickness(1),
                    Child = chipText
                };
                chip.Bind(Border.BackgroundProperty, chip.GetResourceObservable("UltraRaisedBrush"));
                chip.Bind(Border.BorderBrushProperty, chip.GetResourceObservable("UltraGlassBorderBrush"));
                nodesWrap.Children.Add(chip);
            }
            body.Children.Add(nodesWrap);
        }
        else
        {
            var noNodes = new TextBlock
            {
                Text = I18n.Text("No target nodes assigned"),
                FontSize = 12
            };
            noNodes.Classes.Add("ultra-muted");
            body.Children.Add(noNodes);
        }

        // 4 inline clickable toggle pills
        var togglePills = new WrapPanel { Orientation = Orientation.Horizontal };
        togglePills.Children.Add(CreateTogglePill(row, "to_game", "Forward bot -> game", toGame));
        togglePills.Children.Add(CreateTogglePill(row, "to_bot", "Forward game -> bot", toBot));
        togglePills.Children.Add(CreateTogglePill(row, "commands", "Allow commands", commands));
        togglePills.Children.Add(CreateTogglePill(row, "notifications", "Notifications", notifications));
        body.Children.Add(togglePills);

        var card = new Border
        {
            Padding = new Thickness(20, 16),
            Child = body
        };
        card.Classes.Add("ultra-card");
        card.DoubleTapped += async (_, e) =>
        {
            if (e.Source is Visual src && IsInteractiveDescendant(src, card)) return;
            await OpenEditorAsync(row);
        };
        return card;
    }

    private Button CreateTogglePill(ConfigurationRecordRow row, string path, string labelKey, bool active)
    {
        var label = I18n.Text(labelKey);
        var btn = new Button
        {
            Content = active ? $"✓ {label}" : label,
            Margin = new Thickness(0, 0, 8, 4)
        };
        btn.Classes.Add("ultra-chip");
        btn.Classes.Set("ultra-chip-active", active);
        btn.Click += async (_, _) =>
        {
            if (_sections.HasAdvancedDraft)
            {
                _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
                return;
            }
            await _sections.ToggleBooleanAndSaveAsync("routes", row.Data, path);
        };
        return btn;
    }

    private Control BuildEmptyCard(string message, bool showAdd, bool showClearFilter)
    {
        var stack = new StackPanel { Spacing = 10 };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        text.Classes.Add("ultra-muted");
        stack.Children.Add(text);

        if (showAdd)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var addBtn = new Button { Content = I18n.Text("+ Add message route") };
            addBtn.Classes.Add("ultra-primary");
            addBtn.Click += OnAddRouteClicked;

            var discoverBtn = new Button { Content = I18n.Text("Discover conversations") };
            discoverBtn.Classes.Add("ultra-secondary");
            discoverBtn.Click += OnDiscoverClicked;

            buttons.Children.Add(addBtn);
            buttons.Children.Add(discoverBtn);
            stack.Children.Add(buttons);
        }
        else if (showClearFilter)
        {
            var clearBtn = new Button
            {
                Content = I18n.Text("Clear filters"),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            clearBtn.Classes.Add("ultra-secondary");
            clearBtn.Click += (_, _) =>
            {
                _adapterFilter = "";
                SearchBox.Text = "";
                RebuildView();
            };
            stack.Children.Add(clearBtn);
        }

        var card = new Border { Child = stack };
        card.Classes.Add("ultra-card");
        return card;
    }

    private static Border CreatePill(string text, string backgroundKey, string foregroundKey, bool bold, Thickness? margin = null) =>
        DesktopUiHelpers.CreateBadgePill(text, backgroundKey, foregroundKey, bold, margin);

    private static bool IsInteractiveDescendant(Visual source, Visual root) =>
        DesktopUiHelpers.IsInteractiveDescendant(source, root);
}
