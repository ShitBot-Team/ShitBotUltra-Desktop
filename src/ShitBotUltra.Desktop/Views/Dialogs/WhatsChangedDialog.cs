using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class WhatsChangedDialog
{
    public static string FormatCombinedNotes(IReadOnlyList<ReleaseChangelogEntry> entries) =>
        DisplayFormatters.FormatCombinedChangelogNotes(entries);

    public static async Task ShowAsync(
        Window owner,
        string title,
        string? fromVersion,
        string? toVersion,
        IReadOnlyList<ReleaseChangelogEntry> entries,
        Uri? fallbackReleasesUrl = null)
    {
        var i18n = LocalizationService.Current;
        var zh = i18n.IsChinese;

        var rangeBadgeText = !string.IsNullOrWhiteSpace(fromVersion) && !string.IsNullOrWhiteSpace(toVersion)
            ? $"{fromVersion}  →  {toVersion}"
            : (!string.IsNullOrWhiteSpace(toVersion) ? toVersion : (!string.IsNullOrWhiteSpace(fromVersion) ? fromVersion : "Latest"));

        var headerRow = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var subtitle = new TextBlock
        {
            Text = entries.Count > 0
                ? (zh
                    ? $"共汇总 {entries.Count} 个版本的更新内容（按版本号倒序排列）。"
                    : $"Aggregated changelog across {entries.Count} release(s), ordered newest first.")
                : i18n.Text("No release notes were found for this version range."),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        subtitle.Classes.Add("ultra-muted");
        Grid.SetColumn(subtitle, 0);

        var badge = new Border
        {
            Background = Brush("UltraAccentSoftBrush"),
            BorderBrush = Brush("UltraGlassBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(12, 5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = rangeBadgeText,
                Foreground = Brush("UltraAccentBrush"),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold
            }
        };
        Grid.SetColumn(badge, 1);
        headerRow.Children.Add(subtitle);
        headerRow.Children.Add(badge);

        var listPanel = new StackPanel { Spacing = 12 };
        if (entries.Count == 0)
        {
            var emptyCard = new Border
            {
                Child = new TextBlock
                {
                    Text = i18n.Text("No intermediate release notes are available for this range."),
                    TextWrapping = TextWrapping.Wrap
                }
            };
            emptyCard.Classes.Add("ultra-subcard");
            listPanel.Children.Add(emptyCard);
        }
        else
        {
            foreach (var entry in entries)
            {
                listPanel.Children.Add(BuildEntryCard(entry, i18n));
            }
        }

        var scroll = new ScrollViewer
        {
            MaxHeight = 460,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = listPanel
        };

        var rootContent = new StackPanel { Spacing = 14, MinWidth = 560, MaxWidth = 740 };
        rootContent.Children.Add(headerRow);
        rootContent.Children.Add(scroll);

        var githubUrl = ResolveSafeGitHubUri(entries.FirstOrDefault()?.Url) ?? ResolveSafeGitHubUri(fallbackReleasesUrl?.AbsoluteUri);

        var result = await ModalDialog.ShowCustomAsync(
            owner,
            title,
            rootContent,
            i18n.Text("Got it"),
            githubUrl is not null ? i18n.Text("Open on GitHub") : null,
            i18n.Text("Close"),
            isPrimary =>
            {
                if (!isPrimary && githubUrl is not null)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo { FileName = githubUrl.AbsoluteUri, UseShellExecute = true })?.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }
                return Task.FromResult<string?>(null);
            },
            minWidth: 620,
            maxWidth: 800);
        _ = result;
    }

    private static Control BuildEntryCard(ReleaseChangelogEntry entry, LocalizationService i18n)
    {
        var cardBody = new StackPanel { Spacing = 8 };

        var topRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };

        var versionBadge = new Border
        {
            Background = Brush("UltraAccentSoftBrush"),
            BorderBrush = Brush("UltraGlassBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(entry.Version) ? "Release" : entry.Version,
                Foreground = Brush("UltraAccentBrush"),
                FontSize = 12,
                FontWeight = FontWeight.Bold
            }
        };
        Grid.SetColumn(versionBadge, 0);
        topRow.Children.Add(versionBadge);

        var nameText = new TextBlock
        {
            Text = !string.IsNullOrWhiteSpace(entry.Name)
                && !string.Equals(entry.Name.Trim(), entry.Version.Trim(), StringComparison.OrdinalIgnoreCase)
                ? entry.Name.Trim()
                : string.Empty,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(nameText, 1);
        topRow.Children.Add(nameText);

        var rightRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (entry.PublishedAt is { } published && published != default)
        {
            var dateText = new TextBlock
            {
                Text = DisplayFormatters.FormatTimestamp(published),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            dateText.Classes.Add("ultra-muted");
            rightRow.Children.Add(dateText);
        }

        if (ResolveSafeGitHubUri(entry.Url) is { } safeUri)
        {
            var linkBtn = new Button
            {
                Content = i18n.Text("GitHub"),
                Padding = new Thickness(9, 3),
                MinHeight = 24,
                FontSize = 11
            };
            linkBtn.Classes.Add("ultra-secondary");
            linkBtn.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo { FileName = safeUri.AbsoluteUri, UseShellExecute = true })?.Dispose(); }
                catch (Exception) { }
            };
            rightRow.Children.Add(linkBtn);
        }
        Grid.SetColumn(rightRow, 2);
        topRow.Children.Add(rightRow);

        cardBody.Children.Add(topRow);

        var notesText = string.IsNullOrWhiteSpace(entry.Notes)
            ? i18n.Text("No release notes were provided for this version.")
            : entry.Notes.Trim();
        cardBody.Children.Add(new SelectableTextBlock
        {
            Text = notesText,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            FontSize = 12.5
        });

        var card = new Border { Child = cardBody };
        card.Classes.Add("ultra-subcard");
        return card;
    }

    private static Uri? ResolveSafeGitHubUri(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return null;
        return uri;
    }

    private static IBrush Brush(string key) =>
        Application.Current is { } app
        && app.TryFindResource(key, app.ActualThemeVariant, out var value)
        && value is IBrush brush
            ? brush
            : Brushes.Transparent;
}
