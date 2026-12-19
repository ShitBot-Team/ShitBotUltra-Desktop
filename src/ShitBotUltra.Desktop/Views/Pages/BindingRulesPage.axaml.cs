using System.ComponentModel;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class BindingRulesPage : UserControl, IDraftPage
{
    private readonly SectionsViewModel _sections;
    private bool _subscribed;
    private bool _rendering;
    private bool _selfEditing;
    private int _columns = 2;

    public LocalizationService I18n => LocalizationService.Current;
    public bool HasUnsavedChanges => _sections.IsDirty || _sections.IsSaving;
    public bool SharesConfigDraft => true;

    public BindingRulesPage(SectionsViewModel sections)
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
        SyncFromModel(rebuildNumeric: true);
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
        SyncFromModel(rebuildNumeric: true);
    }

    private void OnLanguageChanged() => SyncFromModel(rebuildNumeric: true);

    private void SyncInteractivity()
    {
        FormRoot.IsEnabled = !_sections.IsBusy && _sections.HasDocument && !_sections.HasAdvancedDraft;
    }

    private void OnNumericGridSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 680 ? 2 : 1;
        if (cols == _columns) return;
        _columns = cols;
        RebuildNumericFields();
    }

    private void SyncFromModel(bool rebuildNumeric)
    {
        SyncInteractivity();
        var obj = _sections.GetSectionObject("binding");
        if (obj is null)
        {
            ShapeErrorText.IsVisible = false;
            return;
        }

        _rendering = true;
        try
        {
            var fields = _sections.GetFields("binding", obj, persisted: true);
            var enabledField = FindField(fields, "enabled");
            var kickField = FindField(fields, "kick_on_unbind");

            EnabledSwitch.IsChecked = enabledField is not null && SectionsViewModel.ReadFieldChecked(obj, enabledField);
            KickOnUnbindSwitch.IsChecked = kickField is not null && SectionsViewModel.ReadFieldChecked(obj, kickField);
        }
        finally
        {
            _rendering = false;
        }

        if (rebuildNumeric)
            RebuildNumericFields();
    }

    private void RebuildNumericFields()
    {
        var obj = _sections.GetSectionObject("binding");
        NumericFieldsGrid.Children.Clear();
        NumericFieldsGrid.ColumnDefinitions.Clear();
        NumericFieldsGrid.RowDefinitions.Clear();
        ShapeErrorText.IsVisible = false;

        if (obj is null) return;

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            for (var col = 0; col < _columns; col++)
                NumericFieldsGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var fields = _sections.GetFields("binding", obj, persisted: true)
                .Where(f => f.Path is not ("enabled" or "kick_on_unbind"))
                .ToList();

            for (var i = 0; i < fields.Count; i++)
            {
                if (i % _columns == 0)
                    NumericFieldsGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

                var control = RecordEditorDialog.CreateFieldControl(
                    I18n,
                    obj,
                    fields[i],
                    () => _rendering,
                    (field, value) => SetBindingField(field, value),
                    () => { });
                Grid.SetColumn(control, i % _columns);
                Grid.SetRow(control, i / _columns);
                NumericFieldsGrid.Children.Add(control);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            NumericFieldsGrid.Children.Clear();
            ShapeErrorText.Text = I18n.Text("The record has an incompatible JSON shape. Repair it in the advanced editor.");
            ShapeErrorText.IsVisible = true;
        }
        finally
        {
            _rendering = wasRendering;
        }
    }

    private void OnEnabledSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetBindingFieldByPath("enabled", EnabledSwitch.IsChecked == true);
    }

    private void OnKickOnUnbindSwitchChanged(object? sender, RoutedEventArgs e)
    {
        if (_rendering) return;
        SetBindingFieldByPath("kick_on_unbind", KickOnUnbindSwitch.IsChecked == true);
    }

    private void SetBindingFieldByPath(string path, object value)
    {
        var obj = _sections.GetSectionObject("binding");
        if (obj is null) return;
        var field = FindField(_sections.GetFields("binding", obj, persisted: true), path);
        if (field is null) return;
        SetBindingField(field, value);
    }

    private void SetBindingField(ConfigurationField field, object value)
    {
        var obj = _sections.GetSectionObject("binding");
        if (obj is null) return;

        _selfEditing = true;
        try
        {
            var rebuild = _sections.SetSectionField("binding", obj, field, value);
            if (rebuild)
                SyncFromModel(rebuildNumeric: true);
        }
        finally
        {
            _selfEditing = false;
        }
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
