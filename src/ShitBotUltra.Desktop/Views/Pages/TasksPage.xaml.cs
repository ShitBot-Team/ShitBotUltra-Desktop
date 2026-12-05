using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class TasksPage : Page, IDraftPage
{
    public shitbotteam.ultra.desktop.Services.LocalizationService I18n => shitbotteam.ultra.desktop.Services.LocalizationService.Current;
    public TasksViewModel ViewModel { get; }
    private readonly SectionsViewModel _sections;
    public bool HasUnsavedChanges => ViewModel.IsExecuting || ViewModel.HasUncertainResult;
    public Visibility BusyVisibility(bool busy) => busy ? Visibility.Visible : Visibility.Collapsed;
    public TasksPage(TasksViewModel viewModel, SectionsViewModel sections)
    {
        ViewModel = viewModel;
        _sections = sections;
        InitializeComponent();
        Loaded += async (_, _) => { if (!ViewModel.HasSnapshot) await ViewModel.RefreshAsync(); };
    }

    private async Task OpenTaskModalAsync(bool createNew)
    {
        if (!_sections.HasDocument || !_sections.IsCurrentSession) await _sections.LoadAsync();
        if (!_sections.HasDocument)
        {
            ViewModel.StatusMessage = _sections.StatusMessage;
            return;
        }
        if (_sections.HasAdvancedDraft)
        {
            ViewModel.StatusMessage = "Apply or discard the advanced JSON draft before editing forms.";
            return;
        }

        ConfigurationRecordRow? row = null;
        if (!createNew)
        {
            if (string.IsNullOrWhiteSpace(ViewModel.SelectedId))
            {
                ViewModel.StatusMessage = "Select a task first.";
                return;
            }
            row = _sections.FindRecordRow("tasks", ViewModel.SelectedId);
            if (row is null)
            {
                ViewModel.StatusMessage = "The selected task is not present in the current configuration draft.";
                return;
            }
        }

        if (await RecordEditorDialog.ShowAsync(XamlRoot, _sections, "tasks", row))
        {
            await ViewModel.RefreshAsync();
            ViewModel.StatusMessage = _sections.StatusMessage;
        }
    }

    private async void OnNewTask(object sender, RoutedEventArgs e) => await OpenTaskModalAsync(createNew: true);
    private async void OnEditTask(object sender, RoutedEventArgs e) => await OpenTaskModalAsync(createNew: false);
    private async void OnTaskDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(ViewModel.SelectedId)) await OpenTaskModalAsync(createNew: false);
    }
    private void OnSelected(object sender, SelectionChangedEventArgs e)
    { if (((ListView)sender).SelectedItem is ScheduledTaskRow item) ViewModel.SelectedId = item.Id; }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnQuery(object sender, RoutedEventArgs e) => await ViewModel.QueryPendingAsync();
    private async void OnRun(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog { Title = I18n.Text("Run the selected task once?"), Content = I18n.Text("This can send a message or execute a game action. It does not change the next scheduled time."),
            PrimaryButtonText = I18n.Text("Run once"), CloseButtonText = I18n.Text("Cancel"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.ExecuteAsync();
    }
    private async void OnAcknowledge(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.HasUncertainResult) return;
        var dialog = new ContentDialog { Title = I18n.Text("Release the previous request?"), Content = I18n.Text("Confirm that you checked the target and know whether the previous action happened. Releasing it permits another execution, which could otherwise repeat the action."),
            PrimaryButtonText = I18n.Text("I verified the outcome"), CloseButtonText = I18n.Text("Keep blocked"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) ViewModel.AcknowledgeVerified();
    }
}
