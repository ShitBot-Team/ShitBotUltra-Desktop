using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class SectionsPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public SectionsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;
    private bool _rendering;
    private int _columns = 1;

    public SectionsPage(SectionsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public Visibility BusyVisibility(bool busy) => busy ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BoolVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.EditorChanged += RenderEditor;
        ViewModel.PropertyChanged += OnViewModelChanged;
        I18n.LanguageChanged += OnLanguageChanged;
        RenderSectionChoices();
        RenderEditor();
        if (!ViewModel.HasDocument || !ViewModel.IsCurrentSession && !ViewModel.IsDirty) await ViewModel.LoadAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.EditorChanged -= RenderEditor;
        ViewModel.PropertyChanged -= OnViewModelChanged;
        I18n.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        RenderSectionChoices();
        foreach (var row in ViewModel.Records) row.RefreshLabel();
        RenderEditor();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SectionsViewModel.HasAdvancedDraft))
            EditorFieldsContainer.IsEnabled = !ViewModel.HasAdvancedDraft && ViewModel.IsCurrentSession;
    }

    private void RenderSectionChoices()
    {
        _rendering = true;
        try
        {
            SectionPicker.Items.Clear();
            foreach (var choice in SectionsViewModel.SectionChoices)
            {
                var item = new ComboBoxItem { Content = I18n.Text(choice.Label), Tag = choice.Value };
                SectionPicker.Items.Add(item);
                if (choice.Value == ViewModel.SelectedSection) SectionPicker.SelectedItem = item;
            }
        }
        finally { _rendering = false; }
    }

    private void OnSectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_rendering && SectionPicker.SelectedItem is ComboBoxItem { Tag: string section }) ViewModel.SelectedSection = section;
    }

    private void OnRecordChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rendering) return;
        if (RecordsList.SelectedItem is null && ViewModel.Records.Count > 0 && ViewModel.SelectedRecord is not null && e.AddedItems.Count == 0)
        {
            return;
        }
        var selected = RecordsList.SelectedItem as ConfigurationRecordRow;
        if (!ReferenceEquals(selected, ViewModel.SelectedRecord))
            ViewModel.SelectedRecord = selected;
    }

    private void OnEditorSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var columns = e.NewSize.Width >= 760 ? 2 : 1;
        if (columns != _columns) { _columns = columns; RenderEditor(); }
    }

    private void RenderEditor()
    {
        if (!IsLoaded) return;
        _rendering = true;
        try
        {
            RecordsList.SelectedItem = ViewModel.SelectedRecord;
            RecordCard.Visibility = ViewModel.IsCollection ? Visibility.Visible : Visibility.Collapsed;
            EmptyRecordsText.Visibility = ViewModel.Records.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EditorFieldsContainer.IsEnabled = !ViewModel.HasAdvancedDraft && ViewModel.IsCurrentSession;
            EditorFields.Children.Clear();
            EditorFields.ColumnDefinitions.Clear();
            EditorFields.RowDefinitions.Clear();

            if (!ViewModel.IsSingleObject || ViewModel.CurrentRecord is null) return;

            EditorTitle.Text = I18n.Text(SectionsViewModel.SectionChoices.First(choice => choice.Value == ViewModel.SelectedSection).Label);
            EditorHint.Text = I18n.Text(!ViewModel.HasDocument ? "Load configuration to begin."
                : ViewModel.HasAdvancedDraft ? "Apply or discard the advanced JSON draft before editing forms."
                : "Changes stay in this page until you save the configuration.");

            for (var column = 0; column < _columns; column++) EditorFields.ColumnDefinitions.Add(new ColumnDefinition());
            var fields = ViewModel.GetFields();
            for (var index = 0; index < fields.Count; index++)
            {
                if (index % _columns == 0) EditorFields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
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
        finally { _rendering = false; }
    }

    private async void OnLoad(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty)
        {
            var dialog = new ContentDialog
            {
                Title = I18n.Text("Discard section draft?"), Content = I18n.Text("Reloading replaces the unsaved configuration forms and advanced JSON draft."),
                PrimaryButtonText = I18n.Text("Discard and reload"), CloseButtonText = I18n.Text("Keep draft"),
                DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        }
        await ViewModel.LoadAsync(discardDraft: true);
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
            await RecordEditorDialog.ShowAsync(XamlRoot, ViewModel, ViewModel.SelectedSection, existingRow);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex.Message;
        }
    }

    private async void OnAdd(object sender, RoutedEventArgs e) => await OpenRecordDialogAsync(null);
    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRecord is not null) await OpenRecordDialogAsync(ViewModel.SelectedRecord);
    }
    private async void OnEditRow(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ConfigurationRecordRow row })
        {
            ViewModel.SelectedRecord = row;
            await OpenRecordDialogAsync(row);
        }
    }
    private async void OnRecordDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedRecord is not null) await OpenRecordDialogAsync(ViewModel.SelectedRecord);
    }
    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRecord is null) return;
        var dialog = new ContentDialog
        {
            Title = I18n.Text("Remove the selected record?"), Content = I18n.Text("Removal changes this draft only. Core rejects saving if another record still references it."),
            PrimaryButtonText = I18n.Text("Remove selected"), CloseButtonText = I18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) ViewModel.RemoveRecord();
    }
    private void OnApplyAdvanced(object sender, RoutedEventArgs e) => ViewModel.ApplyAdvancedDraft();
    private void OnDiscardAdvanced(object sender, RoutedEventArgs e) => ViewModel.DiscardAdvancedDraft();
    private async void OnSave(object sender, RoutedEventArgs e) => await ViewModel.SaveAsync();
}
