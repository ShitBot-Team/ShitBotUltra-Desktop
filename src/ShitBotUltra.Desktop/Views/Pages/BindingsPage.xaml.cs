using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class BindingsPage : Page, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public BindingsViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsSaving;
    public BindingsPage(BindingsViewModel viewModel) { ViewModel = viewModel; InitializeComponent(); Loaded += OnLoaded; }
    private async void OnLoaded(object sender, RoutedEventArgs e) { if (ViewModel.IsConnected && !ViewModel.IsDirty) await ViewModel.RefreshAsync(); }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();
    private async void OnNetworkChanged(object sender, SelectionChangedEventArgs e) { if (!ViewModel.IsBusy) await ViewModel.LoadAsync(); }
    private async void OnPrevious(object sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object sender, RoutedEventArgs e) => await ViewModel.NextAsync();
    private async void OnOpenAddDialog(object sender, RoutedEventArgs e)
    {
        ViewModel.ResetDraft();

        var networkLabel = ViewModel.SelectedNetwork?.Label ?? I18n.Text("Choose a network first.");
        var nameBox = new TextBox { Header = I18n.Text("Player name"), PlaceholderText = "Steve" };
        var uuidBox = new TextBox { Header = ViewModel.PlayerUuidHeader, PlaceholderText = "00000000-0000-0000-0000-000000000000" };
        var playerRow = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
            }
        };
        Grid.SetColumn(nameBox, 0);
        Grid.SetColumn(uuidBox, 1);
        playerRow.Children.Add(nameBox);
        playerRow.Children.Add(uuidBox);

        var kindBox = new ComboBox
        {
            Header = I18n.Text("Access method"),
            ItemsSource = ViewModel.IdentityKinds,
            DisplayMemberPath = "Label",
            SelectedValuePath = "Id",
            SelectedValue = ViewModel.OwnerKind,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var appBox = new ComboBox
        {
            Header = I18n.Text("Official application / AppID"),
            ItemsSource = ViewModel.OfficialApplications,
            DisplayMemberPath = "Label",
            SelectedValuePath = "Id",
            SelectedValue = ViewModel.SelectedAppId,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var officialHint = new TextBlock
        {
            Text = I18n.Text("Application choices come from the saved configuration. Verify the AppID matches the running adapter."),
            Style = (Style)Application.Current.Resources["UltraMutedText"],
            TextWrapping = TextWrapping.Wrap
        };

        var platformBox = new TextBox { Header = I18n.Text("Identity platform") };
        var scopeBox = new TextBox { Header = I18n.Text("Identity scope / AppID") };
        var accountBox = new TextBox { Header = I18n.Text("Account ID") };
        var ownerRow = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
            }
        };
        Grid.SetColumn(platformBox, 0);
        Grid.SetColumn(scopeBox, 1);
        Grid.SetColumn(accountBox, 2);
        ownerRow.Children.Add(platformBox);
        ownerRow.Children.Add(scopeBox);
        ownerRow.Children.Add(accountBox);

        var errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["UltraDangerBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        void SyncForm()
        {
            var scopedApps = ViewModel.ScopedApplications
                .Where(item => (ViewModel.OwnerKind == "discord" && item.Id.StartsWith("discord:", StringComparison.Ordinal))
                    || (ViewModel.OwnerKind is "official" or "channel" && item.Id.StartsWith("qq:", StringComparison.Ordinal)))
                .Select(item => new shitbotteam.ultra.desktop.Models.IdentityOption(item.Id[(item.Id.IndexOf(':') + 1)..], item.Text))
                .ToArray();
            var scopedVis = ViewModel.UsesScopedIdentity ? Visibility.Visible : Visibility.Collapsed;
            appBox.ItemsSource = scopedApps;
            appBox.SelectedValue = ViewModel.SelectedAppId;
            appBox.Visibility = scopedApps.Length > 0 ? scopedVis : Visibility.Collapsed;
            officialHint.Visibility = scopedVis;
            ownerRow.Visibility = ViewModel.HasOwner ? Visibility.Visible : Visibility.Collapsed;
            platformBox.Text = ViewModel.OwnerPlatform;
            platformBox.IsEnabled = ViewModel.CanEditPlatform;
            scopeBox.Text = ViewModel.OwnerScope;
            scopeBox.IsEnabled = ViewModel.CanEditScope;
            accountBox.Text = ViewModel.OwnerId;
        }

        kindBox.SelectionChanged += (_, _) =>
        {
            if (kindBox.SelectedValue is string kind) ViewModel.OwnerKind = kind;
            SyncForm();
        };
        appBox.SelectionChanged += (_, _) =>
        {
            if (appBox.SelectedValue is string appId) ViewModel.SelectedAppId = appId;
            scopeBox.Text = ViewModel.OwnerScope;
        };
        SyncForm();

        var panel = new StackPanel { Spacing = 12, MinWidth = 520 };
        panel.Children.Add(new TextBlock
        {
            Text = I18n.Text("Game network") + ": " + networkLabel,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(new TextBlock
        {
            Text = I18n.Text("The selected network is the target. Official QQ identities use the application AppID as scope and author.id as the account ID; they are separate from numeric QQ accounts."),
            Style = (Style)Application.Current.Resources["UltraMutedText"],
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(playerRow);
        panel.Children.Add(kindBox);
        panel.Children.Add(appBox);
        panel.Children.Add(officialHint);
        panel.Children.Add(ownerRow);
        panel.Children.Add(errorText);

        var dialog = new ContentDialog
        {
            Title = I18n.Text("Add a binding or whitelist record"),
            Content = new ScrollViewer { MaxHeight = 560, Content = panel },
            PrimaryButtonText = I18n.Text("Add to selected network"),
            CloseButtonText = I18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                ViewModel.PlayerName = nameBox.Text;
                ViewModel.PlayerUuid = uuidBox.Text.Trim();
                ViewModel.OwnerPlatform = platformBox.Text.Trim();
                ViewModel.OwnerScope = scopeBox.Text.Trim();
                ViewModel.OwnerId = accountBox.Text.Trim();
                await ViewModel.AddCoreAsync();
            }
            catch (Exception ex)
            {
                errorText.Text = I18n.Text(ex.Message);
                errorText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            ViewModel.ResetDraft();
        }
    }
    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedBinding is null) return;
        var dialog = new ContentDialog { Title = I18n.Text("Revoke this record?"), Content = ViewModel.SelectedBinding.Name + "\n" + I18n.Text("Core may kick the player when kick-on-unbind is enabled."), PrimaryButtonText = I18n.Text("Revoke"), CloseButtonText = I18n.Text("Cancel"), DefaultButton = ContentDialogButton.Close, XamlRoot = XamlRoot };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.RemoveAsync();
    }
    private async void OnExport(object sender, RoutedEventArgs e)
    { try { await ManagementPageFiles.SaveTextAsync("bindings", ViewModel.ExportBindings()); } catch (Exception ex) { ViewModel.StatusMessage = ex.Message; } }
}
