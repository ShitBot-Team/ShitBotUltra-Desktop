using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Controls;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class TasksPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public TasksViewModel ViewModel { get; }
    private readonly SectionsViewModel _sections;
    private bool _subscribed;
    public bool HasUnsavedChanges => ViewModel.IsExecuting || ViewModel.HasUncertainResult;

    public TasksPage(TasksViewModel viewModel, SectionsViewModel sections)
    {
        ViewModel = viewModel;
        _sections = sections;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed)
        {
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            I18n.LanguageChanged += SyncLocalizedTexts;
            _subscribed = true;
        }
        SyncLocalizedTexts();
        if (!ViewModel.HasSnapshot) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (!_subscribed) return;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
        _subscribed = false;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(TasksViewModel.StatusMessage) or nameof(TasksViewModel.SchedulerStatus))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        SchedulerStatusText.Text = I18n.Text(ViewModel.SchedulerStatus);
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

        if (await RecordEditorDialog.ShowAsync(ModalDialog.RequireOwner(), _sections, "tasks", row))
        {
            await ViewModel.RefreshAsync();
            ViewModel.StatusMessage = _sections.StatusMessage;
        }
    }

    private async void OnNewTask(object? sender, RoutedEventArgs e) => await OpenTaskModalAsync(createNew: true);
    private async void OnEditTask(object? sender, RoutedEventArgs e) => await OpenTaskModalAsync(createNew: false);

    private async void OnTaskDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DesktopUiHelpers.IsListBoxItemDoubleTap(e) && !string.IsNullOrWhiteSpace(ViewModel.SelectedId))
            await OpenTaskModalAsync(createNew: false);
    }

    private void OnSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: ScheduledTaskRow item })
            ViewModel.SelectedId = item.Id;
    }

    private async void OnRefresh(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnQuery(object? sender, RoutedEventArgs e) => await ViewModel.QueryPendingAsync();

    private async void OnRun(object? sender, RoutedEventArgs e)
    {
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Run the selected task once?"),
            I18n.Text("This can send a message or execute a game action. It does not change the next scheduled time."),
            I18n.Text("Run once"),
            I18n.Text("Cancel")))
        {
            await ViewModel.ExecuteAsync();
        }
    }

    private async void OnAcknowledge(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.HasUncertainResult) return;
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Release the previous request?"),
            I18n.Text("Confirm that you checked the target and know whether the previous action happened. Releasing it permits another execution, which could otherwise repeat the action."),
            I18n.Text("I verified the outcome"),
            I18n.Text("Keep blocked")))
        {
            ViewModel.AcknowledgeVerified();
        }
    }
}
