using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class BindingsPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public BindingsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsSaving;

    public BindingsPage(BindingsViewModel viewModel)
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
        if (ViewModel.IsConnected && !ViewModel.IsDirty) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(BindingsViewModel.StatusMessage) or nameof(BindingsViewModel.PageText))
        {
            SyncLocalizedTexts();
        }
    }

    private void SyncLocalizedTexts()
    {
        StatusBannerText.Text = I18n.Text(ViewModel.StatusMessage);
        PageBannerText.Text = I18n.Text(ViewModel.PageText);
    }

    private async void OnRefresh(object? sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OnNetworkChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!ViewModel.IsBusy) await ViewModel.LoadAsync();
    }

    private async void OnPrevious(object? sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object? sender, RoutedEventArgs e) => await ViewModel.NextAsync();

    private async void OnOpenAddDialog(object? sender, RoutedEventArgs e)
    {
        ViewModel.ResetDraft();

        var networkLabel = ViewModel.SelectedNetwork?.Label ?? I18n.Text("Choose a network first.");
        var nameBox = new TextBox { Watermark = "Steve" };
        var uuidBox = new TextBox { Watermark = "00000000-0000-0000-0000-000000000000" };
        var playerRow = new Grid { ColumnSpacing = 12 };
        playerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        playerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var nameField = ModalDialog.LabeledControl(I18n.Text("Player name"), nameBox);
        var uuidField = ModalDialog.LabeledControl(ViewModel.PlayerUuidHeader, uuidBox);
        Grid.SetColumn(nameField, 0);
        Grid.SetColumn(uuidField, 1);
        playerRow.Children.Add(nameField);
        playerRow.Children.Add(uuidField);

        var kindBox = new ComboBox
        {
            ItemsSource = ViewModel.IdentityKinds,
            ItemTemplate = new FuncDataTemplate<IdentityOption>((item, _) => new TextBlock { Text = item?.Label ?? "" }),
            SelectedItem = ViewModel.IdentityKinds.FirstOrDefault(i => i.Id == ViewModel.OwnerKind),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var kindField = ModalDialog.LabeledControl(I18n.Text("Access method"), kindBox);

        var appBox = new ComboBox
        {
            ItemTemplate = new FuncDataTemplate<IdentityOption>((item, _) => new TextBlock { Text = item?.Label ?? "" }),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var appField = ModalDialog.LabeledControl(I18n.Text("Official application / AppID"), appBox);

        var officialHint = new TextBlock
        {
            Text = I18n.Text("Application choices come from the saved configuration. Verify the AppID matches the running adapter."),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        officialHint.Classes.Add("ultra-muted");

        var platformBox = new TextBox();
        var scopeBox = new TextBox();
        var accountBox = new TextBox();
        var ownerRow = new Grid { ColumnSpacing = 12 };
        ownerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        ownerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        ownerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        var pField = ModalDialog.LabeledControl(I18n.Text("Identity platform"), platformBox);
        var sField = ModalDialog.LabeledControl(I18n.Text("Identity scope / AppID"), scopeBox);
        var aField = ModalDialog.LabeledControl(I18n.Text("Account ID"), accountBox);
        Grid.SetColumn(pField, 0);
        Grid.SetColumn(sField, 1);
        Grid.SetColumn(aField, 2);
        ownerRow.Children.Add(pField);
        ownerRow.Children.Add(sField);
        ownerRow.Children.Add(aField);

        var syncing = false;
        void SyncForm()
        {
            syncing = true;
            try
            {
                var scopedApps = ViewModel.ScopedApplications
                    .Where(item => (ViewModel.OwnerKind == "discord" && item.Id.StartsWith("discord:", StringComparison.Ordinal))
                        || (ViewModel.OwnerKind is "official" or "channel" && item.Id.StartsWith("qq:", StringComparison.Ordinal)))
                    .Select(item => new IdentityOption(item.Id[(item.Id.IndexOf(':') + 1)..], item.Text))
                    .ToArray();
                var scopedVisible = ViewModel.UsesScopedIdentity;
                appBox.ItemsSource = scopedApps;
                appBox.SelectedItem = scopedApps.FirstOrDefault(i => i.Id == ViewModel.SelectedAppId);
                appField.IsVisible = scopedVisible && scopedApps.Length > 0;
                officialHint.IsVisible = scopedVisible;
                ownerRow.IsVisible = ViewModel.HasOwner;
                platformBox.Text = ViewModel.OwnerPlatform;
                platformBox.IsEnabled = ViewModel.CanEditPlatform;
                scopeBox.Text = ViewModel.OwnerScope;
                scopeBox.IsEnabled = ViewModel.CanEditScope;
                accountBox.Text = ViewModel.OwnerId;
            }
            finally
            {
                syncing = false;
            }
        }

        kindBox.SelectionChanged += (_, _) =>
        {
            if (syncing || kindBox.SelectedItem is not IdentityOption option) return;
            ViewModel.OwnerKind = option.Id;
            SyncForm();
        };
        appBox.SelectionChanged += (_, _) =>
        {
            if (syncing || appBox.SelectedItem is not IdentityOption option) return;
            ViewModel.SelectedAppId = option.Id;
            scopeBox.Text = ViewModel.OwnerScope;
        };
        SyncForm();

        var hintText = new TextBlock
        {
            Text = I18n.Text("The selected network is the target. Official QQ identities use the application AppID as scope and author.id as the account ID; they are separate from numeric QQ accounts."),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        hintText.Classes.Add("ultra-muted");

        var panel = new StackPanel { Spacing = 12, MinWidth = 520 };
        panel.Children.Add(new TextBlock
        {
            Text = $"{I18n.Text("Game network")}: {networkLabel}",
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(hintText);
        panel.Children.Add(playerRow);
        panel.Children.Add(kindField);
        panel.Children.Add(appField);
        panel.Children.Add(officialHint);
        panel.Children.Add(ownerRow);

        var result = await ModalDialog.ShowCustomAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Add a binding or whitelist record"),
            new ScrollViewer { MaxHeight = 560, Content = panel },
            I18n.Text("Add to selected network"),
            null,
            I18n.Text("Cancel"),
            async _ =>
            {
                try
                {
                    ViewModel.PlayerName = nameBox.Text ?? "";
                    ViewModel.PlayerUuid = (uuidBox.Text ?? "").Trim();
                    ViewModel.OwnerPlatform = (platformBox.Text ?? "").Trim();
                    ViewModel.OwnerScope = (scopeBox.Text ?? "").Trim();
                    ViewModel.OwnerId = (accountBox.Text ?? "").Trim();
                    await ViewModel.AddCoreAsync();
                    return null;
                }
                catch (Exception ex)
                {
                    return I18n.Text(ex.Message);
                }
            },
            minWidth: 560,
            maxWidth: 700);

        if (result != ModalResult.Primary)
            ViewModel.ResetDraft();
    }

    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedBinding is null) return;
        if (await ModalDialog.ShowConfirmAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Revoke this record?"),
            $"{ViewModel.SelectedBinding.Name}\n{I18n.Text("Core may kick the player when kick-on-unbind is enabled.")}",
            I18n.Text("Revoke"),
            I18n.Text("Cancel")))
        {
            await ViewModel.RemoveAsync();
        }
    }

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        try { await DesktopFilePicker.SaveTextAsync("bindings", ViewModel.ExportBindings()); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }
}
