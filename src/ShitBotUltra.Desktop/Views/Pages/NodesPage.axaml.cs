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

public sealed partial class NodesPage : UserControl, IDraftPage
{
    private static readonly ConfigurationField LoginGateField =
        new("login_gate", "Check bindings at login", ConfigurationFieldKind.Boolean);

    private static readonly ConfigurationField SessionAuthorityField =
        new("session_authority", "Own online player sessions", ConfigurationFieldKind.Boolean);

    private static readonly ConfigurationField ActionsField =
        new("actions", "Allowed game actions", ConfigurationFieldKind.Choices);

    private readonly SectionsViewModel _sections;
    private readonly MainViewModel _main;
    private string _statusFilter = "all";
    private bool _loaded;
    private bool _subscribed;
    private bool _rendering;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public NodesPage(SectionsViewModel sections, MainViewModel main)
    {
        _sections = sections;
        _main = main;
        DataContext = _main;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _loaded = true;
        _sections.SelectedSection = "nodes";
        if (!_subscribed)
        {
            _sections.DraftChanged += OnStateChanged;
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            _main.ConnectionsUpdated += OnStateChanged;
            _main.PropertyChanged += OnMainPropertyChanged;
            I18n.LanguageChanged += OnStateChanged;
            _subscribed = true;
        }

        await _sections.EnsureLoadedAsync();
        if (_loaded) RebuildCards();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _loaded = false;
        if (!_subscribed) return;
        _sections.DraftChanged -= OnStateChanged;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        _main.ConnectionsUpdated -= OnStateChanged;
        _main.PropertyChanged -= OnMainPropertyChanged;
        I18n.LanguageChanged -= OnStateChanged;
        _subscribed = false;
    }

