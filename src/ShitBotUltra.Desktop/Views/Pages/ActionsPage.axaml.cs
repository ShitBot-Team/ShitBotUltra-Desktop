using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class ActionsPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public ActionsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsExecuting;

    public ActionsPage(ActionsViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncStatusText;
        SyncStatusText();
        if (ViewModel.IsConnected && !ViewModel.IsDirty) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncStatusText;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ActionsViewModel.StatusMessage))
            SyncStatusText();
    }

    private void SyncStatusText()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
    }

    private async void OnRefresh(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OnExecute(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedAction is null || ViewModel.SelectedNode is null) return;
        if (ViewModel.SelectedAction.ChangesState)
        {
            if (!await ModalDialog.ShowConfirmAsync(
                ModalDialog.RequireOwner(),
                I18n.Text("Send this game action?"),
                $"{ViewModel.SelectedNode.Id} · {I18n.Text(ViewModel.SelectedAction.Label)}",
                I18n.Text("Send once"),
                I18n.Text("Cancel")))
            {
                return;
            }
        }
        await ViewModel.ExecuteAsync();
    }
}
