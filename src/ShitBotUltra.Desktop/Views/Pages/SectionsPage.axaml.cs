using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class SectionsPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public SectionsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;

    private bool _loaded;
    private bool _syncingPicker;
    private bool _rendering;
    private int _columns = 2;

    public SectionsPage(SectionsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        SyncSectionPicker();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        _loaded = true;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ((INotifyCollectionChanged)ViewModel.Records).CollectionChanged += OnRecordsCollectionChanged;
        I18n.LanguageChanged += OnLanguageChanged;

        SyncSectionPicker();
        SyncStatusText();

        if (!ViewModel.HasDocument)
            await ViewModel.LoadAsync();
        RenderEditor();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        _loaded = false;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ((INotifyCollectionChanged)ViewModel.Records).CollectionChanged -= OnRecordsCollectionChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        SyncSectionPicker();
        SyncStatusText();
        RenderEditor();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SectionsViewModel.StatusMessage))
            SyncStatusText();

        if (e.PropertyName is nameof(SectionsViewModel.SelectedSection)
            or nameof(SectionsViewModel.SelectedRecord)
            or nameof(SectionsViewModel.SectionsText)
            or nameof(SectionsViewModel.IsSingleObject)
            or nameof(SectionsViewModel.HasDocument))
        {
            SyncSectionPickerSelection();
            RenderEditor();
        }
    }

    private void OnRecordsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        EmptyRecordsText.IsVisible = ViewModel.Records.Count == 0;
    }

    private void SyncStatusText()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
    }

    private void SyncSectionPicker()
    {
        _syncingPicker = true;
        try
        {
            SectionPicker.Items.Clear();
            foreach (var choice in SectionsViewModel.SectionChoices)
            {
                var item = new ComboBoxItem
                {
                    Tag = choice.Value,
                    Content = I18n.Text(choice.Label)
                };
                SectionPicker.Items.Add(item);
                if (choice.Value == ViewModel.SelectedSection)
                    SectionPicker.SelectedItem = item;
            }
            if (SectionPicker.SelectedItem is null && SectionPicker.Items.Count > 0)
                SectionPicker.SelectedIndex = 0;
        }
        finally
        {
            _syncingPicker = false;
        }
    }

    private void SyncSectionPickerSelection()
    {
        _syncingPicker = true;
        try
        {
            foreach (var obj in SectionPicker.Items)
            {
                if (obj is ComboBoxItem item && item.Tag as string == ViewModel.SelectedSection)
                {
                    SectionPicker.SelectedItem = item;
                    break;
                }
            }
        }
        finally
        {
            _syncingPicker = false;
        }
    }

    private void OnSectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingPicker || SectionPicker.SelectedItem is not ComboBoxItem { Tag: string section })
            return;
        ViewModel.SelectedSection = section;
        RenderEditor();
    }

    private void OnEditorSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var cols = e.NewSize.Width >= 700 ? 2 : 1;
        if (cols == _columns) return;
        _columns = cols;
        RenderEditor();
    }

    private void RenderEditor()
    {
        if (!_loaded) return;
        _rendering = true;
        try
        {
            EmptyRecordsText.IsVisible = ViewModel.Records.Count == 0;
            EditorFieldsContainer.IsEnabled = !ViewModel.HasAdvancedDraft && ViewModel.IsCurrentSession;
            EditorFields.Children.Clear();
            EditorFields.ColumnDefinitions.Clear();
            EditorFields.RowDefinitions.Clear();

            if (!ViewModel.IsSingleObject || ViewModel.CurrentRecord is null) return;

            var choice = SectionsViewModel.SectionChoices.FirstOrDefault(c => c.Value == ViewModel.SelectedSection);
            EditorTitle.Text = I18n.Text(choice?.Label ?? ViewModel.SelectedSection);
            EditorHint.Text = I18n.Text(!ViewModel.HasDocument
                ? "Load configuration to begin."
                : ViewModel.HasAdvancedDraft
                    ? "Apply or discard the advanced JSON draft before editing forms."
                    : "Changes stay in this page until you save the configuration.");

            for (var col = 0; col < _columns; col++)
                EditorFields.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var fields = ViewModel.GetFields();
            for (var index = 0; index < fields.Count; index++)
            {
                if (index % _columns == 0)
                    EditorFields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var editor = RecordEditorDialog.CreateFieldControl(
                    I18n,
                    ViewModel.CurrentRecord,
                    fields[index],
                    () => _rendering,
                    (field, value) => ViewModel.SetField(field, value),
                    RenderEditor);
                Grid.SetColumn(editor, index % _columns);
                Grid.SetRow(editor, index / _columns);
                EditorFields.Children.Add(editor);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            EditorFields.Children.Clear();
            EditorHint.Text = I18n.Text("The record has an incompatible JSON shape. Repair it in the advanced editor.");
        }
        finally
        {
            _rendering = false;
        }
    }

    private async void OnLoad(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty && !await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Discard section draft?"),
            I18n.Text("Reloading replaces the unsaved configuration forms and advanced JSON draft."),
            I18n.Text("Discard and reload"),
            I18n.Text("Keep draft")))
        {
            return;
        }
        await ViewModel.LoadAsync(discardDraft: true);
        RenderEditor();
    }

    private async Task OpenRecordDialogAsync(ConfigurationRecordRow? existingRow)
    {
        if (!ViewModel.HasDocument || !ViewModel.IsCurrentSession)
        {
            ViewModel.StatusMessage = "Load configuration for the current Core connection first.";
            return;
        }
        if (ViewModel.HasAdvancedDraft)
        {
            ViewModel.StatusMessage = "Apply or discard the advanced JSON draft before editing forms.";
            return;
        }
        try
        {
            await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), ViewModel, ViewModel.SelectedSection, existingRow);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex.Message;
        }
    }

    private async void OnAdd(object? sender, RoutedEventArgs e) => await OpenRecordDialogAsync(null);

    private async void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRecord is not null) await OpenRecordDialogAsync(ViewModel.SelectedRecord);
    }

    private async void OnEditRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Control ctl && (ctl.Tag as ConfigurationRecordRow ?? ctl.DataContext as ConfigurationRecordRow) is { } row)
        {
            ViewModel.SelectedRecord = row;
            await OpenRecordDialogAsync(row);
        }
    }

    private async void OnRecordDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ViewModel.SelectedRecord is not null) await OpenRecordDialogAsync(ViewModel.SelectedRecord);
    }

    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRecord is null) return;
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Remove the selected record?"),
            I18n.Text("Removal changes this draft only. Core rejects saving if another record still references it."),
            I18n.Text("Remove selected"),
            I18n.Text("Cancel")))
        {
            ViewModel.RemoveRecord();
        }
    }

    private async void OnTestDatabase(object? sender, RoutedEventArgs e) => await ViewModel.TestDatabaseAsync();
    private async void OnSaveSmtpSecret(object? sender, RoutedEventArgs e) { await ViewModel.SaveSmtpSecretAsync(); RenderEditor(); }
    private async void OnTestSmtp(object? sender, RoutedEventArgs e) => await ViewModel.TestSmtpAsync();
    private void OnApplyAdvanced(object? sender, RoutedEventArgs e) { ViewModel.ApplyAdvancedDraft(); RenderEditor(); }
    private void OnDiscardAdvanced(object? sender, RoutedEventArgs e) { ViewModel.DiscardAdvancedDraft(); RenderEditor(); }
    private async void OnSave(object? sender, RoutedEventArgs e) => await ViewModel.SaveAsync();

    private async void OnSaveAndRestart(object? sender, RoutedEventArgs e)
    {
        await ViewModel.SaveAsync();
        var main = App.GetService<MainViewModel>();
        if (main.IsManagedProcess)
            await main.RestartCoreCommand.ExecuteAsync(null);
    }
}