    private void OnStateChanged() => RebuildCards();

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.HasDocument) or nameof(SectionsViewModel.IsBusy))
        {
            RebuildCards();
        }
    }

    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(MainViewModel.Dashboard) or nameof(MainViewModel.IsConnected))
        {
            RebuildCards();
        }
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => RebuildCards();

    private void OnFilterChipClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string filter }) return;
        _statusFilter = filter;
        SyncFilterChipStyles();
        RebuildCards();
    }

    private void SyncFilterChipStyles()
    {
        FilterAllChip.Classes.Set("ultra-chip-active", _statusFilter == "all");
        FilterOnlineChip.Classes.Set("ultra-chip-active", _statusFilter == "online");
        FilterOfflineChip.Classes.Set("ultra-chip-active", _statusFilter == "offline");
    }

    private async void OnAddServerClicked(object? sender, RoutedEventArgs e) => await OpenEditorAsync(null);

    private async Task OpenEditorAsync(ConfigurationRecordRow? row)
    {
        if (!_sections.HasDocument || !_sections.IsCurrentSession)
        {
            await _sections.EnsureLoadedAsync();
            if (!_sections.HasDocument)
            {
                _sections.ReportError("Load configuration for the current Core connection first.");
                return;
            }
        }
        if (_sections.HasAdvancedDraft)
        {
            _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
            return;
        }
        if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "nodes", row))
            RebuildCards();
    }

    private void RebuildCards()
    {
        if (!_loaded) return;
        _rendering = true;
        try
        {
            SyncFilterChipStyles();
            NodesCardsHost.Children.Clear();

            var rows = _sections.GetCollectionRows("nodes");
            var onlineCount = 0;
            var authorityCount = 0;

            foreach (var row in rows)
            {
                var id = row.Data["id"]?.ToString() ?? "";
                if (_main.FindLiveNode(id)?.IsOnline == true) onlineCount++;
                if (SectionsViewModel.ReadFieldChecked(row.Data, SessionAuthorityField)) authorityCount++;
            }

            ConfiguredCountText.Text = rows.Count.ToString();
            ConnectedCountText.Text = onlineCount.ToString();
            AuthorityCountText.Text = authorityCount.ToString();

            if (!_sections.HasDocument)
            {
                NodesCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("Loading configuration..."),
                    showAdd: false,
                    showClearFilter: false));
                return;
            }

            if (rows.Count == 0)
            {
                NodesCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("No game servers configured yet. Click + Add game server to get started."),
                    showAdd: true,
                    showClearFilter: false));
                return;
            }

            var query = SearchBox.Text?.Trim() ?? "";
            var matched = new List<ConfigurationRecordRow>(rows.Count);
            foreach (var row in rows)
            {
                var id = row.Data["id"]?.ToString() ?? "";
                var networkId = row.Data["network_id"]?.ToString() ?? "";
                var serverId = row.Data["server_id"]?.ToString() ?? "";
                var identityMode = row.Data["identity_mode"]?.ToString() ?? "";
                var isOnline = _main.FindLiveNode(id)?.IsOnline == true;

                if (_statusFilter == "online" && !isOnline) continue;
                if (_statusFilter == "offline" && isOnline) continue;

                if (!string.IsNullOrEmpty(query))
                {
                    var modeLabel = DisplayFormatters.IdentityModeLabel(identityMode);
                    var hit = id.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || networkId.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || serverId.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || identityMode.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || modeLabel.Contains(query, StringComparison.OrdinalIgnoreCase);
                    if (!hit) continue;
                }

                matched.Add(row);
            }

            if (matched.Count == 0)
            {
                NodesCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("No game servers match the current filter."),
                    showAdd: false,
                    showClearFilter: true));
                return;
            }

            foreach (var row in matched)
                NodesCardsHost.Children.Add(BuildNodeCard(row));
        }
        finally
        {
            _rendering = false;
        }
    }

    private Control BuildNodeCard(ConfigurationRecordRow row)
    {
        var id = row.Data["id"]?.ToString() ?? "";
        var networkId = row.Data["network_id"]?.ToString() ?? "";
        var serverId = row.Data["server_id"]?.ToString() ?? "";
        var identityMode = row.Data["identity_mode"]?.ToString() ?? "";
        var isAuthority = SectionsViewModel.ReadFieldChecked(row.Data, SessionAuthorityField);
        var loginGate = SectionsViewModel.ReadFieldChecked(row.Data, LoginGateField);
        var actions = SectionsViewModel.ReadFieldList(row.Data, ActionsField);

        var live = _main.FindLiveNode(id);
        var isOnline = live?.IsOnline == true;
        var telemetry = _main.FindNodeTelemetry(id);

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

        if (isAuthority)
        {
            titlePills.Children.Add(CreatePill(
                I18n.Text("Session authority"),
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

        if (live?.HasCompatibility == true)
        {
            var (compatBg, compatFg) = live.CompatibilityStatus.ToLowerInvariant() switch
            {
                "latest" => ("UltraSuccessSoftBrush", "UltraSuccessBrush"),
                "compatible" or "ahead" => ("UltraAccentSoftBrush", "UltraAccentBrush"),
                "outdated" => ("UltraWarningSoftBrush", "UltraWarningBrush"),
                "incompatible" => ("UltraDangerSoftBrush", "UltraDangerBrush"),
                _ => ("UltraRaisedBrush", "UltraMutedBrush")
            };
            titlePills.Children.Add(CreatePill(
                DisplayFormatters.CompatibilityLabel(live.CompatibilityStatus),
                compatBg,
                compatFg,
                bold: true));
        }

        var netServer = string.IsNullOrWhiteSpace(networkId) && string.IsNullOrWhiteSpace(serverId)
            ? "—"
            : $"{(string.IsNullOrWhiteSpace(networkId) ? "—" : networkId)} / {(string.IsNullOrWhiteSpace(serverId) ? "—" : serverId)}";
        var modeLabel = DisplayFormatters.IdentityModeLabel(identityMode);
        var subtitleText = string.IsNullOrWhiteSpace(live?.VersionSummary)
            ? $"{netServer} · {modeLabel}"
            : $"{netServer} · {modeLabel} · {live.VersionSummary}";
        var subtitleBlock = new TextBlock
        {
            Text = subtitleText,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        subtitleBlock.Classes.Add("ultra-muted");

        var leftHeader = new StackPanel { Spacing = 4 };
        leftHeader.Children.Add(titlePills);
        leftHeader.Children.Add(subtitleBlock);

        var rightHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (isOnline && !string.IsNullOrWhiteSpace(live?.SinceText))
        {
            var sinceBlock = new TextBlock
            {
                Text = live.SinceText,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            sinceBlock.Classes.Add("ultra-muted");
            rightHeader.Children.Add(sinceBlock);
        }

        var statusPill = CreatePill(
            I18n.Text(isOnline ? "Online" : "Offline"),
            isOnline ? "UltraSuccessSoftBrush" : "UltraRaisedBrush",
            isOnline ? "UltraSuccessBrush" : "UltraMutedBrush",
            bold: isOnline,
            margin: new Thickness(0));
        rightHeader.Children.Add(statusPill);

        var headerGrid = new Grid { ColumnSpacing = 12 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(leftHeader, 0);
        Grid.SetColumn(rightHeader, 1);
        headerGrid.Children.Add(leftHeader);
        headerGrid.Children.Add(rightHeader);

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(headerGrid);

        var diagnosticText = !string.IsNullOrWhiteSpace(live?.LastError)
            ? live.LastError
            : (string.Equals(live?.CompatibilityStatus, "outdated", StringComparison.OrdinalIgnoreCase)
               || string.Equals(live?.CompatibilityStatus, "incompatible", StringComparison.OrdinalIgnoreCase)
                ? live?.CompatibilityMessage ?? ""
                : "");
        if (!string.IsNullOrWhiteSpace(diagnosticText))
        {
            var isErr = string.Equals(live?.CompatibilityStatus, "incompatible", StringComparison.OrdinalIgnoreCase)
                        || !string.IsNullOrWhiteSpace(live?.LastError);
            var diagBlock = new TextBlock
            {
                Text = diagnosticText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            diagBlock.Bind(TextBlock.ForegroundProperty, diagBlock.GetResourceObservable(isErr ? "UltraDangerBrush" : "UltraWarningBrush"));
            var diagBox = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8),
                Child = diagBlock
            };
            diagBox.Bind(Border.BackgroundProperty, diagBox.GetResourceObservable(isErr ? "UltraDangerSoftBrush" : "UltraWarningSoftBrush"));
            body.Children.Add(diagBox);
        }

        if (telemetry is not null)
        {
            var telemetryRow = new WrapPanel { Orientation = Orientation.Horizontal };
            telemetryRow.Children.Add(CreateTelemetryMetric("TPS", telemetry.TpsText));
            telemetryRow.Children.Add(CreateTelemetryMetric(I18n.Text("Players"), telemetry.PlayersText));
            if (telemetry.MsptText != "—")
                telemetryRow.Children.Add(CreateTelemetryMetric("MSPT", telemetry.MsptText));

            var telemetryBox = new Border
            {
                Padding = new Thickness(12, 8),
                Child = telemetryRow
            };
            telemetryBox.Classes.Add("ultra-subcard");
            body.Children.Add(telemetryBox);
        }

        if (actions.Length > 0)
        {
            var actionsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var action in actions)
            {
                var chipText = new TextBlock
                {
                    Text = DisplayFormatters.ActionLabel(action),
                    FontSize = 11
                };
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(10, 4),
                    Margin = new Thickness(0, 0, 6, 6),
                    BorderThickness = new Thickness(1),
                    Child = chipText
                };
                chip.Bind(Border.BackgroundProperty, chip.GetResourceObservable("UltraRaisedBrush"));
                chip.Bind(Border.BorderBrushProperty, chip.GetResourceObservable("UltraGlassBorderBrush"));
                actionsWrap.Children.Add(chip);
            }
            body.Children.Add(actionsWrap);
        }
        else
        {
            var noActions = new TextBlock
            {
                Text = I18n.Text("No allowed actions configured"),
                FontSize = 12
            };
            noActions.Classes.Add("ultra-muted");
            body.Children.Add(noActions);
        }

        var loginGateToggle = new ToggleSwitch
        {
            Content = I18n.Text("Login gate"),
            OnContent = "",
            OffContent = "",
            IsChecked = loginGate,
            VerticalAlignment = VerticalAlignment.Center
        };
        loginGateToggle.IsCheckedChanged += async (_, _) =>
        {
            if (_rendering) return;
            var desired = loginGateToggle.IsChecked == true;
            var current = SectionsViewModel.ReadFieldChecked(row.Data, LoginGateField);
            if (desired == current) return;
            if (_sections.HasAdvancedDraft)
            {
                _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
                _rendering = true;
                try { loginGateToggle.IsChecked = current; }
                finally { _rendering = false; }
                return;
            }
            var ok = await _sections.ToggleBooleanAndSaveAsync("nodes", row.Data, "login_gate");
            if (!_loaded) return;
            if (!ok)
            {
                _rendering = true;
                try { loginGateToggle.IsChecked = current; }
                finally { _rendering = false; }
            }
        };

        var actionsBtn = new Button { Content = I18n.Text("Actions") };
        actionsBtn.Classes.Add("ultra-secondary");
        actionsBtn.Click += async (_, _) =>
        {
            if (App.MainWindowInstance is { } mainWindow)
                await mainWindow.NavigateAsync("actions");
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
                await _sections.RemoveRecordAndSaveAsync("nodes", row);
            }
        };

        var buttonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        buttonsPanel.Children.Add(actionsBtn);
        buttonsPanel.Children.Add(editBtn);
        buttonsPanel.Children.Add(removeBtn);

        var footerGrid = new Grid { ColumnSpacing = 12 };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(loginGateToggle, 0);
        Grid.SetColumn(buttonsPanel, 1);
        footerGrid.Children.Add(loginGateToggle);
        footerGrid.Children.Add(buttonsPanel);
        body.Children.Add(footerGrid);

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

    private Control BuildEmptyCard(string message, bool showAdd, bool showClearFilter)
    {
        var stack = new StackPanel { Spacing = 10 };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        text.Classes.Add("ultra-muted");
        stack.Children.Add(text);

        if (showAdd)
        {
            var addBtn = new Button
            {
                Content = I18n.Text("+ Add game server"),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            addBtn.Classes.Add("ultra-primary");
            addBtn.Click += OnAddServerClicked;
            stack.Children.Add(addBtn);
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
                _statusFilter = "all";
                SearchBox.Text = "";
                RebuildCards();
            };
            stack.Children.Add(clearBtn);
        }

        var card = new Border { Child = stack };
        card.Classes.Add("ultra-card");
        return card;
    }

    private static Control CreateTelemetryMetric(string label, string value)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, 0, 18, 0)
        };
        var labelBlock = new TextBlock { Text = label, FontSize = 12 };
        labelBlock.Classes.Add("ultra-muted");
        var valueBlock = new TextBlock { Text = value, FontSize = 12, FontWeight = FontWeight.SemiBold };
        panel.Children.Add(labelBlock);
        panel.Children.Add(valueBlock);
        return panel;
    }

    private static Border CreatePill(string text, string backgroundKey, string foregroundKey, bool bold, Thickness? margin = null) =>
        DesktopUiHelpers.CreateBadgePill(text, backgroundKey, foregroundKey, bold, margin);

    private static bool IsInteractiveDescendant(Visual source, Visual root) =>
        DesktopUiHelpers.IsInteractiveDescendant(source, root);
}
