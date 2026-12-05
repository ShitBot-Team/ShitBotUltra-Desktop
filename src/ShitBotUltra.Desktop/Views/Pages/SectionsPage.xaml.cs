using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class SectionsPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public SectionsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsBusy || SecretBox.Password.Length > 0;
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
        ViewModel.ClearSecret();
        SecretBox.Password = "";
        SecretValueExpander.IsExpanded = false;
    }

    private void OnLanguageChanged() { RenderSectionChoices(); RenderEditor(); }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SectionsViewModel.HasAdvancedDraft))
            EditorFields.IsEnabled = !ViewModel.HasAdvancedDraft && ViewModel.IsCurrentSession;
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
        if (!_rendering) ViewModel.SelectedRecord = RecordsList.SelectedItem as ConfigurationRecordRow;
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
            DiscoveryCard.Visibility = ViewModel.SelectedSection == "routes" ? Visibility.Visible : Visibility.Collapsed;
            var connection = ViewModel.CurrentRecord?["connection_id"]?.ToString();
            ConversationPicker.ItemsSource = ViewModel.Conversations
                .Where(item => string.IsNullOrEmpty(connection) || item.ConnectionId == connection).ToArray();
            EditorTitle.Text = I18n.Text(SectionsViewModel.SectionChoices.First(choice => choice.Value == ViewModel.SelectedSection).Label);
            EditorHint.Text = I18n.Text(!ViewModel.HasDocument ? "Load configuration to begin."
                : ViewModel.CurrentRecord is null ? "Choose a record above, or add a new one."
                : ViewModel.HasAdvancedDraft ? "Apply or discard the advanced JSON draft before editing forms."
                : "Changes stay in this page until you save the configuration.");
            EditorFields.IsEnabled = !ViewModel.HasAdvancedDraft && ViewModel.IsCurrentSession;
            EditorFields.Children.Clear();
            EditorFields.ColumnDefinitions.Clear();
            EditorFields.RowDefinitions.Clear();
            for (var column = 0; column < _columns; column++) EditorFields.ColumnDefinitions.Add(new ColumnDefinition());
            var fields = ViewModel.GetFields();
            for (var index = 0; index < fields.Count; index++)
            {
                if (index % _columns == 0) EditorFields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var editor = CreateField(fields[index]);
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

    private FrameworkElement CreateField(ConfigurationField field)
    {
        var panel = new StackPanel { Spacing = 7 };
        panel.Children.Add(new TextBlock { Text = I18n.Text(field.Label), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (field.Kind == ConfigurationFieldKind.Boolean)
        {
            var toggle = new CheckBox { Content = I18n.Text("Enabled"), IsChecked = ViewModel.FieldChecked(field), IsEnabled = !field.ReadOnly };
            toggle.Checked += (_, _) => { if (!_rendering) ViewModel.SetField(field, true); };
            toggle.Unchecked += (_, _) => { if (!_rendering) ViewModel.SetField(field, false); };
            panel.Children.Add(toggle);
        }
        else if (field.Kind == ConfigurationFieldKind.Choice)
        {
            var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !field.ReadOnly };
            var value = ViewModel.FieldValue(field);
            var choices = (field.Choices ?? []).ToList();
            if (!string.IsNullOrEmpty(value) && choices.All(choice => choice.Value != value)) choices.Add(new ConfigurationChoice(value, value));
            combo.Items.Add(new ComboBoxItem { Content = I18n.Text("Choose a value"), Tag = "", IsEnabled = false });
            foreach (var choice in choices)
            {
                var item = new ComboBoxItem { Content = I18n.Text(choice.Label), Tag = choice.Value };
                combo.Items.Add(item);
                if (choice.Value == value) combo.SelectedItem = item;
            }
            if (combo.SelectedItem is null) combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) =>
            {
                if (!_rendering && combo.SelectedItem is ComboBoxItem { Tag: string selected }) ViewModel.SetField(field, selected);
            };
            panel.Children.Add(combo);
        }
        else if (field.Kind == ConfigurationFieldKind.Flags)
        {
            var list = new StackPanel { Spacing = 5 };
            uint.TryParse(ViewModel.FieldValue(field), out var mask);
            foreach (var choice in field.Choices ?? [])
            {
                var bit = uint.Parse(choice.Value, System.Globalization.CultureInfo.InvariantCulture);
                var check = new CheckBox { Content = I18n.Text(choice.Label), IsChecked = (mask & bit) != 0, IsEnabled = !field.ReadOnly };
                void Changed(bool selected)
                {
                    if (_rendering) return;
                    uint.TryParse(ViewModel.FieldValue(field), out var current);
                    var next = selected ? current | bit : current & ~bit;
                    ViewModel.SetField(field, next.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    RenderEditor();
                }
                check.Checked += (_, _) => Changed(true);
                check.Unchecked += (_, _) => Changed(false);
                list.Children.Add(check);
            }
            var bitmask = new TextBox { Text = ViewModel.FieldValue(field), IsReadOnly = field.ReadOnly };
            bitmask.TextChanged += (_, _) => { if (!_rendering) ViewModel.SetField(field, bitmask.Text); };
            list.Children.Add(new Expander { Header = I18n.Text("Advanced event bitmask"), Content = bitmask, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
            panel.Children.Add(list);
        }
        else if (field.Kind == ConfigurationFieldKind.Choices)
        {
            var list = new StackPanel { Spacing = 5 };
            var values = ViewModel.FieldList(field);
            var choices = (field.Choices ?? []).ToList();
            foreach (var value in values.Where(value => choices.All(choice => choice.Value != value))) choices.Add(new ConfigurationChoice(value, value));
            foreach (var choice in choices)
            {
                var check = new CheckBox { Content = I18n.Text(choice.Label), IsChecked = values.Contains(choice.Value), IsEnabled = !field.ReadOnly };
                void Changed(bool selected)
                {
                    if (_rendering) return;
                    var current = ViewModel.FieldList(field).ToHashSet(StringComparer.Ordinal);
                    if (selected) current.Add(choice.Value); else current.Remove(choice.Value);
                    ViewModel.SetField(field, current.ToArray());
                }
                check.Checked += (_, _) => Changed(true);
                check.Unchecked += (_, _) => Changed(false);
                list.Children.Add(check);
            }
            if (field.Path == "roles" && values.Contains("admin"))
            {
                var migrate = new Button { Content = I18n.Text("Replace legacy admin role with moderator") };
                migrate.Click += (_, _) =>
                {
                    ViewModel.SetField(field, ViewModel.FieldList(field).Select(value => value == "admin" ? "moderator" : value).Distinct().ToArray());
                    RenderEditor();
                };
                list.Children.Add(migrate);
            }
            panel.Children.Add(list);
        }
        else
        {
            var list = field.Kind == ConfigurationFieldKind.StringList;
            var text = new TextBox
            {
                Text = list ? string.Join('\n', ViewModel.FieldList(field)) : ViewModel.FieldValue(field),
                IsReadOnly = field.ReadOnly, AcceptsReturn = list, TextWrapping = list ? TextWrapping.NoWrap : TextWrapping.Wrap,
                MinHeight = list ? 110 : 32, FontFamily = list ? new Microsoft.UI.Xaml.Media.FontFamily("Consolas") : FontFamily
            };
            text.TextChanged += (_, _) =>
            {
                if (!_rendering) ViewModel.SetField(field, list ? (object)(text.Text.Length == 0 ? Array.Empty<string>() : text.Text.Replace("\r", "").Split('\n')) : text.Text);
            };
            panel.Children.Add(text);
        }
        if (!string.IsNullOrEmpty(field.Hint))
            panel.Children.Add(new TextBlock { Text = I18n.Text(field.Hint), Style = (Style)Application.Current.Resources["UltraMutedText"] });
        return panel;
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

    private void OnAdd(object sender, RoutedEventArgs e) => ViewModel.AddRecord();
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
    private async void OnRefreshDiscovery(object sender, RoutedEventArgs e) { await ViewModel.RefreshConversationsAsync(); RenderEditor(); }
    private void OnUseConversation(object sender, RoutedEventArgs e)
    {
        if (ConversationPicker.SelectedItem is ObservedConversationChoice choice) ViewModel.UseConversation(choice);
    }
    private async void OnCreateSecret(object sender, RoutedEventArgs e)
    {
        var value = SecretBox.Password;
        SecretBox.Password = "";
        SecretValueExpander.IsExpanded = false;
        await ViewModel.CreateSecretAsync(value);
        if (!IsLoaded) ViewModel.ClearSecret();
    }
    private void OnClearSecret(object sender, RoutedEventArgs e)
    {
        ViewModel.ClearSecret(); SecretBox.Password = ""; SecretValueExpander.IsExpanded = false;
    }
}
