using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class RenderingPage : UserControl, IDraftPage
{
    private static readonly string[] PreferredFieldOrder =
    [
        "concurrency",
        "queue_size",
        "timeout_seconds",
        "browser_path",
        "browser_version",
        "online_template",
        "profile_template",
        "inventory_template",
        "performance_template"
    ];

    private static readonly HashSet<string> TemplateFieldPaths = new(StringComparer.Ordinal)
    {
        "online_template",
        "profile_template",
        "inventory_template",
        "performance_template"
    };

    private readonly SectionsViewModel _sections;
    private readonly TemplatesViewModel _templates;
    private bool _subscribed;
    private bool _rendering;
    private bool _selfEditing;
    private int _columns = 2;

    public LocalizationService I18n => LocalizationService.Current;
    public TemplatesViewModel ViewModel => _templates;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public RenderingPage(SectionsViewModel sections, TemplatesViewModel templates)
    {
        _sections = sections;
        _templates = templates;
        DataContext = _templates;

        InitializeComponent();
        ToolbarControl.DataContext = _sections;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed)
        {
            _sections.PropertyChanged += OnSectionsPropertyChanged;
            _sections.DraftChanged += OnExternalDraftChanged;
            _sections.EditorChanged += OnExternalDraftChanged;
            _templates.PropertyChanged += OnTemplatesPropertyChanged;
            _templates.Templates.CollectionChanged += OnTemplatesCollectionChanged;
            I18n.LanguageChanged += OnLanguageChanged;
            _subscribed = true;
        }

        SyncLocalizedTexts();
        await _sections.EnsureLoadedAsync();
        if (!_subscribed) return;
        RebuildRenderingFields();
        SyncInteractivity();

        if (!_templates.IsBusy)
        {
            if (_templates.Templates.Count == 0 && !_templates.IsDirty)
                await _templates.RefreshCommand.ExecuteAsync(null);
            else
                await _templates.RefreshBrowserStateAsync();
        }
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed) return;
        _sections.PropertyChanged -= OnSectionsPropertyChanged;
        _sections.DraftChanged -= OnExternalDraftChanged;
        _sections.EditorChanged -= OnExternalDraftChanged;
        _templates.PropertyChanged -= OnTemplatesPropertyChanged;
        _templates.Templates.CollectionChanged -= OnTemplatesCollectionChanged;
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

    private void OnTemplatesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(TemplatesViewModel.StatusMessage)
                or nameof(TemplatesViewModel.BrowserStatusSummary)
                or nameof(TemplatesViewModel.BrowserTaskText))
        {
            SyncLocalizedTexts();
        }
    }

    private void OnTemplatesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_selfEditing)
            RebuildRenderingFields();
    }

    private void OnExternalDraftChanged()
    {
        if (_selfEditing) return;
        SyncInteractivity();
        RebuildRenderingFields();
    }

    private void OnLanguageChanged()
    {
        SyncLocalizedTexts();
        RebuildRenderingFields();
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(_templates.StatusMessage);
        BrowserStatusBannerText.Text = I18n.Text(_templates.BrowserStatusSummary);
        var taskText = I18n.Text(_templates.BrowserTaskText);
        BrowserTaskBannerText.Text = taskText;
        BrowserTaskBannerText.IsVisible = _templates.IsBrowserDownloading || !string.IsNullOrWhiteSpace(taskText);
    }

    private void SyncInteractivity()
    {
        var hasAdvancedDraft = _sections.HasAdvancedDraft;
        AdvancedDraftBanner.IsVisible = hasAdvancedDraft;
        RenderingFormCard.IsEnabled = !_sections.IsBusy && _sections.HasDocument && !hasAdvancedDraft;
    }

    private void OnRenderingGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 2 : 1;
        if (cols == _columns) return;
        _columns = cols;
        RebuildRenderingFields();
    }

    private void RebuildRenderingFields()
    {
        var obj = _sections.GetSectionObject("rendering");
        RenderingFieldsGrid.Children.Clear();
        RenderingFieldsGrid.ColumnDefinitions.Clear();
        RenderingFieldsGrid.RowDefinitions.Clear();
        ShapeErrorText.IsVisible = false;

        if (obj is null) return;

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            for (var col = 0; col < _columns; col++)
                RenderingFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var fields = OrderRenderingFields(_sections.GetFields("rendering", obj, persisted: true));

            for (var i = 0; i < fields.Count; i++)
            {
                if (i % _columns == 0)
                    RenderingFieldsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var field = fields[i];
                var control = RecordEditorDialog.CreateFieldControl(
                    I18n,
                    obj,
                    field,
                    () => _rendering,
                    SetRenderingField,
                    RebuildRenderingFields);

                if (TemplateFieldPaths.Contains(field.Path) && control is StackPanel panel && _templates.Templates.Count > 0)
                    AttachTemplatePicker(panel, obj, field);

                Grid.SetColumn(control, i % _columns);
                Grid.SetRow(control, i / _columns);
                RenderingFieldsGrid.Children.Add(control);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            RenderingFieldsGrid.Children.Clear();
            ShapeErrorText.Text = I18n.Text("The record has an incompatible JSON shape. Repair it in the advanced editor.");
            ShapeErrorText.IsVisible = true;
        }
        finally
        {
            _rendering = wasRendering;
        }
    }

    private void AttachTemplatePicker(StackPanel panel, System.Text.Json.Nodes.JsonObject obj, ConfigurationField field)
    {
        var textBox = panel.Children.OfType<TextBox>().FirstOrDefault();
        var currentValue = SectionsViewModel.ReadFieldValue(obj, field);

        var picker = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        picker.Items.Add(new ComboBoxItem
        {
            Content = I18n.Text("Choose an installed template..."),
            Tag = "",
            IsEnabled = false
        });

        ComboBoxItem? matchedItem = null;
        foreach (var tpl in _templates.Templates)
        {
            var label = string.IsNullOrWhiteSpace(tpl.DisplayName) || string.Equals(tpl.DisplayName, tpl.Id, StringComparison.Ordinal)
                ? tpl.Id
                : $"{tpl.DisplayName} ({tpl.Id})";
            var item = new ComboBoxItem { Content = label, Tag = tpl.Id };
            picker.Items.Add(item);
            if (string.Equals(tpl.Id, currentValue, StringComparison.Ordinal))
                matchedItem = item;
        }

        picker.SelectedItem = matchedItem ?? picker.Items[0];

        var syncingPicker = false;
        picker.SelectionChanged += (_, _) =>
        {
            if (_rendering || syncingPicker) return;
            if (picker.SelectedItem is not ComboBoxItem { Tag: string selectedId } || string.IsNullOrEmpty(selectedId))
                return;

            if (textBox is not null && !string.Equals(textBox.Text ?? "", selectedId, StringComparison.Ordinal))
                textBox.Text = selectedId;
            else
                SetRenderingField(field, selectedId);
        };

        if (textBox is not null)
        {
            textBox.TextChanged += (_, _) =>
            {
                if (_rendering) return;
                syncingPicker = true;
                try
                {
                    var typed = textBox.Text ?? "";
                    ComboBoxItem? match = null;
                    foreach (var objItem in picker.Items)
                    {
                        if (objItem is ComboBoxItem { Tag: string tag } item
                            && !string.IsNullOrEmpty(tag)
                            && string.Equals(tag, typed, StringComparison.Ordinal))
                        {
                            match = item;
                            break;
                        }
                    }
                    picker.SelectedItem = match ?? picker.Items[0];
                }
                finally
                {
                    syncingPicker = false;
                }
            };
        }

        var insertIndex = textBox is not null ? panel.Children.IndexOf(textBox) + 1 : panel.Children.Count;
        panel.Children.Insert(insertIndex, picker);
    }

    private static List<ConfigurationField> OrderRenderingFields(IReadOnlyList<ConfigurationField> fields)
    {
        var orderMap = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < PreferredFieldOrder.Length; i++)
            orderMap[PreferredFieldOrder[i]] = i;

        return fields
            .Select((field, idx) => (field, rank: orderMap.GetValueOrDefault(field.Path, PreferredFieldOrder.Length + idx)))
            .OrderBy(entry => entry.rank)
            .Select(entry => entry.field)
            .ToList();
    }

    private void SetRenderingField(ConfigurationField field, object value)
    {
        var obj = _sections.GetSectionObject("rendering");
        if (obj is null) return;

        _selfEditing = true;
        try
        {
            var rebuild = _sections.SetSectionField("rendering", obj, field, value);
            if (rebuild)
                RebuildRenderingFields();
        }
        finally
        {
            _selfEditing = false;
        }
    }

    private async void OnRefreshBrowser(object? sender, RoutedEventArgs e) => await _templates.RefreshBrowserStateAsync();
    private async void OnLoadBrowserVersions(object? sender, RoutedEventArgs e) => await _templates.LoadBrowserVersionsAsync();
    private async void OnDownloadBrowser(object? sender, RoutedEventArgs e) => await _templates.DownloadBrowserAsync();
    private async void OnCancelBrowserDownload(object? sender, RoutedEventArgs e) => await _templates.CancelBrowserDownloadAsync();

    private async void OnProbeApplyBrowser(object? sender, RoutedEventArgs e)
    {
        await _templates.ProbeAndApplyBrowserAsync();
        if (!_sections.IsDirty)
        {
            await _sections.LoadAsync(discardDraft: true);
            if (_subscribed) RebuildRenderingFields();
        }
        else
        {
            _sections.StatusMessage = "Configuration changed on disk by another editor. Reload and merge before saving.";
        }
    }

    private async void OnUninstallBrowser(object? sender, RoutedEventArgs e)
    {
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Uninstall managed ChromeHeadlessShell?"),
            I18n.Text("Core will remove the managed ChromeHeadlessShell directory and clear its configured browser path."),
            I18n.Text("Uninstall"),
            I18n.Text("Cancel")))
        {
            await _templates.UninstallBrowserAsync();
            if (!_sections.IsDirty)
            {
                await _sections.LoadAsync(discardDraft: true);
                if (_subscribed) RebuildRenderingFields();
            }
            else
            {
                _sections.StatusMessage = "Configuration changed on disk by another editor. Reload and merge before saving.";
            }
        }
    }
}
