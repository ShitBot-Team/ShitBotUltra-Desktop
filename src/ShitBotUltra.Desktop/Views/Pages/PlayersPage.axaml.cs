using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Dialogs;

namespace shitbotteam.ultra.desktop.Views.Pages;

public sealed partial class PlayersPage : UserControl, IDraftPage
{
    public LocalizationService I18n => LocalizationService.Current;
    public PlayersViewModel ViewModel { get; }
    public bool HasUnsavedChanges => ViewModel.IsDirty;

    public PlayersPage(PlayersViewModel viewModel)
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
        if (ViewModel.IsConnected) await ViewModel.RefreshAsync();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        I18n.LanguageChanged -= SyncLocalizedTexts;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(PlayersViewModel.StatusMessage) or nameof(PlayersViewModel.PageText))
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

    private async void OnOnlineChanged(object? sender, RoutedEventArgs e)
    {
        if (IsLoaded && !ViewModel.IsBusy) await ViewModel.ChangeOnlineAsync();
    }

    private async void OnPrevious(object? sender, RoutedEventArgs e) => await ViewModel.PreviousAsync();
    private async void OnNext(object? sender, RoutedEventArgs e) => await ViewModel.NextAsync();
    private async void OnInventory(object? sender, RoutedEventArgs e) => await ViewModel.ReadInventoryAsync();

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        try { await DesktopFilePicker.SaveTextAsync("players", ViewModel.ExportPlayers()); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }

    private async void OnExportInventory(object? sender, RoutedEventArgs e)
    {
        try { await DesktopFilePicker.SaveTextAsync("inventory", ViewModel.ExportInventory()); }
        catch (Exception ex) { ViewModel.StatusMessage = ex.Message; }
    }

    private async void OnRefreshPasswordResets(object? sender, RoutedEventArgs e) =>
        await ViewModel.RefreshPasswordResetsAsync();

    private async void OnResetPassword(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedNetwork is null)
        {
            ViewModel.StatusMessage = "Choose a network first.";
            return;
        }

        var defaultPlayer = ViewModel.SelectedPlayer?.Name ?? ViewModel.InventoryName ?? "";
        var playerBox = new TextBox
        {
            Text = defaultPlayer,
            Watermark = I18n.Text("Exact Minecraft player name")
        };

        var nodePicker = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        nodePicker.Items.Add(new ComboBoxItem { Tag = "", Content = I18n.Text("Auto select node") });
        foreach (var node in ViewModel.SelectedNetwork.Nodes)
        {
            var label = string.IsNullOrWhiteSpace(node.ServerId) ? node.Id : $"{node.ServerId} ({node.Id})";
            nodePicker.Items.Add(new ComboBoxItem { Tag = node.Id, Content = label });
        }
        nodePicker.SelectedIndex = 0;
        if (!string.IsNullOrWhiteSpace(ViewModel.SelectedPlayer?.NodeId))
        {
            foreach (var obj in nodePicker.Items)
            {
                if (obj is ComboBoxItem item && string.Equals(item.Tag as string, ViewModel.SelectedPlayer.NodeId, StringComparison.Ordinal))
                {
                    nodePicker.SelectedItem = item;
                    break;
                }
            }
        }

        var deliveryPicker = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        deliveryPicker.Items.Add(new ComboBoxItem { Tag = "admin", Content = I18n.Text("Admin console (return password here)") });
        deliveryPicker.Items.Add(new ComboBoxItem { Tag = "auto", Content = I18n.Text("Auto (Private message / Email)") });
        deliveryPicker.Items.Add(new ComboBoxItem { Tag = "private_message", Content = I18n.Text("Bot private message") });
        deliveryPicker.Items.Add(new ComboBoxItem { Tag = "email", Content = I18n.Text("Recovery email (SMTP)") });
        deliveryPicker.Items.Add(new ComboBoxItem { Tag = "both", Content = I18n.Text("Both private message & email") });
        deliveryPicker.SelectedIndex = 0;

        var customPasswordBox = new TextBox
        {
            PasswordChar = '●',
            Watermark = I18n.Text("Leave blank to generate a random temporary password")
        };
        var forceChangeCheck = new CheckBox
        {
            Content = I18n.Text("Require player to change password on next login"),
            IsChecked = true
        };
        var reasonBox = new TextBox
        {
            Watermark = I18n.Text("Optional audit reason")
        };

        var form = new StackPanel { Spacing = 12, MinWidth = 460 };
        form.Children.Add(ModalDialog.LabeledControl(I18n.Text("Player name"), playerBox));
        form.Children.Add(ModalDialog.LabeledControl(I18n.Text("Target node"), nodePicker));
        form.Children.Add(ModalDialog.LabeledControl(I18n.Text("Delivery mode"), deliveryPicker));
        form.Children.Add(ModalDialog.LabeledControl(I18n.Text("Custom new password (optional)"), customPasswordBox));
        form.Children.Add(forceChangeCheck);
        form.Children.Add(ModalDialog.LabeledControl(I18n.Text("Reason (optional)"), reasonBox));

        PasswordResetOutcome? outcome = null;
        var modalResult = await ModalDialog.ShowCustomAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Reset player password"),
            form,
            I18n.Text("Reset password"),
            null,
            I18n.Text("Cancel"),
            async _ =>
            {
                var targetNode = (nodePicker.SelectedItem as ComboBoxItem)?.Tag as string;
                var mode = ((deliveryPicker.SelectedItem as ComboBoxItem)?.Tag as string) ?? "admin";
                outcome = await ViewModel.TriggerPasswordResetAsync(
                    playerBox.Text ?? "",
                    targetNode,
                    customPasswordBox.Text,
                    mode,
                    forceChangeCheck.IsChecked == true,
                    reasonBox.Text);
                return null;
            },
            minWidth: 500,
            maxWidth: 660);

        if (modalResult == ModalResult.Primary && outcome is not null)
        {
            await ShowPasswordResetOutcomeDialogAsync(outcome);
        }
    }

    private async Task ShowPasswordResetOutcomeDialogAsync(PasswordResetOutcome outcome)
    {
        var zh = I18n.IsChinese;
        var summary = new StackPanel { Spacing = 10, MinWidth = 460 };

        var delivered = outcome.DeliveredVia is { Length: > 0 }
            ? string.Join(", ", outcome.DeliveredVia.Select(DisplayFormatters.PasswordDeliveryModeLabel))
            : DisplayFormatters.PasswordDeliveryModeLabel(outcome.DeliveryMode);
        var pluginInfo = string.IsNullOrWhiteSpace(outcome.Plugin) ? outcome.ExecutionMode : $"{outcome.ExecutionMode} ({outcome.Plugin})";
        var lines = new List<string>
        {
            zh ? $"玩家：{outcome.PlayerName} · 网络：{outcome.NetworkId} · 节点：{outcome.NodeId}" : $"Player: {outcome.PlayerName} · Network: {outcome.NetworkId} · Node: {outcome.NodeId}",
            zh ? $"执行方式：{pluginInfo}" : $"Execution: {pluginInfo}",
            zh ? $"投递渠道：{delivered}" : $"Delivered via: {delivered}",
            zh ? $"强制改密：{(outcome.RequireForceChange ? $"已要求（插件已执行：{(outcome.ForceChangeApplied ? "是" : "否")}）" : "否")}"
               : $"Force change: {(outcome.RequireForceChange ? $"Required (plugin applied: {(outcome.ForceChangeApplied ? "Yes" : "No")})" : "No")}"
        };

        summary.Children.Add(new SelectableTextBlock
        {
            Text = string.Join("\n", lines),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20
        });

        if (!string.IsNullOrWhiteSpace(outcome.GeneratedPassword))
        {
            var pwBox = new TextBox
            {
                Text = outcome.GeneratedPassword,
                IsReadOnly = true
            };
            pwBox.Classes.Add("ultra-mono");
            var copyBtn = new Button
            {
                Content = I18n.Text("Copy password")
            };
            copyBtn.Classes.Add("ultra-secondary");
            copyBtn.Click += async (_, _) =>
            {
                await ModalDialog.CopyTextAsync(copyBtn, outcome.GeneratedPassword);
                copyBtn.Content = I18n.Text("Copied");
            };

            var pwRow = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions = new ColumnDefinitions("*,Auto")
            };
            Grid.SetColumn(pwBox, 0);
            Grid.SetColumn(copyBtn, 1);
            pwRow.Children.Add(pwBox);
            pwRow.Children.Add(copyBtn);

            summary.Children.Add(ModalDialog.LabeledControl(I18n.Text("Temporary password (copy now, not stored in audit log)"), pwRow));
        }

        if (outcome.Warnings is { Length: > 0 })
        {
            var warnText = new TextBlock
            {
                Text = string.Join("\n", outcome.Warnings),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12
            };
            if (Application.Current is { } app && app.TryFindResource("UltraWarningBrush", app.ActualThemeVariant, out var wb) && wb is IBrush wBrush)
                warnText.Foreground = wBrush;
            summary.Children.Add(warnText);
        }

        await ModalDialog.ShowCustomAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Password reset result"),
            summary,
            I18n.Text("Got it"),
            null,
            I18n.Text("Close"),
            null,
            minWidth: 500,
            maxWidth: 680);
    }

    private async void OnSetRecoveryEmail(object? sender, RoutedEventArgs e)
    {
        var defaultPlayer = ViewModel.SelectedPlayer?.Name ?? ViewModel.InventoryName ?? "";
        await OpenRecoveryEmailDialogAsync(defaultPlayer, ViewModel.FindRecoveryEmailForPlayer(defaultPlayer));
    }

    private async void OnEditRecoveryEmailRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Control ctl && (ctl.Tag as PlayerRecoveryEmailRow ?? ctl.DataContext as PlayerRecoveryEmailRow) is { } row)
            await OpenRecoveryEmailDialogAsync(row.PlayerName, row.Email);
    }

    private async Task OpenRecoveryEmailDialogAsync(string initialPlayer, string? initialEmail)
    {
        if (ViewModel.SelectedNetwork is null)
        {
            ViewModel.StatusMessage = "Choose a network first.";
            return;
        }

        var playerBox = new TextBox
        {
            Text = initialPlayer,
            Watermark = I18n.Text("Exact Minecraft player name")
        };
        var emailBox = new TextBox
        {
            Text = initialEmail ?? "",
            Watermark = "player@qq.com"
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 440 };
        panel.Children.Add(new TextBlock
        {
            Text = I18n.Text("Set or update the player's recovery email address for password reset notifications."),
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(ModalDialog.LabeledControl(I18n.Text("Player name"), playerBox));
        panel.Children.Add(ModalDialog.LabeledControl(I18n.Text("Recovery email"), emailBox));

        await ModalDialog.ShowCustomAsync(
            ModalDialog.RequireOwner(),
            I18n.Text("Set recovery email"),
            panel,
            I18n.Text("Save"),
            null,
            I18n.Text("Cancel"),
            async _ =>
            {
                await ViewModel.SetRecoveryEmailAsync(playerBox.Text ?? "", emailBox.Text ?? "");
                return null;
            });
    }
}
