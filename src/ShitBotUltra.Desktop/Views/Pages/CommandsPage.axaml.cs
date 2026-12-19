using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Controls;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class CommandsPage : UserControl, IDraftPage
{
    private static readonly (string Key, string Label)[] RoleOptions =
    [
        ("owner", "Group owner"),
        ("moderator", "Administrator"),
        ("member", "Member")
    ];

    private readonly SectionsViewModel _sections;
    private readonly List<ConfigurationRecordRow> _visibleRows = [];
    private readonly List<(string Value, Button Button)> _roleButtons = [];
    private readonly Dictionary<JsonObject, (TextBlock Title, TextBlock Subtitle, TextBlock Badge)> _rowVisuals = [];

    private JsonObject? _selectedData;
    private string? _selectedName;
    private ConfigurationRecordRow? _selectedRow;

    private bool _subscribed;
    private bool _rendering;
    private bool _selfEditing;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public CommandsPage(SectionsViewModel sections)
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
        _sections.SelectedSection = "commands";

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
        SyncFromModel(rebuildList: true, rebuildEditor: true);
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
        SyncFromModel(rebuildList: true, rebuildEditor: true);
    }

    private void OnLanguageChanged() => SyncFromModel(rebuildList: true, rebuildEditor: true);

    private void SyncInteractivity()
    {
        var enabled = !_sections.IsBusy && _sections.HasDocument && !_sections.HasAdvancedDraft;
        FormRoot.IsEnabled = enabled;
        NewCommandHeaderButton.IsEnabled = enabled;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering) return;
        SyncFromModel(rebuildList: true, rebuildEditor: false);
    }

    private void SyncFromModel(bool rebuildList, bool rebuildEditor)
    {
        SyncInteractivity();
        var allRows = _sections.GetCollectionRows("commands");
        var prevData = _selectedData;

        if (rebuildList)
        {
            _rendering = true;
            try
            {
                RebuildCommandList(allRows);
            }
            finally
            {
                _rendering = false;
            }
        }
        else
        {
            _selectedRow = ResolveSelectedRow(allRows, allRows, allowFallback: true);
        }

        ListRemoveButton.IsEnabled = _selectedRow is not null;

        if (_selectedRow is null)
        {
            EmptyStateCard.IsVisible = true;
            EditorCard.IsVisible = false;
            return;
        }

        EmptyStateCard.IsVisible = false;
        EditorCard.IsVisible = true;

        if (rebuildEditor || !ReferenceEquals(prevData, _selectedData))
            PopulateEditor(_selectedRow);
    }

    private ConfigurationRecordRow? ResolveSelectedRow(
        IReadOnlyList<ConfigurationRecordRow> visibleRows,
        IReadOnlyList<ConfigurationRecordRow> allRows,
        bool allowFallback)
    {
        if (_selectedData is not null)
        {
            var visibleByRef = visibleRows.FirstOrDefault(r => ReferenceEquals(r.Data, _selectedData));
            if (visibleByRef is not null)
            {
                _selectedName = visibleByRef.Data["name"]?.ToString();
                return visibleByRef;
            }
            var stillExists = allRows.FirstOrDefault(r => ReferenceEquals(r.Data, _selectedData));
            if (stillExists is not null)
            {
                _selectedName = stillExists.Data["name"]?.ToString();
                return stillExists;
            }
        }

        if (!string.IsNullOrEmpty(_selectedName))
        {
            var byName = visibleRows.FirstOrDefault(r => string.Equals(r.Data["name"]?.ToString(), _selectedName, StringComparison.Ordinal))
                ?? allRows.FirstOrDefault(r => string.Equals(r.Data["name"]?.ToString(), _selectedName, StringComparison.Ordinal));
            if (byName is not null)
            {
                _selectedData = byName.Data;
                return byName;
            }
        }

        if (!allowFallback && visibleRows.Count == 0)
        {
            _selectedData = null;
            _selectedName = null;
            return null;
        }

        var first = visibleRows.FirstOrDefault() ?? allRows.FirstOrDefault();
        _selectedData = first?.Data;
        _selectedName = first?.Data["name"]?.ToString();
        return first;
    }

    private void RebuildCommandList(IReadOnlyList<ConfigurationRecordRow> allRows)
    {
        var query = (SearchBox.Text ?? "").Trim();
        var filtered = string.IsNullOrEmpty(query)
            ? allRows.ToList()
            : allRows.Where(row =>
            {
                var name = row.Data["name"]?.ToString() ?? "";
                var template = row.Data["template"]?.ToString() ?? "";
                var nodeId = row.Data["node_id"]?.ToString() ?? "";
                return name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || template.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || nodeId.Contains(query, StringComparison.OrdinalIgnoreCase);
            }).ToList();

        CommandCountBadge.Text = string.IsNullOrEmpty(query)
            ? allRows.Count.ToString(CultureInfo.InvariantCulture)
            : $"{filtered.Count}/{allRows.Count}";

        var resolved = ResolveSelectedRow(filtered, allRows, allowFallback: string.IsNullOrEmpty(query));
        _selectedRow = resolved;

        CommandsList.Items.Clear();
        _visibleRows.Clear();
        _rowVisuals.Clear();

        ListBoxItem? selectedItem = null;
        foreach (var row in filtered)
        {
            var titleBlock = new TextBlock
            {
                Text = row.Title,
                FontWeight = FontWeight.SemiBold,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var badgeText = new TextBlock
            {
                Text = FormatRoleCountBadge(row.Data),
                FontSize = 10,
                FontWeight = FontWeight.SemiBold
            };
            badgeText.Bind(TextBlock.ForegroundProperty, badgeText.GetResourceObservable("UltraAccentBrush"));

            var badgeBorder = new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = badgeText
            };
            badgeBorder.Bind(Border.BackgroundProperty, badgeBorder.GetResourceObservable("UltraAccentSoftBrush"));

            var topRow = new Grid { ColumnSpacing = 8 };
            topRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            topRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(titleBlock, 0);
            Grid.SetColumn(badgeBorder, 1);
            topRow.Children.Add(titleBlock);
            topRow.Children.Add(badgeBorder);

            var subtitleBlock = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(row.Subtitle) ? I18n.Text("No template configured") : row.Subtitle,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1
            };
            subtitleBlock.Classes.Add("ultra-muted");

            var body = new StackPanel { Spacing = 4 };
            body.Children.Add(topRow);
            body.Children.Add(subtitleBlock);

            var item = new ListBoxItem { Content = body, Tag = row };
            CommandsList.Items.Add(item);
            _visibleRows.Add(row);
            _rowVisuals[row.Data] = (titleBlock, subtitleBlock, badgeText);

            if (resolved is not null && ReferenceEquals(row.Data, resolved.Data))
                selectedItem = item;
        }

        CommandsList.SelectedItem = selectedItem;

        if (filtered.Count == 0)
        {
            ListEmptyText.IsVisible = true;
            ListEmptyText.Text = allRows.Count == 0
                ? I18n.Text("No commands yet. Click + New command to create one.")
                : I18n.Text("No commands match the current filter.");
        }
        else
        {
            ListEmptyText.IsVisible = false;
        }
    }

    private void UpdateRowVisual(ConfigurationRecordRow row)
    {
        row.RefreshLabel();
        if (!_rowVisuals.TryGetValue(row.Data, out var visuals)) return;
        visuals.Title.Text = row.Title;
        visuals.Subtitle.Text = string.IsNullOrWhiteSpace(row.Subtitle) ? I18n.Text("No template configured") : row.Subtitle;
        visuals.Badge.Text = FormatRoleCountBadge(row.Data);
    }

    private void PopulateEditor(ConfigurationRecordRow row)
    {
        _rendering = true;
        try
        {
            var data = row.Data;
            var fields = _sections.GetFields("commands", data, row.Persisted);

            SelectedCommandTitle.Text = row.Title;
            SelectedStateText.Text = I18n.Text(row.Persisted ? "Saved" : "Draft");
            SelectedCommandSubtitle.Text = string.IsNullOrWhiteSpace(row.Subtitle)
                ? I18n.Text("Fill in the target node and game command template below.")
                : row.Subtitle;

            GroupIdTextBox.Text = ReadString(data, fields, "group_id");
            CooldownTextBox.Text = ReadString(data, fields, "cooldown_seconds");
            CooldownErrorText.IsVisible = false;
            RequireBindingSwitch.IsChecked = ReadBool(data, fields, "require_binding");
            TemplateTextBox.Text = ReadString(data, fields, "template");
            ArgumentsTextBox.Text = string.Join('\n', ReadList(data, fields, "arguments"));

            PopulateNodeCombo(data, fields);
            PopulateRouteIds(data, fields);
            PopulateRolePills(data, fields);
            SyncTemplateWarnings();
        }
        finally
        {
            _rendering = false;
        }
    }

    private void PopulateNodeCombo(JsonObject data, IReadOnlyList<ConfigurationField> fields)
    {
        var current = ReadString(data, fields, "node_id");
        NodeIdCombo.Items.Clear();

        var placeholder = new ComboBoxItem
        {
            Content = I18n.Text("Choose a value"),
            Tag = "",
            IsEnabled = false
        };
        NodeIdCombo.Items.Add(placeholder);
        ComboBoxItem? selected = null;

        var nodeRows = _sections.GetCollectionRows("nodes")
            .Where(n => n.Data["actions"] is JsonArray actions && actions.Any(a => a?.ToString() == "command.execute"));

        foreach (var node in nodeRows)
        {
            var id = node.Data["id"]?.ToString() ?? "";
            if (string.IsNullOrEmpty(id)) continue;
            var server = node.Data["server_id"]?.ToString() ?? "";
            var network = node.Data["network_id"]?.ToString() ?? "";
            var item = new ComboBoxItem
            {
                Content = $"{server} ({network}) · {id}",
                Tag = id
            };
            NodeIdCombo.Items.Add(item);
            if (string.Equals(id, current, StringComparison.Ordinal))
                selected = item;
        }

        if (selected is null && !string.IsNullOrEmpty(current))
        {
            selected = new ComboBoxItem
            {
                Content = $"{current} ({I18n.Text("Unavailable")})",
                Tag = current
            };
            NodeIdCombo.Items.Add(selected);
        }

        NodeIdCombo.SelectedItem = selected ?? placeholder;
    }

    private void PopulateRouteIds(JsonObject data, IReadOnlyList<ConfigurationField> fields)
    {
        RouteIdsPanel.Children.Clear();
        var routeField = FindField(fields, "route_ids");
        if (routeField is null) return;

        var selectedRoutes = ReadList(data, fields, "route_ids");
        var choices = (routeField.Choices ?? []).ToList();
        foreach (var existing in selectedRoutes.Where(id => choices.All(c => !string.Equals(c.Value, id, StringComparison.Ordinal))))
            choices.Add(new ConfigurationChoice(existing, existing));

        NoRoutesHint.IsVisible = choices.Count == 0;

        foreach (var choice in choices)
        {
            var check = new CheckBox
            {
                Content = choice.Label,
                IsChecked = selectedRoutes.Contains(choice.Value, StringComparer.Ordinal),
                Margin = new Thickness(0, 0, 14, 4)
            };
            check.IsCheckedChanged += (_, _) =>
            {
                if (_rendering || _selectedRow is null) return;
                var current = ReadList(_selectedRow.Data, _sections.GetFields("commands", _selectedRow.Data, _selectedRow.Persisted), "route_ids")
                    .ToHashSet(StringComparer.Ordinal);
                if (check.IsChecked == true) current.Add(choice.Value);
                else current.Remove(choice.Value);
                SetCommandField(routeField, current.ToArray());
            };
            RouteIdsPanel.Children.Add(check);
        }
    }

    private void PopulateRolePills(JsonObject data, IReadOnlyList<ConfigurationField> fields)
    {
        RolePillsPanel.Children.Clear();
        _roleButtons.Clear();

        var rolesField = FindField(fields, "roles");
        if (rolesField is null) return;

        var activeRoles = ReadList(data, fields, "roles");
        foreach (var (key, label) in RoleOptions)
        {
            var isActive = activeRoles.Contains(key, StringComparer.Ordinal);
            var button = new Button
            {
                Content = I18n.Text(label),
                Margin = new Thickness(0, 0, 8, 6),
                Tag = key
            };
            button.Classes.Add("ultra-chip");
            button.Classes.Set("ultra-chip-active", isActive);
            button.Click += (_, _) =>
            {
                if (_rendering || _selectedRow is null) return;
                var current = ReadList(_selectedRow.Data, _sections.GetFields("commands", _selectedRow.Data, _selectedRow.Persisted), "roles")
                    .ToHashSet(StringComparer.Ordinal);
                if (!current.Remove(key))
                    current.Add(key);
                var next = current.ToArray();
                SetCommandField(rolesField, next);
                UpdateRoleSummaryAndButtons(next);
            };
            _roleButtons.Add((key, button));
            RolePillsPanel.Children.Add(button);
        }

        UpdateRoleSummaryAndButtons(activeRoles);
    }

    private void UpdateRoleSummaryAndButtons(string[] roles)
    {
        foreach (var (key, button) in _roleButtons)
            button.Classes.Set("ultra-chip-active", roles.Contains(key, StringComparer.Ordinal));

        MigrateAdminRoleButton.IsVisible = roles.Contains("admin", StringComparer.Ordinal);

        if (roles.Length == 0)
        {
            RolesSummaryText.Text = I18n.Text("Allowed roles: Everyone (no role filter)");
            return;
        }

        var labels = roles.Select(role => role switch
        {
            "owner" => I18n.Text("Group owner"),
            "moderator" => I18n.Text("Administrator"),
            "member" => I18n.Text("Member"),
            "admin" => $"{role} ({I18n.Text("legacy")})",
            _ => role
        });
        RolesSummaryText.Text = string.Format(
            CultureInfo.CurrentCulture,
            I18n.Text("Allowed roles: {0}"),
            string.Join(", ", labels));
    }

    private void SyncTemplateWarnings()
    {
        var template = TemplateTextBox.Text ?? "";
        var requireBinding = RequireBindingSwitch.IsChecked == true;
        var messages = new List<string>();

        if (template.TrimStart().StartsWith('/'))
            messages.Add(I18n.Text("Remove the leading slash from the command template."));
        if (template.Contains("{player}", StringComparison.Ordinal) && !requireBinding)
            messages.Add(I18n.Text("The {player} placeholder requires \"Require exactly one bound player\" to be enabled."));

        if (messages.Count > 0)
        {
            TemplateWarningText.Text = string.Join(" ", messages);
            TemplateWarningBanner.IsVisible = true;
        }
        else
        {
            TemplateWarningBanner.IsVisible = false;
        }
    }

    private void OnCommandsSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rendering) return;
        if (CommandsList.SelectedItem is ListBoxItem { Tag: ConfigurationRecordRow row })
        {
            _selectedRow = row;
            _selectedData = row.Data;
            _selectedName = row.Data["name"]?.ToString();
            ListRemoveButton.IsEnabled = true;
            EmptyStateCard.IsVisible = false;
            EditorCard.IsVisible = true;
            PopulateEditor(row);
        }
    }

    private async void OnCommandsDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (!DesktopUiHelpers.IsListBoxItemDoubleTap(e) || _selectedRow is null) return;
        await OpenEditorModalAsync(_selectedRow);
    }

    private async void OnEditModalClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRow is null) return;
        await OpenEditorModalAsync(_selectedRow);
    }

    private async Task OpenEditorModalAsync(ConfigurationRecordRow row)
    {
        bool saved;
        _selfEditing = true;
        try
        {
            saved = await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "commands", row);
        }
        finally
        {
            _selfEditing = false;
        }
        if (!saved) return;
        var committed = _sections.ConsumeLastCommittedRecordKey();
        var updated = (!string.IsNullOrEmpty(committed) ? _sections.FindRecordRow("commands", committed) : null)
            ?? (_sections.SelectedRecord is { } sel && string.Equals(_sections.SelectedSection, "commands", StringComparison.Ordinal) ? sel : null);
        if (updated is not null)
        {
            _selectedData = updated.Data;
            _selectedName = updated.Data["name"]?.ToString();
        }
        SyncFromModel(rebuildList: true, rebuildEditor: true);
    }

    private void OnNewCommandClick(object? sender, RoutedEventArgs e)
    {
        var before = _sections.GetCollectionRows("commands").Select(r => r.Data).ToHashSet(ReferenceEqualityComparer.Instance);
        _sections.AddRecordTo("commands");
        var added = _sections.GetCollectionRows("commands").FirstOrDefault(r => !before.Contains(r.Data));
        if (added is not null)
        {
            _selectedData = added.Data;
            _selectedName = added.Data["name"]?.ToString();
            SearchBox.Text = "";
        }
        SyncFromModel(rebuildList: true, rebuildEditor: true);
    }

    private async void OnRemoveSelectedClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRow is null) return;
        var confirmed = await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Remove the selected record?"),
            I18n.Text("This removes the record immediately. Core rejects deletion if another record still references it."),
            I18n.Text("Remove"),
            I18n.Text("Cancel"));
        if (!confirmed) return;

        var target = _selectedRow;
        _selfEditing = true;
        bool removed;
        try
        {
            removed = await _sections.RemoveRecordAndSaveWithResultAsync("commands", target);
        }
        finally
        {
            _selfEditing = false;
        }
        if (removed)
        {
            _selectedData = null;
            _selectedName = null;
            _selectedRow = null;
        }
        SyncFromModel(rebuildList: true, rebuildEditor: true);
    }

    private void OnGroupIdTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        SetCommandFieldByPath("group_id", GroupIdTextBox.Text ?? "");
    }

    private void OnNodeIdSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        if (NodeIdCombo.SelectedItem is ComboBoxItem { Tag: string nodeId } && !string.IsNullOrEmpty(nodeId))
            SetCommandFieldByPath("node_id", nodeId);
    }

    private void OnCooldownTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        var raw = (CooldownTextBox.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(raw) && !long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            CooldownErrorText.Text = I18n.Text("Enter a valid whole number for integer fields.");
            CooldownErrorText.IsVisible = true;
            return;
        }
        CooldownErrorText.IsVisible = false;
        SetCommandFieldByPath("cooldown_seconds", raw);
    }

    private void OnRequireBindingChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        SetCommandFieldByPath("require_binding", RequireBindingSwitch.IsChecked == true);
        SyncTemplateWarnings();
    }

    private void OnTemplateTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        SetCommandFieldByPath("template", TemplateTextBox.Text ?? "");
        SyncTemplateWarnings();
    }

    private void OnInsertVariableClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRow is null || sender is not Button { Tag: string token }) return;
        var text = TemplateTextBox.Text ?? "";
        var selStart = Math.Clamp(Math.Min(TemplateTextBox.SelectionStart, TemplateTextBox.SelectionEnd), 0, text.Length);
        var selEnd = Math.Clamp(Math.Max(TemplateTextBox.SelectionStart, TemplateTextBox.SelectionEnd), selStart, text.Length);
        var updated = text.Remove(selStart, selEnd - selStart).Insert(selStart, token);
        TemplateTextBox.Text = updated;
        var caret = selStart + token.Length;
        TemplateTextBox.CaretIndex = caret;
        TemplateTextBox.SelectionStart = caret;
        TemplateTextBox.SelectionEnd = caret;
        TemplateTextBox.Focus();
    }

    private void OnArgumentsTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_rendering || _selectedRow is null) return;
        var normalized = DisplayFormatters.NormalizeLineEndings(ArgumentsTextBox.Text ?? "");
        var lines = normalized.Length == 0 ? Array.Empty<string>() : normalized.Split('\n');
        SetCommandFieldByPath("arguments", lines);
    }

    private void OnMigrateAdminRoleClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRow is null) return;
        var fields = _sections.GetFields("commands", _selectedRow.Data, _selectedRow.Persisted);
        var rolesField = FindField(fields, "roles");
        if (rolesField is null) return;

        var migrated = ReadList(_selectedRow.Data, fields, "roles")
            .Select(r => string.Equals(r, "admin", StringComparison.Ordinal) ? "moderator" : r)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        SetCommandField(rolesField, migrated);
        UpdateRoleSummaryAndButtons(migrated);
    }

    private void SetCommandFieldByPath(string path, object value)
    {
        if (_selectedRow is null) return;
        var field = FindField(_sections.GetFields("commands", _selectedRow.Data, _selectedRow.Persisted), path);
        if (field is null) return;
        SetCommandField(field, value);
    }

    private void SetCommandField(ConfigurationField field, object value)
    {
        if (_selectedRow is null) return;
        _selfEditing = true;
        try
        {
            _sections.SetSectionField("commands", _selectedRow.Data, field, value);
            _selectedName = _selectedRow.Data["name"]?.ToString();
            UpdateRowVisual(_selectedRow);
            SelectedCommandSubtitle.Text = string.IsNullOrWhiteSpace(_selectedRow.Subtitle)
                ? I18n.Text("Fill in the target node and game command template below.")
                : _selectedRow.Subtitle;
        }
        finally
        {
            _selfEditing = false;
        }
    }

    private string FormatRoleCountBadge(JsonObject data)
    {
        var count = data["roles"] is JsonArray arr ? arr.Count : 0;
        if (count == 0) return I18n.Text("All");
        return count == 1
            ? I18n.Text("1 role")
            : string.Format(CultureInfo.CurrentCulture, I18n.Text("{0} roles"), count);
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

    private static string[] ReadList(JsonObject obj, IReadOnlyList<ConfigurationField> fields, string path)
    {
        var field = FindField(fields, path);
        return field is not null ? SectionsViewModel.ReadFieldList(obj, field) : [];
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
