using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;
using Windows.ApplicationModel.DataTransfer;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class RecordEditorDialog
{
    public static FrameworkElement CreateFieldControl(
        LocalizationService i18n,
        JsonObject record,
        ConfigurationField field,
        Func<bool> isRendering,
        Action<ConfigurationField, object> setValue,
        Action onRebuild)
    {
        var panel = new StackPanel { Spacing = 7 };
        panel.Children.Add(new TextBlock
        {
            Text = i18n.Text(field.Label),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });

        if (field.Kind == ConfigurationFieldKind.Boolean)
        {
            var toggle = new CheckBox
            {
                Content = i18n.Text("Enabled"),
                IsChecked = SectionsViewModel.ReadFieldChecked(record, field),
                IsEnabled = !field.ReadOnly
            };
            toggle.Checked += (_, _) =>
            {
                if (!isRendering() && !SectionsViewModel.ReadFieldChecked(record, field)) setValue(field, true);
            };
            toggle.Unchecked += (_, _) =>
            {
                if (!isRendering() && SectionsViewModel.ReadFieldChecked(record, field)) setValue(field, false);
            };
            panel.Children.Add(toggle);
        }
        else if (field.Kind == ConfigurationFieldKind.Choice)
        {
            var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !field.ReadOnly };
            var value = SectionsViewModel.ReadFieldValue(record, field);
            var choices = (field.Choices ?? []).ToList();
            if (!string.IsNullOrEmpty(value) && choices.All(choice => choice.Value != value))
                choices.Add(new ConfigurationChoice(value, value));
            combo.Items.Add(new ComboBoxItem { Content = i18n.Text("Choose a value"), Tag = "", IsEnabled = false });
            foreach (var choice in choices)
            {
                var item = new ComboBoxItem { Content = i18n.Text(choice.Label), Tag = choice.Value };
                combo.Items.Add(item);
                if (choice.Value == value) combo.SelectedItem = item;
            }
            if (combo.SelectedItem is null) combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) =>
            {
                if (!isRendering() && combo.SelectedItem is ComboBoxItem { Tag: string selected }
                    && !string.IsNullOrEmpty(selected)
                    && !string.Equals(selected, SectionsViewModel.ReadFieldValue(record, field), StringComparison.Ordinal))
                {
                    setValue(field, selected);
                }
            };
            panel.Children.Add(combo);
        }
        else if (field.Kind == ConfigurationFieldKind.Flags)
        {
            var list = new StackPanel { Spacing = 5 };
            uint.TryParse(SectionsViewModel.ReadFieldValue(record, field), out var mask);
            foreach (var choice in field.Choices ?? [])
            {
                var bit = uint.Parse(choice.Value, System.Globalization.CultureInfo.InvariantCulture);
                var check = new CheckBox
                {
                    Content = i18n.Text(choice.Label),
                    IsChecked = (mask & bit) != 0,
                    IsEnabled = !field.ReadOnly
                };
                void Changed(bool selected)
                {
                    if (isRendering()) return;
                    uint.TryParse(SectionsViewModel.ReadFieldValue(record, field), out var current);
                    if (selected == ((current & bit) != 0)) return;
                    var next = selected ? current | bit : current & ~bit;
                    setValue(field, next.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    onRebuild();
                }
                check.Checked += (_, _) => Changed(true);
                check.Unchecked += (_, _) => Changed(false);
                list.Children.Add(check);
            }
            var bitmask = new TextBox
            {
                Text = SectionsViewModel.ReadFieldValue(record, field),
                IsReadOnly = field.ReadOnly
            };
            bitmask.TextChanged += (_, _) =>
            {
                if (!isRendering() && !string.Equals(bitmask.Text, SectionsViewModel.ReadFieldValue(record, field), StringComparison.Ordinal))
                    setValue(field, bitmask.Text);
            };
            list.Children.Add(new Expander
            {
                Header = i18n.Text("Advanced event bitmask"),
                Content = bitmask,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            });
            panel.Children.Add(list);
        }
        else if (field.Kind == ConfigurationFieldKind.Choices)
        {
            var list = new StackPanel { Spacing = 5 };
            var values = SectionsViewModel.ReadFieldList(record, field);
            var choices = (field.Choices ?? []).ToList();
            foreach (var value in values.Where(value => choices.All(choice => choice.Value != value)))
                choices.Add(new ConfigurationChoice(value, value));
            foreach (var choice in choices)
            {
                var check = new CheckBox
                {
                    Content = i18n.Text(choice.Label),
                    IsChecked = values.Contains(choice.Value),
                    IsEnabled = !field.ReadOnly
                };
                void Changed(bool selected)
                {
                    if (isRendering()) return;
                    var current = SectionsViewModel.ReadFieldList(record, field).ToHashSet(StringComparer.Ordinal);
                    if (selected == current.Contains(choice.Value)) return;
                    if (selected) current.Add(choice.Value); else current.Remove(choice.Value);
                    setValue(field, current.ToArray());
                }
                check.Checked += (_, _) => Changed(true);
                check.Unchecked += (_, _) => Changed(false);
                list.Children.Add(check);
            }
            if (field.Path == "roles" && values.Contains("admin"))
            {
                var migrate = new Button { Content = i18n.Text("Replace legacy admin role with moderator") };
                migrate.Click += (_, _) =>
                {
                    setValue(field, SectionsViewModel.ReadFieldList(record, field)
                        .Select(value => value == "admin" ? "moderator" : value)
                        .Distinct()
                        .ToArray());
                    onRebuild();
                };
                list.Children.Add(migrate);
            }
            panel.Children.Add(list);
        }
        else
        {
            var isList = field.Kind == ConfigurationFieldKind.StringList;
            var text = new TextBox
            {
                Text = isList ? string.Join('\n', SectionsViewModel.ReadFieldList(record, field)) : SectionsViewModel.ReadFieldValue(record, field),
                PlaceholderText = field.Placeholder,
                IsReadOnly = field.ReadOnly,
                AcceptsReturn = isList,
                TextWrapping = isList ? TextWrapping.NoWrap : TextWrapping.Wrap,
                MinHeight = isList ? 110 : 32
            };
            if (isList) text.FontFamily = new FontFamily("Consolas");
            text.TextChanged += (_, _) =>
            {
                if (isRendering()) return;
                var normalized = DisplayFormatters.NormalizeLineEndings(text.Text);
                if (isList)
                {
                    var current = string.Join('\n', SectionsViewModel.ReadFieldList(record, field));
                    if (!string.Equals(normalized, current, StringComparison.Ordinal))
                        setValue(field, normalized.Length == 0 ? Array.Empty<string>() : normalized.Split('\n'));
                }
                else
                {
                    var current = DisplayFormatters.NormalizeLineEndings(SectionsViewModel.ReadFieldValue(record, field));
                    if (!string.Equals(normalized, current, StringComparison.Ordinal))
                        setValue(field, text.Text);
                }
            };
            panel.Children.Add(text);
        }

        if (!string.IsNullOrEmpty(field.Hint))
        {
            panel.Children.Add(new TextBlock
            {
                Text = i18n.Text(field.Hint),
                Style = (Style)Application.Current.Resources["UltraMutedText"]
            });
        }
        return panel;
    }

    public static async Task<bool> ShowAsync(
        XamlRoot xamlRoot,
        SectionsViewModel sections,
        string section,
        ConfigurationRecordRow? existingRow = null)
    {
        var i18n = LocalizationService.Current;
        var isEdit = existingRow is not null;
        var persisted = existingRow?.Persisted == true;
        var draft = isEdit
            ? (JsonObject)existingRow!.Data.DeepClone()
            : sections.CreateModalDraft(section);

        var rendering = false;
        var rawSecret = "";
        var generatedSecret = "";

        var formHost = new StackPanel { Spacing = 16 };
        var errorText = new TextBlock
        {
            Foreground = Brush("UltraDangerBrush"),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        void ClearError()
        {
            errorText.Text = "";
            errorText.Visibility = Visibility.Collapsed;
        }

        void Rebuild()
        {
            rendering = true;
            try
            {
                formHost.Children.Clear();

                if (section == "connections")
                {
                    formHost.Children.Add(BuildProtocolPicker(i18n, sections, draft, persisted, () =>
                    {
                        ClearError();
                        Rebuild();
                    }));
                }

                if (section == "routes")
                {
                    formHost.Children.Add(BuildConversationPicker(i18n, sections, draft, ClearError, Rebuild, msg =>
                    {
                        errorText.Text = msg;
                        errorText.Visibility = Visibility.Visible;
                    }));
                }

                var fields = sections.GetFields(section, draft, persisted)
                    .Where(field => section != "connections" || field.Path != "type")
                    .ToList();

                var grid = new Grid { ColumnSpacing = 16, RowSpacing = 14 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                for (var index = 0; index < fields.Count; index++)
                {
                    if (index % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var control = CreateFieldControl(
                        i18n,
                        draft,
                        fields[index],
                        () => rendering,
                        (field, value) =>
                        {
                            ClearError();
                            try
                            {
                                if (sections.WriteFieldValue(section, draft, field, value)) Rebuild();
                            }
                            catch (Exception ex)
                            {
                                errorText.Text = i18n.Text(ex.Message);
                                errorText.Visibility = Visibility.Visible;
                            }
                        },
                        Rebuild);
                    Grid.SetColumn(control, index % 2);
                    Grid.SetRow(control, index / 2);
                    grid.Children.Add(control);
                }
                formHost.Children.Add(grid);

                if (section is "nodes" or "connections")
                {
                    formHost.Children.Add(BuildQuickSecretCard(
                        i18n,
                        section,
                        draft,
                        () => rendering,
                        () => rawSecret,
                        val => rawSecret = val,
                        () => generatedSecret,
                        val => generatedSecret = val));
                }
            }
            finally
            {
                rendering = false;
            }
        }

        Rebuild();

        var root = new StackPanel { Spacing = 14, MinWidth = 580 };
        root.Children.Add(formHost);
        root.Children.Add(errorText);

        var dialog = new ContentDialog
        {
            Title = i18n.Text(GetDialogTitle(section, isEdit)),
            Content = new ScrollViewer
            {
                MaxHeight = 580,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = root
            },
            PrimaryButtonText = i18n.Text(isEdit ? "Save changes" : "Create and save"),
            SecondaryButtonText = i18n.Text("Stage in draft"),
            CloseButtonText = i18n.Text("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot
        };
        dialog.Resources["ContentDialogMinWidth"] = 620d;
        dialog.Resources["ContentDialogMaxWidth"] = 780d;

        async void HandleCommit(ContentDialogButtonClickEventArgs args, bool saveNow)
        {
            var deferral = args.GetDeferral();
            ClearError();
            try
            {
                var effectiveSecret = !string.IsNullOrEmpty(generatedSecret) ? generatedSecret : rawSecret;
                await sections.CommitRecordModalAsync(section, draft, existingRow, effectiveSecret, generateRandom: false, saveNow: saveNow);
            }
            catch (Exception ex)
            {
                errorText.Text = i18n.Text(ex.Message);
                errorText.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        }

        dialog.PrimaryButtonClick += (_, args) => HandleCommit(args, saveNow: true);
        dialog.SecondaryButtonClick += (_, args) => HandleCommit(args, saveNow: false);

        var result = await dialog.ShowAsync();
        return result is ContentDialogResult.Primary or ContentDialogResult.Secondary;
    }

    private static FrameworkElement BuildProtocolPicker(
        LocalizationService i18n,
        SectionsViewModel sections,
        JsonObject draft,
        bool persisted,
        Action onSelected)
    {
        var currentType = draft["type"]?.ToString() ?? "onebot.v11";
        var container = new StackPanel { Spacing = 8 };
        container.Children.Add(new TextBlock
        {
            Text = i18n.Text("Select adapter protocol"),
            FontWeight = FontWeights.SemiBold
        });

        var cards = new Grid { ColumnSpacing = 12, RowSpacing = 10 };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var protocols = new (string Id, string Title, string Subtitle)[]
        {
            ("onebot.v11", "OneBot v11", "Forward WebSocket client (NapCat / Lagrange / go-cqhttp)"),
            ("qq.official", "QQ Official Bot", "Tencent Official Bot API (Group / C2C / Channel)"),
            ("discord", "Discord Bot", "Discord Bot API (Channels / Threads / DMs)")
        };

        for (var i = 0; i < protocols.Length; i++)
        {
            if (i % 2 == 0) cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var proto = protocols[i];
            var active = string.Equals(currentType, proto.Id, StringComparison.Ordinal);

            var topRow = new Grid { ColumnSpacing = 8 };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = i18n.Text(proto.Title),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 0);
            topRow.Children.Add(title);

            var badgeStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            badgeStack.Children.Add(new Border
            {
                Background = Brush(active ? "UltraSurfaceBrush" : "UltraRaisedBrush"),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Child = new TextBlock { Text = proto.Id, FontSize = 11 }
            });
            if (active)
            {
                badgeStack.Children.Add(new Border
                {
                    Background = Brush("UltraAccentBrush"),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 2),
                    Child = new TextBlock
                    {
                        Text = i18n.Text("Selected"),
                        Foreground = Brush("UltraAccentInkBrush"),
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold
                    }
                });
            }
            Grid.SetColumn(badgeStack, 1);
            topRow.Children.Add(badgeStack);

            var cardBody = new StackPanel { Spacing = 6 };
            cardBody.Children.Add(topRow);
            cardBody.Children.Add(new TextBlock
            {
                Text = i18n.Text(proto.Subtitle),
                Style = (Style)Application.Current.Resources["UltraMutedText"],
                TextWrapping = TextWrapping.Wrap
            });

            var button = new Button
            {
                Content = cardBody,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(14, 12, 14, 12),
                CornerRadius = new CornerRadius(10),
                Background = Brush(active ? "UltraAccentSoftBrush" : "UltraSurfaceBrush"),
                BorderBrush = Brush(active ? "UltraAccentBrush" : "UltraBorderBrush"),
                BorderThickness = new Thickness(active ? 2 : 1),
                IsEnabled = !persisted
            };
            button.Click += (_, _) =>
            {
                if (persisted || string.Equals(draft["type"]?.ToString(), proto.Id, StringComparison.Ordinal)) return;
                sections.WriteFieldValue("connections", draft, new ConfigurationField("type", "Adapter protocol", ConfigurationFieldKind.Choice), proto.Id);
                onSelected();
            };

            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            cards.Children.Add(button);
        }

        container.Children.Add(cards);
        if (persisted)
        {
            container.Children.Add(new TextBlock
            {
                Text = i18n.Text("Adapter protocol cannot be changed after creation."),
                Style = (Style)Application.Current.Resources["UltraMutedText"]
            });
        }
        return container;
    }

    private static FrameworkElement BuildConversationPicker(
        LocalizationService i18n,
        SectionsViewModel sections,
        JsonObject draft,
        Action clearError,
        Action onApplied,
        Action<string> onError)
    {
        var connId = draft["connection_id"]?.ToString();
        var items = sections.Conversations
            .Where(item => string.IsNullOrEmpty(connId) || item.ConnectionId == connId)
            .ToArray();

        var picker = new ComboBox
        {
            Header = i18n.Text("Received conversations"),
            ItemsSource = items,
            DisplayMemberPath = "Label",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (items.Length > 0) picker.SelectedIndex = 0;

        var refreshBtn = new Button { Content = i18n.Text("Refresh discovery") };
        var applyBtn = new Button
        {
            Content = i18n.Text("Use selected address"),
            IsEnabled = items.Length > 0
        };

        refreshBtn.Click += async (_, _) =>
        {
            refreshBtn.IsEnabled = false;
            try
            {
                await sections.RefreshConversationsAsync();
                var currentConn = draft["connection_id"]?.ToString();
                var updated = sections.Conversations
                    .Where(item => string.IsNullOrEmpty(currentConn) || item.ConnectionId == currentConn)
                    .ToArray();
                picker.ItemsSource = updated;
                if (updated.Length > 0) picker.SelectedIndex = 0;
                applyBtn.IsEnabled = updated.Length > 0;
            }
            finally
            {
                refreshBtn.IsEnabled = true;
            }
        };

        applyBtn.Click += (_, _) =>
        {
            clearError();
            if (picker.SelectedItem is not ObservedConversationChoice choice) return;
            try
            {
                sections.ApplyConversation(draft, choice);
                onApplied();
            }
            catch (Exception ex)
            {
                onError(i18n.Text(ex.Message));
            }
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(refreshBtn);
        buttons.Children.Add(applyBtn);

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text("Use a received conversation"),
            FontWeight = FontWeights.SemiBold
        });
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text(sections.ConversationStatus),
            Style = (Style)Application.Current.Resources["UltraMutedText"],
            TextWrapping = TextWrapping.Wrap
        });
        body.Children.Add(picker);
        body.Children.Add(buttons);

        return new Border
        {
            Background = Brush("UltraRaisedBrush"),
            BorderBrush = Brush("UltraBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = body
        };
    }

    private static FrameworkElement BuildQuickSecretCard(
        LocalizationService i18n,
        string section,
        JsonObject draft,
        Func<bool> isRendering,
        Func<string> getRawSecret,
        Action<string> setRawSecret,
        Func<string> getGeneratedSecret,
        Action<string> setGeneratedSecret)
    {
        var connType = section == "connections" ? draft["type"]?.ToString() : "";
        var isOfficial = string.Equals(connType, "qq.official", StringComparison.Ordinal);
        var isDiscord = string.Equals(connType, "discord", StringComparison.Ordinal);
        var hideGen = isOfficial || isDiscord;

        var passwordBox = new PasswordBox
        {
            PlaceholderText = i18n.Text(isOfficial
                ? "Paste official AppSecret (32+ chars, optional)"
                : isDiscord
                    ? "Paste Discord Bot Token (32+ chars, optional)"
                    : "Paste custom secret (32+ chars, optional)"),
            Password = getRawSecret()
        };

        var generatedBox = new TextBox
        {
            Text = getGeneratedSecret(),
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas")
        };
        var copyBtn = new Button { Content = i18n.Text("Copy token") };
        var clearBtn = new Button { Content = i18n.Text("Clear") };

        var generatedRow = new Grid { ColumnSpacing = 8 };
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(generatedBox, 0);
        Grid.SetColumn(copyBtn, 1);
        Grid.SetColumn(clearBtn, 2);
        generatedRow.Children.Add(generatedBox);
        generatedRow.Children.Add(copyBtn);
        generatedRow.Children.Add(clearBtn);

        var generatedPanel = new StackPanel
        {
            Spacing = 6,
            Visibility = string.IsNullOrEmpty(getGeneratedSecret()) ? Visibility.Collapsed : Visibility.Visible
        };
        generatedPanel.Children.Add(new TextBlock
        {
            Text = i18n.Text("Generated token (copy this for your plugin or OneBot client; saving writes it to secrets/):"),
            Style = (Style)Application.Current.Resources["UltraMutedText"],
            TextWrapping = TextWrapping.Wrap
        });
        generatedPanel.Children.Add(generatedRow);

        passwordBox.PasswordChanged += (_, _) =>
        {
            if (isRendering()) return;
            setRawSecret(passwordBox.Password);
            if (!string.IsNullOrEmpty(passwordBox.Password))
            {
                setGeneratedSecret("");
                generatedBox.Text = "";
                generatedPanel.Visibility = Visibility.Collapsed;
            }
        };

        copyBtn.Click += (_, _) =>
        {
            var token = getGeneratedSecret();
            if (string.IsNullOrEmpty(token)) return;
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(token);
            Clipboard.SetContent(package);
            copyBtn.Content = i18n.Text("Copied");
        };

        clearBtn.Click += (_, _) =>
        {
            setGeneratedSecret("");
            generatedBox.Text = "";
            generatedPanel.Visibility = Visibility.Collapsed;
        };

        var inputRow = new Grid { ColumnSpacing = 8 };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (!hideGen)
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(passwordBox, 0);
        inputRow.Children.Add(passwordBox);

        if (!hideGen)
        {
            var genBtn = new Button { Content = i18n.Text("Generate random token") };
            genBtn.Click += (_, _) =>
            {
                var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
                setRawSecret("");
                passwordBox.Password = "";
                setGeneratedSecret(token);
                generatedBox.Text = token;
                copyBtn.Content = i18n.Text("Copy token");
                generatedPanel.Visibility = Visibility.Visible;
            };
            Grid.SetColumn(genBtn, 1);
            inputRow.Children.Add(genBtn);
        }

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text("Quick credential setup"),
            FontWeight = FontWeights.SemiBold
        });
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text(isOfficial
                ? "Enter the AppSecret here to write it automatically to Core secrets/ on save, or leave blank to use an existing reference above."
                : isDiscord
                    ? "Enter the Discord Bot Token here to write it automatically to Core secrets/ on save, or leave blank to keep the reference above."
                    : "Enter a secret or click Generate to write it automatically to Core secrets/ on save, or leave blank to keep the reference above."),
            Style = (Style)Application.Current.Resources["UltraMutedText"],
            TextWrapping = TextWrapping.Wrap
        });
        body.Children.Add(inputRow);
        body.Children.Add(generatedPanel);

        return new Border
        {
            Background = Brush("UltraRaisedBrush"),
            BorderBrush = Brush("UltraBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = body
        };
    }

    private static string GetDialogTitle(string section, bool isEdit) => (section, isEdit) switch
    {
        ("nodes", false) => "Add game server",
        ("nodes", true) => "Edit game server",
        ("connections", false) => "Add bot adapter",
        ("connections", true) => "Edit bot adapter",
        ("routes", false) => "Add message route",
        ("routes", true) => "Edit message route",
        ("commands", false) => "Add conversation command",
        ("commands", true) => "Edit conversation command",
        ("tasks", false) => "Add scheduled task",
        ("tasks", true) => "Edit scheduled task",
        _ => isEdit ? "Edit record" : "Add record"
    };

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
