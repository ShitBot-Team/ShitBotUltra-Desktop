using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class ImportsPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public ImportsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;

    public ImportsPage(ImportsViewModel viewModel)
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
        I18n.LanguageChanged += SyncLocalizedTexts;
        SyncLocalizedTexts();
        if (!ViewModel.HasSelectedSources) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(ImportsViewModel.StatusMessage)
                or nameof(ImportsViewModel.NetworksText)
                or nameof(ImportsViewModel.ReportSummary)
                or nameof(ImportsViewModel.PageText))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        NetworksBannerText.Text = I18n.Text(ViewModel.NetworksText);
        ReportSummaryBannerText.Text = I18n.Text(ViewModel.ReportSummary);
        PageBannerText.Text = I18n.Text(ViewModel.PageText);
    }

    private void OnSourceSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: ImportSourceRow source })
            ViewModel.SelectedSourceId = source.Id;
    }

    private Task<bool> ConfirmAsync(string title, string content, string action) =>
        ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text(title),
            I18n.Text(content),
            I18n.Text(action),
            I18n.Text("Cancel"));

    private async void OnRefresh(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.SourcesBelongToCurrentSession && ViewModel.HasSelectedSources &&
            !await ConfirmAsync("Change Core source list?", "The selected sources and network mappings belong to the previous Core connection.", "Load current Core"))
            return;
        await ViewModel.RefreshAsync();
    }

    private async void OnUpload(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await DesktopFilePicker.PickAsync(".db", ".sqlite", ".sqlite3");
            if (file is not null) await ViewModel.UploadAsync(file);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex.Message;
        }
    }

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Delete staged source?", "Core deletes its uploaded copy. The original file is unchanged.", "Delete copy"))
            await ViewModel.DeleteSourceAsync();
    }

    private async void OnPreview(object? sender, RoutedEventArgs e) => await ViewModel.PreviewAsync();
    private async void OnRead(object? sender, RoutedEventArgs e) => await ViewModel.ReadReportAsync();

    private async void OnCommit(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Commit this preview?", "Core will check the preview and create a backup before importing the ready rows.", "Commit"))
            await ViewModel.CommitAsync();
    }

    private async void OnRestore(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Restore this import?", "Core restores eligible rows as one transaction and rejects conflicting changes.", "Restore"))
            await ViewModel.RestoreAsync();
    }

    private void OnExcludeConflicts(object? sender, RoutedEventArgs e) => ViewModel.ExcludeConflicts();
    private void OnClearExclusions(object? sender, RoutedEventArgs e) => ViewModel.ClearExclusions();
    private void OnPrevious(object? sender, RoutedEventArgs e) => ViewModel.PreviousPage();
    private void OnNext(object? sender, RoutedEventArgs e) => ViewModel.NextPage();
}
