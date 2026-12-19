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

public sealed partial class AdaptersPage : UserControl, IDraftPage
{
    private static readonly ConfigurationField EnabledField =
        new("enabled", "Enabled", ConfigurationFieldKind.Boolean);

    private readonly SectionsViewModel _sections;
    private readonly MainViewModel _main;
    private string _protocolFilter = "all";
    private bool _loaded;
    private bool _subscribed;
    private bool _rendering;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public AdaptersPage(SectionsViewModel sections, MainViewModel main)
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
        _sections.SelectedSection = "connections";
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
        if (sender is not Button { Tag: string protocol }) return;
        _protocolFilter = protocol;
        SyncFilterChipStyles();
        RebuildCards();
    }

    private void SyncFilterChipStyles()
    {
        FilterAllChip.Classes.Set("ultra-chip-active", _protocolFilter == "all");
        FilterOneBotChip.Classes.Set("ultra-chip-active", _protocolFilter == "onebot.v11");
        FilterOfficialChip.Classes.Set("ultra-chip-active", _protocolFilter == "qq.official");
        FilterDiscordChip.Classes.Set("ultra-chip-active", _protocolFilter == "discord");
    }

    private async void OnAddAdapterClicked(object? sender, RoutedEventArgs e) => await OpenEditorAsync(null);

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
        if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "connections", row))
            RebuildCards();
    }

    private void RebuildCards()
    {
        if (!_loaded) return;
        _rendering = true;
        try
        {
            SyncFilterChipStyles();
            AdaptersCardsHost.Children.Clear();

            var rows = _sections.GetCollectionRows("connections");
            var enabledCount = 0;
            var onlineCount = 0;

            foreach (var row in rows)
            {
                var id = row.Data["id"]?.ToString() ?? "";
                if (SectionsViewModel.ReadFieldChecked(row.Data, EnabledField)) enabledCount++;
                if (_main.FindLiveAdapter(id)?.IsOnline == true) onlineCount++;
            }

            ConfiguredCountText.Text = rows.Count.ToString();
            EnabledCountText.Text = enabledCount.ToString();
            ConnectedCountText.Text = onlineCount.ToString();

            if (!_sections.HasDocument)
            {
                AdaptersCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("Loading configuration..."),
                    showAdd: false,
                    showClearFilter: false));
                return;
            }

            if (rows.Count == 0)
            {
                AdaptersCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("No bot adapters configured yet. Click + Add bot adapter to get started."),
                    showAdd: true,
                    showClearFilter: false));
                return;
            }

            var query = SearchBox.Text?.Trim() ?? "";
            var matched = new List<ConfigurationRecordRow>(rows.Count);
            foreach (var row in rows)
            {
                var id = row.Data["id"]?.ToString() ?? "";
                var type = row.Data["type"]?.ToString() ?? "";
                var accountId = row.Data["account_id"]?.ToString() ?? "";
                var endpoint = row.Data["endpoint"]?.ToString() ?? "";

                if (_protocolFilter != "all" && !string.Equals(type, _protocolFilter, StringComparison.Ordinal))
                    continue;

                if (!string.IsNullOrEmpty(query))
                {
                    var protoLabel = DisplayFormatters.ProtocolLabel(type);
                    var hit = id.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || type.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || protoLabel.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || accountId.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || endpoint.Contains(query, StringComparison.OrdinalIgnoreCase);
                    if (!hit) continue;
                }

                matched.Add(row);
            }

            if (matched.Count == 0)
            {
                AdaptersCardsHost.Children.Add(BuildEmptyCard(
                    I18n.Text("No bot adapters match the current filter."),
                    showAdd: false,
                    showClearFilter: true));
                return;
            }

            foreach (var row in matched)
                AdaptersCardsHost.Children.Add(BuildAdapterCard(row));
        }
        finally
        {
            _rendering = false;
        }
    }

    private Control BuildAdapterCard(ConfigurationRecordRow row)
    {
        var id = row.Data["id"]?.ToString() ?? "";
        var type = row.Data["type"]?.ToString() ?? "";
        var accountId = row.Data["account_id"]?.ToString() ?? "";
        var endpoint = row.Data["endpoint"]?.ToString() ?? "";
        var enabled = SectionsViewModel.ReadFieldChecked(row.Data, EnabledField);
        var sandbox = bool.TryParse(row.Data["options"]?["sandbox"]?.ToString(), out var sb) && sb;
        var live = _main.FindLiveAdapter(id);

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
        titlePills.Children.Add(CreatePill(
            DisplayFormatters.ProtocolLabel(type),
            "UltraAccentSoftBrush",
            "UltraAccentBrush",
            bold: true));

        if (!row.Persisted)
        {
            titlePills.Children.Add(CreatePill(
                I18n.Text("Draft"),
                "UltraWarningSoftBrush",
                "UltraWarningBrush",
                bold: true));
        }

        var accountCaption = type switch
        {
            "qq.official" => "AppID",
            "discord" => "Bot ID",
            _ => I18n.Text("Account ID")
        };
        var accountValue = string.IsNullOrWhiteSpace(accountId) ? "—" : accountId;
        var endpointSummary = !string.IsNullOrWhiteSpace(endpoint)
            ? endpoint
            : type switch
            {
                "qq.official" => sandbox ? "https://sandbox.api.sgroup.qq.com" : "https://api.bot.qq.com",
                "discord" => "https://discord.com",
                _ => "—"
            };

        var subtitleBlock = new TextBlock
        {
            Text = $"{accountCaption}: {accountValue} · {endpointSummary}",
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

        if (live?.IsOnline == true && !string.IsNullOrWhiteSpace(live.SinceText))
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

        var (stateText, bgKey, fgKey, bold) = live switch
        {
            { IsOnline: true } => (I18n.Text("Online"), "UltraSuccessSoftBrush", "UltraSuccessBrush", true),
            { ShowWarning: true } => (live.State, "UltraWarningSoftBrush", "UltraWarningBrush", true),
            _ => (live?.State ?? I18n.Text("Offline"), "UltraRaisedBrush", "UltraMutedBrush", false)
        };
        rightHeader.Children.Add(CreatePill(stateText, bgKey, fgKey, bold, new Thickness(0)));

        var headerGrid = new Grid { ColumnSpacing = 12 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(leftHeader, 0);
        Grid.SetColumn(rightHeader, 1);
        headerGrid.Children.Add(leftHeader);
        headerGrid.Children.Add(rightHeader);

        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(headerGrid);

        if (live is { HasCapabilities: true })
        {
            var capBlock = new TextBlock
            {
                Text = live.CapabilitiesText,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            capBlock.Classes.Add("ultra-muted");
            body.Children.Add(capBlock);
        }

        if (live is { HasError: true })
        {
            var errText = new SelectableTextBlock
            {
                Text = live.LastError,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            errText.Bind(TextBlock.ForegroundProperty, errText.GetResourceObservable("UltraDangerBrush"));

            var errBanner = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10),
                Child = errText
            };
            errBanner.Bind(Border.BackgroundProperty, errBanner.GetResourceObservable("UltraDangerSoftBrush"));
            errBanner.Bind(Border.BorderBrushProperty, errBanner.GetResourceObservable("UltraDangerBrush"));
            body.Children.Add(errBanner);
        }

        var enabledToggle = new ToggleSwitch
        {
            Content = I18n.Text("Enabled"),
            OnContent = "",
            OffContent = "",
            IsChecked = enabled,
            VerticalAlignment = VerticalAlignment.Center
        };
        enabledToggle.IsCheckedChanged += async (_, _) =>
        {
            if (_rendering) return;
            var desired = enabledToggle.IsChecked == true;
            var current = SectionsViewModel.ReadFieldChecked(row.Data, EnabledField);
            if (desired == current) return;
            if (_sections.HasAdvancedDraft)
            {
                _sections.ReportError("Apply or discard the advanced JSON draft before editing forms.");
                _rendering = true;
                try { enabledToggle.IsChecked = current; }
                finally { _rendering = false; }
                return;
            }
            var ok = await _sections.ToggleBooleanAndSaveAsync("connections", row.Data, "enabled");
            if (!_loaded) return;
            if (!ok)
            {
                _rendering = true;
                try { enabledToggle.IsChecked = current; }
                finally { _rendering = false; }
            }
        };

        var routesBtn = new Button { Content = I18n.Text("Message routes") };
        routesBtn.Classes.Add("ultra-secondary");
        routesBtn.Click += async (_, _) =>
        {
            if (App.MainWindowInstance is { } mainWindow)
                await mainWindow.NavigateAsync("routes");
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
                await _sections.RemoveRecordAndSaveAsync("connections", row);
            }
        };

        var buttonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        buttonsPanel.Children.Add(routesBtn);
        buttonsPanel.Children.Add(editBtn);
        buttonsPanel.Children.Add(removeBtn);

        var footerGrid = new Grid { ColumnSpacing = 12 };
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(enabledToggle, 0);
        Grid.SetColumn(buttonsPanel, 1);
        footerGrid.Children.Add(enabledToggle);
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
                Content = I18n.Text("+ Add bot adapter"),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            addBtn.Classes.Add("ultra-primary");
            addBtn.Click += OnAddAdapterClicked;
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
                _protocolFilter = "all";
                SearchBox.Text = "";
                RebuildCards();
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
