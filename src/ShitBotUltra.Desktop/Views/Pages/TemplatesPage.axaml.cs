using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class TemplatesPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public TemplatesViewModel ViewModel { get; }
    private string _selectedFile = "";
    private byte[]? _previewBytes;
    public bool HasUnsavedChanges => ViewModel.IsDirty || ViewModel.IsSaving;

    public TemplatesPage(TemplatesViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PreviewInvalidated += ClearPreview;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncLocalizedTexts;
        SyncLocalizedTexts();
        if (!ViewModel.IsDirty) ViewModel.RefreshCommand.Execute(null);
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PreviewInvalidated -= ClearPreview;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
        ClearPreview();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(TemplatesViewModel.StatusMessage)
                or nameof(TemplatesViewModel.BrowserStatusSummary)
                or nameof(TemplatesViewModel.BrowserTaskText))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        BrowserStatusBannerText.Text = I18n.Text(ViewModel.BrowserStatusSummary);
        BrowserTaskBannerText.Text = I18n.Text(ViewModel.BrowserTaskText);
    }

    private void ClearPreview()
    {
        _previewBytes = null;
        if (PreviewImage.Source is Bitmap oldBitmap)
            oldBitmap.Dispose();
        PreviewImage.Source = null;
        ViewModel.HasPreview = false;
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: TemplateRow row })
        {
            ViewModel.SelectedId = row.Id;
            if (!ViewModel.IsDirty && !ViewModel.IsBusy && !string.Equals(ViewModel.CurrentId, row.Id, StringComparison.Ordinal))
            {
                try
                {
                    await ViewModel.OpenAsync();
                }
                catch
                {
                    // RunAsync updates StatusMessage on error.
                }
            }
        }
    }

    private void OnFileSelected(object? sender, SelectionChangedEventArgs e)
    {
        _selectedFile = (sender as ListBox)?.SelectedItem as string ?? "";
    }

    private Task<bool> ConfirmAsync(string title, string content, string action) =>
        ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text(title),
            I18n.Text(content),
            I18n.Text(action),
            I18n.Text("Cancel"));

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.IsDirty && !await ConfirmAsync("Discard template draft?", "Loading another template replaces the current unsaved file and style edits.", "Discard and load"))
            return;
        await ViewModel.OpenAsync();
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (ViewModel.IsDirty && !await ConfirmAsync("Discard template draft?", "Loading another template replaces the current unsaved file and style edits.", "Discard and load"))
                return;
            var path = await DesktopFilePicker.PickAsync(".zip");
            if (path is not null) await ViewModel.ImportAsync(path);
        }
        catch (Exception ex)
        {
            ViewModel.StatusMessage = ex.Message;
        }
    }

    private async void OnLoadFiles(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.FileDirty && !await ConfirmAsync("Discard file draft?", "Loading another version replaces the current file draft.", "Discard and load"))
            return;
        await ViewModel.LoadFilesAsync();
    }

    private async void OnOpenFile(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.FileDirty && !await ConfirmAsync("Discard file draft?", "Reading a file replaces the current file draft.", "Discard and read"))
            return;
        var path = string.IsNullOrEmpty(_selectedFile) ? ViewModel.FilePath : _selectedFile;
        await ViewModel.OpenFileAsync(path);
    }

    private async void OnSaveFile(object? sender, RoutedEventArgs e) => await ViewModel.SaveFileAsync(false);

    private async void OnDeleteFile(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Delete this file from a new draft?", "The published version is unchanged until a version is published.", "Delete"))
            await ViewModel.SaveFileAsync(true);
    }

    private async void OnDefaults(object? sender, RoutedEventArgs e) => await ViewModel.SaveDefaultsAsync();

    private async void OnPublish(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Publish selected version?", "The selected saved version becomes the published template.", "Publish"))
            await ViewModel.PublishAsync(false);
    }

    private async void OnRestore(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Restore built-in template?", "Core will restore the built-in published version; saved drafts remain available.", "Restore"))
            await ViewModel.PublishAsync(true);
    }

    private async void OnProvider(object? sender, RoutedEventArgs e) => await ViewModel.ProviderAsync();

    private async void OnRender(object? sender, RoutedEventArgs e)
    {
        var bytes = await ViewModel.RenderAsync();
        if (bytes is null) return;
        try
        {
            if (PreviewImage.Source is Bitmap oldBitmap)
                oldBitmap.Dispose();
            using var stream = new MemoryStream(bytes, writable: false);
            PreviewImage.Source = new Bitmap(stream);
            _previewBytes = bytes;
        }
        catch (Exception ex)
        {
            ClearPreview();
            ViewModel.StatusMessage = $"Could not display the preview: {ex.Message}";
        }
    }

    private async void OnSavePreview(object? sender, RoutedEventArgs e)
    {
        if (_previewBytes is null) return;
        try { await DesktopFilePicker.SaveImageAsync(_previewBytes); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }

    private async void OnRefreshBrowser(object? sender, RoutedEventArgs e) => await ViewModel.RefreshBrowserStateAsync();
    private async void OnLoadBrowserVersions(object? sender, RoutedEventArgs e) => await ViewModel.LoadBrowserVersionsAsync();
    private async void OnDownloadBrowser(object? sender, RoutedEventArgs e) => await ViewModel.DownloadBrowserAsync();
    private async void OnCancelBrowserDownload(object? sender, RoutedEventArgs e) => await ViewModel.CancelBrowserDownloadAsync();
    private async void OnProbeApplyBrowser(object? sender, RoutedEventArgs e) => await ViewModel.ProbeAndApplyBrowserAsync();

    private async void OnUninstallBrowser(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Uninstall managed ChromeHeadlessShell?", "Core will remove the managed ChromeHeadlessShell directory and clear its configured browser path.", "Uninstall"))
            await ViewModel.UninstallBrowserAsync();
    }
}
