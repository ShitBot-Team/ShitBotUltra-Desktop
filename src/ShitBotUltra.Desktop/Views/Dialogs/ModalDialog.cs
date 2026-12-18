using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class ModalDialog
{
    public static Window RequireOwner() =>
        App.MainWindowInstance ?? throw new InvalidOperationException("Main window is unavailable.");

    public static async Task<bool> ShowConfirmAsync(
        Window owner,
        string title,
        string message,
        string primaryText,
        string cancelText)
    {
        var body = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20
        };
        var result = await ShowCustomAsync(owner, title, body, primaryText, null, cancelText, null);
        return result == ModalResult.Primary;
    }

    public static async Task<ModalResult> ShowCustomAsync(
        Window owner,
        string title,
        Control content,
        string primaryText,
        string? secondaryText,
        string cancelText,
        Func<bool, Task<string?>>? onSubmitAsync,
        double minWidth = 440,
        double maxWidth = 760)
    {
        var outcome = ModalResult.Cancel;
        var busy = false;

        var errorText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            FontSize = 12
        };
        errorText.Bind(TextBlock.ForegroundProperty, errorText.GetResourceObservable("UltraDangerBrush"));

        var primaryButton = new Button { Content = primaryText };
        primaryButton.Classes.Add("ultra-primary");

        Button? secondaryButton = null;
        if (!string.IsNullOrEmpty(secondaryText))
        {
            secondaryButton = new Button { Content = secondaryText };
            secondaryButton.Classes.Add("ultra-secondary");
        }

        var cancelButton = new Button { Content = cancelText, IsCancel = true };
        cancelButton.Classes.Add("ultra-secondary");

        var buttonsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Margin = new Thickness(0, 8, 0, 0)
        };
        if (secondaryButton is not null) buttonsPanel.Children.Add(secondaryButton);
        buttonsPanel.Children.Add(cancelButton);
        buttonsPanel.Children.Add(primaryButton);

        var rootPanel = new StackPanel
        {
            Spacing = 14,
            MinWidth = minWidth,
            MaxWidth = maxWidth
        };
        rootPanel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        rootPanel.Children.Add(content);
        rootPanel.Children.Add(errorText);
        rootPanel.Children.Add(buttonsPanel);

        var rootCard = new Border
        {
            Padding = new Thickness(24),
            Child = rootPanel
        };
        rootCard.Classes.Add("ultra-card");

        var dialog = new Window
        {
            Title = title,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            Padding = new Thickness(12),
            Content = rootCard
        };

        void SetBusy(bool flag)
        {
            busy = flag;
            primaryButton.IsEnabled = !flag;
            if (secondaryButton is not null) secondaryButton.IsEnabled = !flag;
            cancelButton.IsEnabled = !flag;
        }

        async Task HandleSubmitAsync(bool isPrimary)
        {
            if (busy) return;
            errorText.IsVisible = false;
            if (onSubmitAsync is null)
            {
                outcome = isPrimary ? ModalResult.Primary : ModalResult.Secondary;
                dialog.Close();
                return;
            }
            SetBusy(true);
            try
            {
                var err = await onSubmitAsync(isPrimary);
                if (!string.IsNullOrEmpty(err))
                {
                    errorText.Text = err;
                    errorText.IsVisible = true;
                    return;
                }
                outcome = isPrimary ? ModalResult.Primary : ModalResult.Secondary;
                dialog.Close();
            }
            catch (Exception ex)
            {
                errorText.Text = ex.Message;
                errorText.IsVisible = true;
            }
            finally
            {
                SetBusy(false);
            }
        }

        primaryButton.Click += async (_, _) => await HandleSubmitAsync(true);
        if (secondaryButton is not null)
            secondaryButton.Click += async (_, _) => await HandleSubmitAsync(false);
        cancelButton.Click += (_, _) => { if (!busy) dialog.Close(); };

        await dialog.ShowDialog(owner);
        return outcome;
    }

    public static async Task CopyTextAsync(Control anchor, string text)
    {
        var topLevel = TopLevel.GetTopLevel(anchor) ?? App.MainWindowInstance;
        if (topLevel?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    public static Control LabeledControl(string label, Control inner, string? hint = null)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        panel.Children.Add(inner);
        if (!string.IsNullOrWhiteSpace(hint))
        {
            var hintText = new TextBlock { Text = hint, FontSize = 11, TextWrapping = TextWrapping.Wrap };
            hintText.Classes.Add("ultra-muted");
            panel.Children.Add(hintText);
        }
        return panel;
    }
}

internal enum ModalResult
{
    Cancel,
    Primary,
    Secondary
}
