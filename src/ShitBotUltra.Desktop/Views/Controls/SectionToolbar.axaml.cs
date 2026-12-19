using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Controls;

public sealed partial class SectionToolbar : UserControl
{
    public LocalizationService I18n => LocalizationService.Current;
    private SectionsViewModel? _sections;
    private bool _subscribed;

    public SectionToolbar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private SectionsViewModel? ResolveViewModel() => DataContext as SectionsViewModel ?? App.GetService<SectionsViewModel>();

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        var resolved = ResolveViewModel();
        if (_subscribed && !ReferenceEquals(_sections, resolved))
            DetachEvents();

        if (!_subscribed)
        {
            _sections = resolved;
            if (_sections is not null)
            {
                _sections.PropertyChanged += OnViewModelPropertyChanged;
                _sections.DraftChanged += SyncState;
            }
            I18n.LanguageChanged += SyncState;
            _subscribed = true;
        }
        SyncState();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e) => DetachEvents();

    private void DetachEvents()
    {
        if (!_subscribed) return;
        if (_sections is not null)
        {
            _sections.PropertyChanged -= OnViewModelPropertyChanged;
            _sections.DraftChanged -= SyncState;
        }
        I18n.LanguageChanged -= SyncState;
        _sections = null;
        _subscribed = false;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(SectionsViewModel.StatusMessage)
                or nameof(SectionsViewModel.IsDirty)
                or nameof(SectionsViewModel.IsBusy)
                or nameof(SectionsViewModel.HasDocument)
                or nameof(SectionsViewModel.IsLiveHttpMode)
                or nameof(SectionsViewModel.RestartRequired)
                or nameof(SectionsViewModel.SelectedSection)
                or nameof(SectionsViewModel.IsErrorStatus))
        {
            SyncState();
        }
    }

    private void SyncState()
    {
        var vm = ResolveViewModel();
        if (vm is null) return;
        LivePill.IsVisible = vm.HasDocument && !vm.IsDirty && vm.IsLiveHttpMode && !vm.RestartRequired;
        DirtyPill.IsVisible = vm.HasDocument && vm.IsDirty;
        RestartPill.IsVisible = vm.HasDocument && !vm.IsDirty && vm.RestartRequired;
        OfflinePill.IsVisible = vm.HasDocument && !vm.IsDirty && !vm.IsLiveHttpMode;

        string hint;
        if (!vm.HasDocument || vm.IsErrorStatus)
            hint = I18n.Text(vm.StatusMessage);
        else if (vm.IsDirty)
            hint = I18n.Text(vm.IsLiveHttpMode
                ? "Click Save to apply immediately and persist to cache & database."
                : "Core is not connected. Changes write to local config.yaml for next startup.");
        else if (vm.RestartRequired)
            hint = I18n.Text("HTTP listener or database engine changed. Restart Core to switch connection.");
        else if (vm.IsLiveHttpMode)
            hint = string.Empty;
        else
            hint = I18n.Text("Core is not connected. Changes write to local config.yaml for next startup.");

        StatusText.Text = hint;
        ToolTip.SetTip(StatusText, hint);
        BusyBar.IsVisible = vm.IsBusy;
        DiscardButton.IsVisible = vm.IsDirty;
        MoreActionsButton.IsEnabled = !vm.IsBusy;
        DiscardButton.IsEnabled = !vm.IsBusy && vm.IsDirty;
        ReloadButton.IsEnabled = !vm.IsBusy;
        JsonButton.IsEnabled = !vm.IsBusy && vm.HasDocument;
        SaveButton.IsEnabled = !vm.IsBusy && vm.HasDocument && vm.IsDirty;
        SaveRestartButton.IsVisible = vm.RestartRequired || (vm.SelectedSection == "database" && vm.IsDirty);
        SaveRestartButton.IsEnabled = !vm.IsBusy && vm.HasDocument;
    }

    private void OnDiscard(object? sender, RoutedEventArgs e)
    {
        if (ResolveViewModel() is { IsDirty: true } vm)
            vm.DiscardDraftChanges();
    }

    private async void OnReload(object? sender, RoutedEventArgs e)
    {
        MoreActionsButton.Flyout?.Hide();
        if (ResolveViewModel() is not { } vm) return;
        if (vm.IsDirty && !await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Discard section draft?"),
            I18n.Text("Reloading replaces the unsaved configuration forms and advanced JSON draft."),
            I18n.Text("Discard and reload"),
            I18n.Text("Keep draft")))
        {
            return;
        }
        await vm.LoadAsync(discardDraft: true);
    }

    private async void OnOpenJson(object? sender, RoutedEventArgs e)
    {
        MoreActionsButton.Flyout?.Hide();
        if (ResolveViewModel() is not { } vm) return;
        await AdvancedJsonDialog.ShowAsync(ModalDialog.RequireOwner(), vm);
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (ResolveViewModel() is { } vm)
            await vm.SaveAsync();
    }

    private async void OnSaveAndRestart(object? sender, RoutedEventArgs e)
    {
        if (ResolveViewModel() is { } vm)
        {
            await vm.SaveAndRestartCoreAsync(async () =>
            {
                var main = App.GetService<MainViewModel>();
                if (!main.IsManagedProcess)
                {
                    vm.ReportError("This Core instance was not started by this Desktop session. Restart it from its own host.");
                    return;
                }
                await main.RestartCoreCommand.ExecuteAsync(null);
            });
        }
    }
}
