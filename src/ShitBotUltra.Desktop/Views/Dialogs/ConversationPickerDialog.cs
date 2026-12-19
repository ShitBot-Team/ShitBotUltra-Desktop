using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using shitbotteam.ultra.desktop.Views.Controls;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class ConversationPickerDialog
{
    public static async Task<ObservedConversationChoice?> ShowAsync(Window owner, SectionsViewModel sections)
    {
        var i18n = LocalizationService.Current;
        await sections.RefreshConversationsAsync();

        var searchBox = new TextBox
        {
            Watermark = i18n.Text("Search connection, kind or conversation ID..."),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var statusText = new TextBlock
        {
            Text = i18n.Text(sections.ConversationStatus),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };
        statusText.Classes.Add("ultra-muted");

        var list = new ListBox
        {
            MinHeight = 220,
            MaxHeight = 320
        };

        void RebuildItems()
        {
            var prev = list.SelectedItem as ObservedConversationChoice;
            var query = searchBox.Text?.Trim() ?? "";
            list.Items.Clear();
            foreach (var item in sections.Conversations)
            {
                if (!string.IsNullOrEmpty(query) && !item.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;
                list.Items.Add(item);
            }
            if (prev is not null)
                list.SelectedItem = list.Items.OfType<ObservedConversationChoice>().FirstOrDefault(x => x.Label == prev.Label);
            if (list.SelectedItem is null && list.Items.Count > 0)
                list.SelectedIndex = 0;
        }

        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<ObservedConversationChoice>((choice, _) =>
        {
            var stack = new StackPanel { Spacing = 2, Margin = new Thickness(4, 5) };
            stack.Children.Add(new TextBlock
            {
                Text = choice?.Label ?? "",
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            var convId = choice?.Conversation["id"]?.ToString() ?? "";
            var scope = choice?.Conversation["scope"]?.ToString() ?? "";
            var sub = string.Join(" · ", new[] { choice?.ConnectionId ?? "", scope, convId }.Where(s => !string.IsNullOrEmpty(s)));
            if (!string.IsNullOrEmpty(sub))
            {
                var subBlock = new TextBlock { Text = sub, FontSize = 11 };
                subBlock.Classes.Add("ultra-muted");
                stack.Children.Add(subBlock);
            }
            return stack;
        });

        RebuildItems();
        searchBox.TextChanged += (_, _) => RebuildItems();

        var refreshBtn = new Button { Content = i18n.Text("Refresh discovery") };
        refreshBtn.Classes.Add("ultra-secondary");
        refreshBtn.Click += async (_, _) =>
        {
            refreshBtn.IsEnabled = false;
            try
            {
                await sections.RefreshConversationsAsync();
                statusText.Text = i18n.Text(sections.ConversationStatus);
                RebuildItems();
            }
            finally
            {
                refreshBtn.IsEnabled = true;
            }
        };

        var headerRow = new Grid { ColumnSpacing = 10 };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        headerRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(searchBox, 0);
        Grid.SetColumn(refreshBtn, 1);
        headerRow.Children.Add(searchBox);
        headerRow.Children.Add(refreshBtn);

        var hintText = new TextBlock
        {
            Text = i18n.Text("Click to highlight a discovered conversation, or double-click / click Use selected address."),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        hintText.Classes.Add("ultra-muted");

        ObservedConversationChoice? picked = null;
        var host = new StackPanel { Spacing = 10 };
        host.Children.Add(statusText);
        host.Children.Add(headerRow);
        host.Children.Add(list);
        host.Children.Add(hintText);

        // Reuse ModalDialog for consistent glass chrome; double-clicking an item finds the parent Window and closes cleanly.
        list.DoubleTapped += (_, e) =>
        {
            if (DesktopUiHelpers.IsListBoxItemDoubleTap(e)
                && list.SelectedItem is ObservedConversationChoice choice
                && TopLevel.GetTopLevel(list) is Window dlg
                && !ReferenceEquals(dlg, owner))
            {
                picked = choice;
                dlg.Close();
            }
        };

        await ModalDialog.ShowCustomAsync(
            owner,
            i18n.Text("Use a received conversation"),
            host,
            i18n.Text("Use selected address"),
            null,
            i18n.Text("Cancel"),
            _ =>
            {
                if (list.SelectedItem is not ObservedConversationChoice choice)
                    return Task.FromResult<string?>(i18n.Text("Select a discovered conversation first."));
                picked = choice;
                return Task.FromResult<string?>(null);
            },
            minWidth: 540,
            maxWidth: 720);

        return picked;
    }
}
