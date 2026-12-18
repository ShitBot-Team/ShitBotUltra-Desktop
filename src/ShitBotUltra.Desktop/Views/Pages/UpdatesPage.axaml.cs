using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class UpdatesPage : UserControl, IDraftPage
{
    public bool HasUnsavedChanges => ViewModel.IsBusy;
    public LocalizationService I18n => LocalizationService.Current;
    public UpdatesViewModel ViewModel { get; }

    public UpdatesPage(UpdatesViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = ViewModel;

        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        I18n.LanguageChanged += SyncLocalizedTexts;
        SyncLocalizedTexts();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(UpdatesViewModel.DesktopVersion)
                or nameof(UpdatesViewModel.DesktopMessage)
                or nameof(UpdatesViewModel.DesktopStage)
                or nameof(UpdatesViewModel.Message)
                or nameof(UpdatesViewModel.HostStatus))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        DesktopVersionText.Text = I18n.Text(ViewModel.DesktopVersion);
        DesktopMessageText.Text = I18n.Text(ViewModel.DesktopMessage);
        DesktopStageText.Text = I18n.Text(ViewModel.DesktopStage);
        HostMessageText.Text = I18n.Text(ViewModel.Message);
        HostStatusText.Text = I18n.Text(ViewModel.HostStatus);
    }

    private async void OnCheck(object? sender, RoutedEventArgs e) => await ViewModel.CheckAsync();

    private async void OnViewDesktopWhatsChanged(object? sender, RoutedEventArgs e)
    {
        try
        {
            var (fromVer, toVer, entries, url) = await ViewModel.PrepareDesktopChangelogForDialogAsync();
            await WhatsChangedDialog.ShowAsync(
                ModalDialog.RequireOwner(),
                I18n.Text("Desktop What's Changed"),
                fromVer,
                toVer,
                entries,
                url);
        }
        catch (Exception ex)
        {
            ViewModel.DesktopMessage = ex.Message;
        }
    }

    private async void OnViewHostWhatsChanged(object? sender, RoutedEventArgs e)
    {
        try
        {
            var (fromVer, toVer, entries, url) = await ViewModel.PrepareHostChangelogForDialogAsync();
            await WhatsChangedDialog.ShowAsync(
                ModalDialog.RequireOwner(),
                I18n.Text("Core Host What's Changed"),
                fromVer,
                toVer,
                entries,
                url);
        }
        catch (Exception ex)
        {
            ViewModel.Message = ex.Message;
        }
    }

    private async void OnInstall(object? sender, RoutedEventArgs e)
    {
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Update the connected Core host?"),
            string.Format(I18n.Text("Ask the connected host to verify and install version {0}. It may stop or restart its service. This does not update Desktop."), ViewModel.CandidateVersion),
            I18n.Text("Ask host to install"),
            I18n.Text("Cancel")))
        {
            await ViewModel.InstallAsync();
        }
    }
}
