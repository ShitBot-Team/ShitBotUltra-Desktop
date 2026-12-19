using System.ComponentModel;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class PasswordResetPage : UserControl, IDraftPage
{
    private static readonly string[] SmtpGridFieldPaths =
    [
        "smtp.host",
        "smtp.port",
        "smtp.username",
        "smtp.password",
        "smtp.from_address",
        "smtp.from_name",
        "smtp.recipient_domain",
        "smtp.subject_template"
    ];

    private static readonly string[] PolicyGridFieldPaths =
    [
        "cooldown_seconds",
        "temporary_password_length"
    ];

    private readonly SectionsViewModel _sections;
    private readonly List<(string Value, Button Button)> _deliveryChips = [];
    private readonly List<(string Value, Button Button)> _executionChips = [];
    private readonly List<(string Value, Button Button)> _securityChips = [];

    private bool _subscribed;
    private bool _rendering;
    private bool _selfEditing;
    private string _activeTab = "all";
    private int _fieldColumns = 2;
    private int _switchColumns = 3;
    private int _smtpTopColumns = 2;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public PasswordResetPage(SectionsViewModel sections)
    {
        _sections = sections;
        DataContext = _sections;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;

        ApplyPolicySwitchLayout(_switchColumns);
        ApplySmtpTopLayout(_smtpTopColumns);
        ApplyActiveTab();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _sections.SelectedSection = "password_reset";

        if (!_subscribed)
        {
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            _sections.DraftChanged += OnExternalDraftChanged;
            _sections.EditorChanged += OnExternalDraftChanged;
            I18n.LanguageChanged += OnLanguageChanged;
            _subscribed = true;
        }

        await _sections.EnsureLoadedAsync();
        if (!_subscribed) return;
        SyncFromModel(rebuildFields: true);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed) return;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        _sections.DraftChanged -= OnExternalDraftChanged;
        _sections.EditorChanged -= OnExternalDraftChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
        _subscribed = false;
    }

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.IsBusy)
                or nameof(SectionsViewModel.HasDocument)
                or nameof(SectionsViewModel.HasAdvancedDraft))
        {
            SyncInteractivity();
        }
    }

    private void OnExternalDraftChanged()
    {
        if (_selfEditing) return;
        SyncFromModel(rebuildFields: true);
    }

    private void OnLanguageChanged() => SyncFromModel(rebuildFields: true);

    private void SyncInteractivity()
    {
        FormRoot.IsEnabled = !_sections.IsBusy && _sections.HasDocument && !_sections.HasAdvancedDraft;
    }

    private void OnTabAllClick(object? sender, RoutedEventArgs e)
    {
        _activeTab = "all";
        ApplyActiveTab();
    }

    private void OnTabPolicyClick(object? sender, RoutedEventArgs e)
    {
        _activeTab = "policy";
        ApplyActiveTab();
    }

    private void OnTabSmtpClick(object? sender, RoutedEventArgs e)
    {
        _activeTab = "smtp";
        ApplyActiveTab();
    }

    private void ApplyActiveTab()
    {
        TabAllButton.Classes.Set("ultra-chip-active", _activeTab == "all");
        TabPolicyButton.Classes.Set("ultra-chip-active", _activeTab == "policy");
        TabSmtpButton.Classes.Set("ultra-chip-active", _activeTab == "smtp");
        PolicyCard.IsVisible = _activeTab is "all" or "policy";
        SmtpCard.IsVisible = _activeTab is "all" or "smtp";
    }

    private void OnPolicySwitchesGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 760 ? 3 : 1;
        if (cols == _switchColumns) return;
        _switchColumns = cols;
        ApplyPolicySwitchLayout(cols);
    }

    private void ApplyPolicySwitchLayout(int cols)
    {
        PolicySwitchesGrid.ColumnDefinitions.Clear();
        PolicySwitchesGrid.RowDefinitions.Clear();
        for (var c = 0; c < cols; c++)
            PolicySwitchesGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var rows = cols == 3 ? 1 : 3;
        for (var r = 0; r < rows; r++)
            PolicySwitchesGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        Control[] cards = [EnabledSubcard, AllowCustomSubcard, ForceChangeSubcard];
        for (var i = 0; i < cards.Length; i++)
        {
            Grid.SetColumn(cards[i], cols == 3 ? i : 0);
            Grid.SetRow(cards[i], cols == 3 ? 0 : i);
        }
    }

    private void OnSmtpTopRowGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 2 : 1;
        if (cols == _smtpTopColumns) return;
        _smtpTopColumns = cols;
        ApplySmtpTopLayout(cols);
    }

    private void ApplySmtpTopLayout(int cols)
    {
        SmtpTopRowGrid.ColumnDefinitions.Clear();
        SmtpTopRowGrid.RowDefinitions.Clear();
        for (var c = 0; c < cols; c++)
            SmtpTopRowGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var rows = cols == 2 ? 1 : 2;
        for (var r = 0; r < rows; r++)
            SmtpTopRowGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        Grid.SetColumn(SmtpEnabledSubcard, 0);
        Grid.SetRow(SmtpEnabledSubcard, 0);
        Grid.SetColumn(SmtpSecuritySubcard, cols == 2 ? 1 : 0);
        Grid.SetRow(SmtpSecuritySubcard, cols == 2 ? 0 : 1);
    }

    private void OnFieldsGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 2 : 1;
        if (cols == _fieldColumns) return;
        _fieldColumns = cols;
        if (_sections.HasDocument)
            RebuildFields();
    }

    private void SyncFromModel(bool rebuildFields)
    {
        SyncInteractivity();
        var obj = _sections.GetSectionObject("password_reset");
        if (obj is null)
        {
            ShapeErrorText.IsVisible = false;
            return;
        }

        _rendering = true;
        try
        {
            var fields = _sections.GetFields("password_reset", obj, persisted: true);
            EnabledSwitch.IsChecked = ReadBool(obj, fields, "enabled");
            AllowCustomPasswordSwitch.IsChecked = ReadBool(obj, fields, "allow_custom_password");
            RequireForceChangeSwitch.IsChecked = ReadBool(obj, fields, "require_force_change");
            SmtpEnabledSwitch.IsChecked = ReadBool(obj, fields, "smtp.enabled");

            var deliveryMode = ReadString(obj, fields, "delivery_mode");
            var executionMode = ReadString(obj, fields, "execution_mode");
            var security = ReadString(obj, fields, "smtp.security");

            if (rebuildFields || _deliveryChips.Count == 0)
            {
                RebuildChipGroup(
                    DeliveryModePanel,
                    _deliveryChips,
                    FindField(fields, "delivery_mode"),
                    deliveryMode);
                RebuildChipGroup(
                    ExecutionModePanel,
                    _executionChips,
                    FindField(fields, "execution_mode"),
                    executionMode);
                RebuildChipGroup(
                    SmtpSecurityPanel,
                    _securityChips,
                    FindField(fields, "smtp.security"),
                    security);
            }
            else
            {
                UpdateChipSelection(_deliveryChips, deliveryMode);
                UpdateChipSelection(_executionChips, executionMode);
                UpdateChipSelection(_securityChips, security);
            }

            SyncExecutionModeHints(executionMode);
            SyncPresetHighlights(obj, fields);
            PopulateTargetNodes(obj, fields);
        }
        finally
        {
            _rendering = false;
        }

        if (rebuildFields)
            RebuildFields();
    }

    private void RebuildChipGroup(
        WrapPanel panel,
        List<(string Value, Button Button)> cache,
        ConfigurationField? field,
        string activeValue)
    {
        panel.Children.Clear();
        cache.Clear();
        if (field?.Choices is null) return;

        foreach (var choice in field.Choices)
        {
            var button = new Button
            {
                Content = I18n.Text(choice.Label),
                Margin = new Thickness(0, 0, 8, 6),
                Tag = choice.Value
            };
            button.Classes.Add("ultra-chip");
            button.Classes.Set("ultra-chip-active", string.Equals(choice.Value, activeValue, StringComparison.Ordinal));
            button.Click += (_, _) =>
            {
                if (_rendering) return;
                SetField(field, choice.Value);
                SyncFromModel(rebuildFields: false);
            };
            cache.Add((choice.Value, button));
            panel.Children.Add(button);
        }
    }

    private static void UpdateChipSelection(List<(string Value, Button Button)> chips, string activeValue)
    {
        foreach (var (value, button) in chips)
            button.Classes.Set("ultra-chip-active", string.Equals(value, activeValue, StringComparison.Ordinal));
    }

    private void SyncExecutionModeHints(string executionMode)
    {
        BridgeHintBanner.IsVisible = string.Equals(executionMode, "bridge", StringComparison.Ordinal);
        CommandModeHintBanner.IsVisible = string.Equals(executionMode, "command", StringComparison.Ordinal);
    }

    private void SyncPresetHighlights(JsonObject obj, IReadOnlyList<ConfigurationField> fields)
    {
        var host = ReadString(obj, fields, "smtp.host").Trim().ToLowerInvariant();
        var port = ReadString(obj, fields, "smtp.port").Trim();
        var security = ReadString(obj, fields, "smtp.security").Trim().ToLowerInvariant();

        var isQq = host == "smtp.qq.com" && port == "465" && security == "ssl";
        var is163 = host == "smtp.163.com" && port == "465" && security == "ssl";
        var isCustomStartTls = !isQq && !is163 && port == "587" && security == "starttls";

        PresetQqButton.Classes.Set("ultra-chip-active", isQq);
        Preset163Button.Classes.Set("ultra-chip-active", is163);
        PresetCustomButton.Classes.Set("ultra-chip-active", isCustomStartTls);
    }

    private void PopulateTargetNodes(JsonObject obj, IReadOnlyList<ConfigurationField> fields)
    {
        var current = ReadString(obj, fields, "target_node_id");
        TargetNodeCombo.Items.Clear();

        var autoItem = new ComboBoxItem
        {
            Content = I18n.Text("Auto-select connected node"),
            Tag = ""
        };
        TargetNodeCombo.Items.Add(autoItem);
        ComboBoxItem? matched = string.IsNullOrEmpty(current) ? autoItem : null;

        var rows = _sections.GetCollectionRows("nodes");
        foreach (var row in rows)
        {
            var id = row.Data["id"]?.ToString() ?? "";
            if (string.IsNullOrEmpty(id)) continue;
            var serverId = row.Data["server_id"]?.ToString() ?? "";
            var networkId = row.Data["network_id"]?.ToString() ?? "";
            var label = string.IsNullOrEmpty(serverId) && string.IsNullOrEmpty(networkId)
                ? id
                : $"{id} · {serverId} ({networkId})";
            var item = new ComboBoxItem { Content = label, Tag = id };
            TargetNodeCombo.Items.Add(item);
            if (string.Equals(id, current, StringComparison.Ordinal))
                matched = item;
        }

        if (matched is null && !string.IsNullOrEmpty(current))
        {
            matched = new ComboBoxItem
            {
                Content = $"{current} ({I18n.Text("Custom")})",
                Tag = current
            };
            TargetNodeCombo.Items.Add(matched);
        }

        TargetNodeCombo.SelectedItem = matched ?? autoItem;
    }

    private void RebuildFields()
    {
        var obj = _sections.GetSectionObject("password_reset");
        PolicyFieldsGrid.Children.Clear();
        PolicyFieldsGrid.ColumnDefinitions.Clear();
        PolicyFieldsGrid.RowDefinitions.Clear();
        CommandTemplateHost.Children.Clear();
        SmtpFieldsGrid.Children.Clear();
        SmtpFieldsGrid.ColumnDefinitions.Clear();
        SmtpFieldsGrid.RowDefinitions.Clear();
        SmtpBodyTemplateHost.Children.Clear();
        SmtpInsecureHost.Children.Clear();
        ShapeErrorText.IsVisible = false;

        if (obj is null) return;

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            var fields = _sections.GetFields("password_reset", obj, persisted: true);

            PopulateGrid(PolicyFieldsGrid, obj, fields, PolicyGridFieldPaths);
            PopulateSingleHost(CommandTemplateHost, obj, fields, "command_template");
            PopulateGrid(SmtpFieldsGrid, obj, fields, SmtpGridFieldPaths);
            PopulateSingleHost(SmtpBodyTemplateHost, obj, fields, "smtp.body_template");
            PopulateSingleHost(SmtpInsecureHost, obj, fields, "smtp.allow_insecure_remote");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            ShapeErrorText.Text = I18n.Text("The record has an incompatible JSON shape. Repair it in the advanced editor.");
            ShapeErrorText.IsVisible = true;
        }
        finally
        {
            _rendering = wasRendering;
        }
    }

    private void PopulateGrid(Grid grid, JsonObject obj, IReadOnlyList<ConfigurationField> fields, string[] paths)
    {
        for (var c = 0; c < _fieldColumns; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        var index = 0;
        foreach (var path in paths)
        {
            var field = FindField(fields, path);
            if (field is null) continue;
            if (index % _fieldColumns == 0)
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var control = RecordEditorDialog.CreateFieldControl(
                I18n,
                obj,
                field,
                () => _rendering,
                SetFieldFromControl,
                () => { });
            Grid.SetColumn(control, index % _fieldColumns);
            Grid.SetRow(control, index / _fieldColumns);
            grid.Children.Add(control);
            index++;
        }
    }

    private void PopulateSingleHost(StackPanel host, JsonObject obj, IReadOnlyList<ConfigurationField> fields, string path)
    {
        var field = FindField(fields, path);
        if (field is null) return;
        host.Children.Add(RecordEditorDialog.CreateFieldControl(
            I18n,
            obj,
            field,
            () => _rendering,
            SetFieldFromControl,
            () => { }));
    }

    private void SetFieldFromControl(ConfigurationField field, object value)
    {
        SetField(field, value);
        if (field.Path is "smtp.host" or "smtp.port")
        {
            var obj = _sections.GetSectionObject("password_reset");
            if (obj is not null)
                SyncPresetHighlights(obj, _sections.GetFields("password_reset", obj, persisted: true));
        }
    }

    private void OnEnabledSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetFieldByPath("enabled", EnabledSwitch.IsChecked == true);
    }

    private void OnAllowCustomPasswordSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetFieldByPath("allow_custom_password", AllowCustomPasswordSwitch.IsChecked == true);
    }

    private void OnRequireForceChangeSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetFieldByPath("require_force_change", RequireForceChangeSwitch.IsChecked == true);
    }

    private void OnSmtpEnabledSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetFieldByPath("smtp.enabled", SmtpEnabledSwitch.IsChecked == true);
    }

    private void OnTargetNodeSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rendering) return;
        if (TargetNodeCombo.SelectedItem is ComboBoxItem { Tag: string selected })
            SetFieldByPath("target_node_id", selected);
    }

    private void OnPresetQqClick(object? sender, RoutedEventArgs e) => _sections.ApplySmtpPreset("qq");
    private void OnPreset163Click(object? sender, RoutedEventArgs e) => _sections.ApplySmtpPreset("163");
    private void OnPresetCustomClick(object? sender, RoutedEventArgs e) => _sections.ApplySmtpPreset("custom");

    private async void OnSaveSmtpSecretClick(object? sender, RoutedEventArgs e)
    {
        await _sections.SaveSmtpSecretAsync();
    }

    private async void OnTestSmtpClick(object? sender, RoutedEventArgs e)
    {
        await _sections.TestSmtpAsync();
    }

    private void SetFieldByPath(string path, object value)
    {
        var obj = _sections.GetSectionObject("password_reset");
        if (obj is null) return;
        var field = FindField(_sections.GetFields("password_reset", obj, persisted: true), path);
        if (field is null) return;
        SetField(field, value);
    }

    private void SetField(ConfigurationField field, object value)
    {
        var obj = _sections.GetSectionObject("password_reset");
        if (obj is null) return;

        _selfEditing = true;
        try
        {
            var rebuild = _sections.SetSectionField("password_reset", obj, field, value);
            if (rebuild)
                SyncFromModel(rebuildFields: true);
        }
        finally
        {
            _selfEditing = false;
        }
    }

    private static bool ReadBool(JsonObject obj, IReadOnlyList<ConfigurationField> fields, string path)
    {
        var field = FindField(fields, path);
        return field is not null && SectionsViewModel.ReadFieldChecked(obj, field);
    }

    private static string ReadString(JsonObject obj, IReadOnlyList<ConfigurationField> fields, string path)
    {
        var field = FindField(fields, path);
        return field is not null ? SectionsViewModel.ReadFieldValue(obj, field) : "";
    }

    private static ConfigurationField? FindField(IReadOnlyList<ConfigurationField> fields, string path)
    {
        foreach (var field in fields)
        {
            if (string.Equals(field.Path, path, StringComparison.Ordinal))
                return field;
        }
        return null;
    }
}
