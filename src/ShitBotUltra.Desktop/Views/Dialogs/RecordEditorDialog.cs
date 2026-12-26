using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static class RecordEditorDialog
{
    private static readonly FontFamily MonoFont = new("Consolas, Cascadia Mono, monospace");

    public static Control CreateFieldControl(
        LocalizationService i18n,
        JsonObject record,
        ConfigurationField field,
        Func<bool> isRendering,
        Action<ConfigurationField, object> setValue,
        Action onRebuild)
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = i18n.Text(field.Label),
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });

        if (field.Kind == ConfigurationFieldKind.Boolean)
        {
            var toggle = new CheckBox
            {
                Content = i18n.Text("Enabled"),
                IsChecked = SectionsViewModel.ReadFieldChecked(record, field),
                IsEnabled = !field.ReadOnly
            };
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (isRendering()) return;
                var next = toggle.IsChecked == true;
                if (next != SectionsViewModel.ReadFieldChecked(record, field))
                    setValue(field, next);
            };
            panel.Children.Add(toggle);
        }
        else if (field.Kind == ConfigurationFieldKind.Choice)
        {
            var combo = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEnabled = !field.ReadOnly
            };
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
                var bit = uint.Parse(choice.Value, CultureInfo.InvariantCulture);
                var check = new CheckBox
                {
                    Content = i18n.Text(choice.Label),
                    IsChecked = (mask & bit) != 0,
                    IsEnabled = !field.ReadOnly
                };
                check.IsCheckedChanged += (_, _) =>
                {
                    if (isRendering()) return;
                    var selected = check.IsChecked == true;
                    uint.TryParse(SectionsViewModel.ReadFieldValue(record, field), out var current);
                    if (selected == ((current & bit) != 0)) return;
                    var next = selected ? current | bit : current & ~bit;
                    setValue(field, next.ToString(CultureInfo.InvariantCulture));
                    onRebuild();
                };
                list.Children.Add(check);
            }
            var bitmask = new TextBox
            {
                Text = SectionsViewModel.ReadFieldValue(record, field),
                IsReadOnly = field.ReadOnly
            };
            bitmask.TextChanged += (_, _) =>
            {
                if (!isRendering() && !string.Equals(bitmask.Text ?? "", SectionsViewModel.ReadFieldValue(record, field), StringComparison.Ordinal))
                    setValue(field, bitmask.Text ?? "");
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
                check.IsCheckedChanged += (_, _) =>
                {
                    if (isRendering()) return;
                    var selected = check.IsChecked == true;
                    var current = SectionsViewModel.ReadFieldList(record, field).ToHashSet(StringComparer.Ordinal);
                    if (selected == current.Contains(choice.Value)) return;
                    if (selected) current.Add(choice.Value); else current.Remove(choice.Value);
                    setValue(field, current.ToArray());
                };
                list.Children.Add(check);
            }
            if (field.Path == "roles" && values.Contains("admin"))
            {
                var migrate = new Button { Content = i18n.Text("Replace legacy admin role with moderator") };
                migrate.Classes.Add("ultra-secondary");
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
                Watermark = field.Placeholder,
                IsReadOnly = field.ReadOnly,
                AcceptsReturn = isList,
                TextWrapping = isList ? TextWrapping.NoWrap : TextWrapping.Wrap,
                MinHeight = isList ? 110 : 32
            };
            if (isList) text.FontFamily = MonoFont;
            text.TextChanged += (_, _) =>
            {
                if (isRendering()) return;
                var rawText = text.Text ?? "";
                var normalized = DisplayFormatters.NormalizeLineEndings(rawText);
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
                        setValue(field, rawText);
                }
            };
            panel.Children.Add(text);
        }

        if (!string.IsNullOrEmpty(field.Hint))
        {
            var hint = new TextBlock
            {
                Text = i18n.Text(field.Hint),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            hint.Classes.Add("ultra-muted");
            panel.Children.Add(hint);
        }
        return panel;
    }

    public static async Task<bool> ShowAsync(
        Window owner,
        SectionsViewModel sections,
        string section,
        ConfigurationRecordRow? existingRow = null,
        JsonObject? initialDraft = null)
    {
        var i18n = LocalizationService.Current;
        var isEdit = existingRow is not null;
        var persisted = existingRow?.Persisted == true;
        var draft = isEdit
            ? (JsonObject)existingRow!.Data.DeepClone()
            : initialDraft is not null
                ? (JsonObject)initialDraft.DeepClone()
                : sections.CreateModalDraft(section);

        var rendering = false;
        var rawSecret = "";
        var generatedSecret = "";
        var qqMode = !persisted && section == "connections" && string.Equals(draft["type"]?.ToString(), "qq.official", StringComparison.Ordinal) ? "scan" : "manual";
        var qqBoundDone = false;
        QQOfficialQuickBindPanel? qqBindPanel = null;

        void DisposeQqBind()
        {
            qqBindPanel?.Dispose();
            qqBindPanel = null;
        }

        var formHost = new StackPanel { Spacing = 14 };
        var inlineError = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            FontSize = 12
        };
        inlineError.Bind(TextBlock.ForegroundProperty, inlineError.GetResourceObservable("UltraDangerBrush"));

        void ClearError()
        {
            inlineError.Text = "";
            inlineError.IsVisible = false;
        }

        void Rebuild()
        {
            rendering = true;
            try
            {
                formHost.Children.Clear();
                DisposeQqBind();

                if (section == "connections")
                {
                    formHost.Children.Add(BuildProtocolPicker(i18n, sections, draft, persisted, () =>
                    {
                        ClearError();
                        qqBoundDone = false;
                        qqMode = !persisted && string.Equals(draft["type"]?.ToString(), "qq.official", StringComparison.Ordinal) ? "scan" : "manual";
                        Rebuild();
                    }));

                    if (!persisted && string.Equals(draft["type"]?.ToString(), "qq.official", StringComparison.Ordinal))
                    {
                        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                        var scanBtn = new Button { Content = i18n.Text("One-click QR Setup") };
                        scanBtn.Classes.Add(qqMode == "scan" ? "ultra-primary" : "ultra-secondary");
                        scanBtn.Click += (_, _) => { qqMode = "scan"; ClearError(); Rebuild(); };
                        var manualBtn = new Button { Content = i18n.Text("Manual Entry") };
                        manualBtn.Classes.Add(qqMode == "manual" ? "ultra-primary" : "ultra-secondary");
                        manualBtn.Click += (_, _) => { qqMode = "manual"; ClearError(); Rebuild(); };
                        modeRow.Children.Add(scanBtn);
                        modeRow.Children.Add(manualBtn);
                        formHost.Children.Add(modeRow);

                        if (qqBoundDone)
                        {
                            var boundNote = new Border
                            {
                                Child = new TextBlock
                                {
                                    Text = i18n.Text("QQ bot bound via QR scan. Click Save to apply."),
                                    TextWrapping = TextWrapping.Wrap,
                                    FontSize = 12
                                }
                            };
                            boundNote.Classes.Add("ultra-subcard");
                            formHost.Children.Add(boundNote);
                            formHost.Children.Add(QQOfficialQuickBindPanel.BuildChecklist(i18n));
                        }
                        else if (qqMode == "scan")
                        {
                            qqBindPanel = new QQOfficialQuickBindPanel(
                                App.GetService<CoreApiClient>(),
                                owner,
                                (appId, secretRef) =>
                                {
                                    draft["account_id"] = appId;
                                    draft["token"] = secretRef;
                                    draft["enabled"] = true;
                                    rawSecret = "";
                                    generatedSecret = "";
                                    var curId = draft["id"]?.ToString() ?? "";
                                    if (string.IsNullOrEmpty(curId) || curId.StartsWith("connection-", StringComparison.Ordinal))
                                    {
                                        if (appId.Length >= 6) draft["id"] = $"qq-{appId[^6..]}";
                                    }
                                    qqBoundDone = true;
                                    qqMode = "manual";
                                    ClearError();
                                    Rebuild();
                                },
                                msg =>
                                {
                                    inlineError.Text = msg;
                                    inlineError.IsVisible = true;
                                },
                                autoStart: true);
                            formHost.Children.Add(qqBindPanel.View);
                        }
                    }
                }

                if (section == "routes")
                {
                    formHost.Children.Add(BuildConversationPicker(i18n, sections, draft, ClearError, Rebuild, msg =>
                    {
                        inlineError.Text = msg;
                        inlineError.IsVisible = true;
                    }));
                }

                var fields = sections.GetFields(section, draft, persisted)
                    .Where(field => section != "connections" || field.Path != "type")
                    .ToList();

                var grid = new Grid { ColumnSpacing = 14, RowSpacing = 12 };
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
                grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

                for (var index = 0; index < fields.Count; index++)
                {
                    if (index % 2 == 0) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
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
                                inlineError.Text = i18n.Text(ex.Message);
                                inlineError.IsVisible = true;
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

        var root = new StackPanel { Spacing = 12, MinWidth = 580 };
        root.Children.Add(formHost);
        root.Children.Add(inlineError);

        var scroll = new ScrollViewer
        {
            MaxHeight = 560,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = root
        };

        ModalResult result;
        try
        {
            result = await ModalDialog.ShowCustomAsync(
            owner,
            i18n.Text(GetDialogTitle(section, isEdit)),
            scroll,
            i18n.Text(isEdit ? "Save" : "Create"),
            null,
            i18n.Text("Cancel"),
            async _ =>
            {
                ClearError();
                try
                {
                    var effectiveSecret = !string.IsNullOrEmpty(generatedSecret) ? generatedSecret : rawSecret;
                    await sections.CommitRecordModalAsync(section, draft, existingRow, effectiveSecret, generateRandom: false, saveNow: true);
                    return null;
                }
                catch (Exception ex)
                {
                    return i18n.Text(ex.Message);
                }
            },
            minWidth: 640,
            maxWidth: 800);
        }
        finally
        {
            DisposeQqBind();
        }

        return result == ModalResult.Primary;
    }

    private static Control BuildProtocolPicker(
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
            FontWeight = FontWeight.SemiBold,
            FontSize = 12
        });

        var cards = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        cards.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        cards.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        var protocols = new (string Id, string Title, string Subtitle)[]
        {
            ("onebot.v11", "OneBot v11", "Forward WebSocket client (NapCat / Lagrange / go-cqhttp)"),
            ("qq.official", "QQ Official Bot", "Tencent Official Bot API (Group / C2C / Channel)"),
            ("discord", "Discord Bot", "Discord Bot API (Channels / Threads / DMs)")
        };

        for (var i = 0; i < protocols.Length; i++)
        {
            if (i % 2 == 0) cards.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var proto = protocols[i];
            var active = string.Equals(currentType, proto.Id, StringComparison.Ordinal);

            var topRow = new Grid { ColumnSpacing = 8 };
            topRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            topRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            var title = new TextBlock
            {
                Text = i18n.Text(proto.Title),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 0);
            topRow.Children.Add(title);

            var badgeStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var protoBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2),
                Child = new TextBlock { Text = proto.Id, FontSize = 11 }
            };
            protoBadge.Bind(Border.BackgroundProperty, protoBadge.GetResourceObservable(active ? "UltraSurfaceBrush" : "UltraRaisedBrush"));
            badgeStack.Children.Add(protoBadge);
            if (active)
            {
                var selectedText = new TextBlock
                {
                    Text = i18n.Text("Selected"),
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold
                };
                selectedText.Bind(TextBlock.ForegroundProperty, selectedText.GetResourceObservable("UltraAccentInkBrush"));
                var selectedBadge = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2),
                    Child = selectedText
                };
                selectedBadge.Bind(Border.BackgroundProperty, selectedBadge.GetResourceObservable("UltraAccentBrush"));
                badgeStack.Children.Add(selectedBadge);
            }
            Grid.SetColumn(badgeStack, 1);
            topRow.Children.Add(badgeStack);

            var cardBody = new StackPanel { Spacing = 5 };
            cardBody.Children.Add(topRow);
            var subtitle = new TextBlock
            {
                Text = i18n.Text(proto.Subtitle),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            subtitle.Classes.Add("ultra-muted");
            cardBody.Children.Add(subtitle);

            var button = new Button
            {
                Content = cardBody,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(12, 10),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(active ? 2 : 1),
                IsEnabled = !persisted
            };
            button.Bind(Button.BackgroundProperty, button.GetResourceObservable(active ? "UltraAccentSoftBrush" : "UltraSurfaceBrush"));
            button.Bind(Button.BorderBrushProperty, button.GetResourceObservable(active ? "UltraAccentBrush" : "UltraBorderBrush"));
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
            var note = new TextBlock
            {
                Text = i18n.Text("Adapter protocol cannot be changed after creation."),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            note.Classes.Add("ultra-muted");
            container.Children.Add(note);
        }
        return container;
    }

    private static Control BuildConversationPicker(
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
            ItemsSource = items,
            ItemTemplate = new FuncDataTemplate<ObservedConversationChoice>((item, _) => new TextBlock
            {
                Text = item?.Label ?? "",
                TextWrapping = TextWrapping.Wrap
            }),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (items.Length > 0) picker.SelectedIndex = 0;

        var refreshBtn = new Button { Content = i18n.Text("Refresh discovery") };
        refreshBtn.Classes.Add("ultra-secondary");
        var applyBtn = new Button
        {
            Content = i18n.Text("Use selected address"),
            IsEnabled = items.Length > 0
        };
        applyBtn.Classes.Add("ultra-secondary");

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

        var statusText = new TextBlock
        {
            Text = i18n.Text(sections.ConversationStatus),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        statusText.Classes.Add("ultra-muted");

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text("Use a received conversation"),
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        });
        body.Children.Add(statusText);
        body.Children.Add(ModalDialog.LabeledControl(i18n.Text("Received conversations"), picker));
        body.Children.Add(buttons);

        var card = new Border { Child = body };
        card.Classes.Add("ultra-subcard");
        return card;
    }

    private static Control BuildQuickSecretCard(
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

        var passwordBox = new TextBox
        {
            PasswordChar = '●',
            Watermark = i18n.Text(isOfficial
                ? "Paste official AppSecret (32+ chars, optional)"
                : isDiscord
                    ? "Paste Discord Bot Token (32+ chars, optional)"
                    : "Paste custom secret (32+ chars, optional)"),
            Text = getRawSecret()
        };

        var generatedBox = new TextBox
        {
            Text = getGeneratedSecret(),
            IsReadOnly = true,
            FontFamily = MonoFont
        };
        var copyBtn = new Button { Content = i18n.Text("Copy token") };
        copyBtn.Classes.Add("ultra-secondary");
        var clearBtn = new Button { Content = i18n.Text("Clear") };
        clearBtn.Classes.Add("ultra-secondary");

        var generatedRow = new Grid { ColumnSpacing = 8 };
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        generatedRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(generatedBox, 0);
        Grid.SetColumn(copyBtn, 1);
        Grid.SetColumn(clearBtn, 2);
        generatedRow.Children.Add(generatedBox);
        generatedRow.Children.Add(copyBtn);
        generatedRow.Children.Add(clearBtn);

        var generatedHint = new TextBlock
        {
            Text = i18n.Text("Generated token (copy this for your plugin or OneBot client; saving writes it to secrets/):"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        generatedHint.Classes.Add("ultra-muted");

        var generatedPanel = new StackPanel
        {
            Spacing = 6,
            IsVisible = !string.IsNullOrEmpty(getGeneratedSecret())
        };
        generatedPanel.Children.Add(generatedHint);
        generatedPanel.Children.Add(generatedRow);

        passwordBox.TextChanged += (_, _) =>
        {
            if (isRendering()) return;
            var current = passwordBox.Text ?? "";
            setRawSecret(current);
            if (!string.IsNullOrEmpty(current))
            {
                setGeneratedSecret("");
                generatedBox.Text = "";
                generatedPanel.IsVisible = false;
            }
        };

        copyBtn.Click += async (_, _) =>
        {
            var token = getGeneratedSecret();
            if (string.IsNullOrEmpty(token)) return;
            await ModalDialog.CopyTextAsync(copyBtn, token);
            copyBtn.Content = i18n.Text("Copied");
        };

        clearBtn.Click += (_, _) =>
        {
            setGeneratedSecret("");
            generatedBox.Text = "";
            generatedPanel.IsVisible = false;
        };

        var inputRow = new Grid { ColumnSpacing = 8 };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        if (!hideGen)
            inputRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(passwordBox, 0);
        inputRow.Children.Add(passwordBox);

        if (!hideGen)
        {
            var genBtn = new Button { Content = i18n.Text("Generate random token") };
            genBtn.Classes.Add("ultra-secondary");
            genBtn.Click += (_, _) =>
            {
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
                setRawSecret("");
                passwordBox.Text = "";
                setGeneratedSecret(token);
                generatedBox.Text = token;
                copyBtn.Content = i18n.Text("Copy token");
                generatedPanel.IsVisible = true;
            };
            Grid.SetColumn(genBtn, 1);
            inputRow.Children.Add(genBtn);
        }

        var subtitle = new TextBlock
        {
            Text = i18n.Text(isOfficial
                ? "Enter the AppSecret here to write it automatically to Core secrets/ on save, or leave blank to use an existing reference above."
                : isDiscord
                    ? "Enter the Discord Bot Token here to write it automatically to Core secrets/ on save, or leave blank to keep the reference above."
                    : "Enter a secret or click Generate to write it automatically to Core secrets/ on save, or leave blank to keep the reference above."),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        subtitle.Classes.Add("ultra-muted");

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock
        {
            Text = i18n.Text("Quick credential setup"),
            FontWeight = FontWeight.SemiBold,
            FontSize = 13
        });
        body.Children.Add(subtitle);
        body.Children.Add(inputRow);
        body.Children.Add(generatedPanel);

        var card = new Border { Child = body };
        card.Classes.Add("ultra-subcard");
        return card;
    }

    private static string GetDialogTitle(string section, bool isEdit) => (section, isEdit) switch
    {
        ("nodes", false) => "Add game server",
        ("nodes", true) => "Edit game server",
        ("connections", false) => "Add bot adapter",
        ("connections", true) => "Edit bot adapter",
        ("server_groups", false) => "Add server group",
        ("server_groups", true) => "Edit server group",
        ("routes", false) => "Add message route",
        ("routes", true) => "Edit message route",
        ("commands", false) => "Add conversation command",
        ("commands", true) => "Edit conversation command",
        ("tasks", false) => "Add scheduled task",
        ("tasks", true) => "Edit scheduled task",
        _ => isEdit ? "Edit record" : "Add record"
    };
}
