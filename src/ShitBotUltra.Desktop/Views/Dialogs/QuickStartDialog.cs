using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Views.Dialogs;

internal static partial class QuickStartDialog
{
    private enum Stage { Prompt, Wizard, Done }

    [GeneratedRegex(@"^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,63}$")]
    private static partial Regex LocalIdRegex();

    [GeneratedRegex(@"^(?:file:|env:)[a-zA-Z0-9][a-zA-Z0-9_.-]{0,63}$")]
    private static partial Regex SecretRefRegex();

    [GeneratedRegex(@"^[1-9][0-9]{4,19}$")]
    private static partial Regex QQNumberRegex();

    [GeneratedRegex(@"^[1-9][0-9]{5,22}$")]
    private static partial Regex DiscordIdRegex();

    public static async Task<string?> ShowAsync(
        Window owner,
        CoreApiClient api,
        SectionsViewModel sections,
        SettingsViewModel settingsVm,
        bool startInWizard = false)
    {
        var i18n = LocalizationService.Current;
        var stage = startInWizard ? Stage.Wizard : Stage.Prompt;
        var step = 1;
        var busy = false;
        var allowDoneClose = false;
        string? navigateTarget = null;

        var dontShowAgain = new CheckBox
        {
            Content = i18n.Text("Do not show automatically on launch")
        };

        // Bot draft state
        var platform = api.IsAuthenticated ? "qq.official" : "onebot.v11";
        var qqMode = api.IsAuthenticated ? "scan" : "manual";
        var botId = platform == "qq.official" ? "qq-main" : "onebot-main";
        var botAccountId = "";
        var botEndpoint = "ws://127.0.0.1:3001";
        var botTokenRef = "";
        var botRawSecret = "";
        var botGenerateSecret = platform == "onebot.v11";
        var botAllowInsecureRemote = false;
        var botEnabled = true;
        var botSandbox = false;
        var botBoundViaQr = false;

        // Server / group draft state
        var createServer = true;
        var groupMode = "new"; // new | existing | none
        var existingGroupId = "";
        var groupId = "main";
        var groupName = i18n.IsChinese ? "主服" : "Main";
        var identityMode = "offline";
        var whitelistEnabled = true;
        var nodeId = "survival";
        var serverId = "survival";
        var loginGate = true;
        var sessionAuthority = true;
        var generateNodeToken = true;
        var rawNodeToken = "";

        // Cached secrets across retry
        (string Key, string Ref, string Value)? cachedBotSecret = null;
        (string Key, string Ref, string Value)? cachedNodeSecret = null;

        // Completion summary
        var savedBot = false;
        var savedBotType = "";
        var savedBotId = "";
        var savedBotToken = "";
        var savedBotTokenRef = "";
        var hasNewBotToken = false;
        var savedGroup = false;
        var savedGroupId = "";
        var savedNode = false;
        var savedNodeId = "";
        var savedNetworkId = "";
        var savedServerId = "";
        var savedIdentityMode = "";
        var savedBridgeToken = "";
        var savedBridgeTokenRef = "";
        var hasNewToken = false;

        List<(string Id, string Label, string Mode, bool HasAuthority)> existingGroupChoices = [];
        var hasExplicitGroups = false;
        QQOfficialQuickBindPanel? qqBindPanel = null;

        void DisposeQrPanel()
        {
            qqBindPanel?.Dispose();
            qqBindPanel = null;
        }

        var titleText = new TextBlock { FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var subtitleText = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        subtitleText.Classes.Add("ultra-muted");

        var contentHost = new StackPanel { Spacing = 14 };
        var scroll = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = contentHost
        };

        var errorText = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false };
        errorText.Bind(TextBlock.ForegroundProperty, errorText.GetResourceObservable("UltraDangerBrush"));

        var footerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10,
            Margin = new Thickness(0, 8, 0, 0)
        };

        var rootPanel = new StackPanel { Spacing = 12, MinWidth = 540, MaxWidth = 760 };
        rootPanel.Children.Add(titleText);
        rootPanel.Children.Add(subtitleText);
        rootPanel.Children.Add(scroll);
        rootPanel.Children.Add(errorText);
        rootPanel.Children.Add(footerPanel);

        var card = new Border { Padding = new Thickness(24), Child = rootPanel };
        card.Classes.Add("ultra-card");

        var dialog = new Window
        {
            Title = i18n.Text("Quick Start"),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            Padding = new Thickness(12),
            Content = card
        };

        void ShowError(string msg)
        {
            errorText.Text = msg;
            errorText.IsVisible = !string.IsNullOrEmpty(msg);
        }

        void RefreshExistingGroups()
        {
            existingGroupChoices.Clear();
            var groups = sections.GetCollectionRows("server_groups");
            var nodes = sections.GetCollectionRows("nodes");
            hasExplicitGroups = groups.Count > 0;
            if (hasExplicitGroups)
            {
                foreach (var g in groups)
                {
                    var id = g.Data["id"]?.ToString() ?? "";
                    if (string.IsNullOrEmpty(id)) continue;
                    var name = g.Data["name"]?.ToString();
                    var mode = g.Data["identity_mode"]?.ToString() ?? "offline";
                    var hasAuth = nodes.Any(n => string.Equals(n.Data["network_id"]?.ToString(), id, StringComparison.Ordinal)
                        && (n.Data["session_authority"]?.GetValue<bool>() ?? false));
                    existingGroupChoices.Add((id, string.IsNullOrWhiteSpace(name) ? id : $"{name} ({id})", mode, hasAuth));
                }
            }
            else
            {
                foreach (var netId in nodes.Select(n => n.Data["network_id"]?.ToString() ?? "").Where(s => s.Length > 0).Distinct(StringComparer.Ordinal))
                {
                    var sample = nodes.First(n => string.Equals(n.Data["network_id"]?.ToString(), netId, StringComparison.Ordinal));
                    var mode = sample.Data["identity_mode"]?.ToString() ?? "offline";
                    var hasAuth = nodes.Any(n => string.Equals(n.Data["network_id"]?.ToString(), netId, StringComparison.Ordinal)
                        && (n.Data["session_authority"]?.GetValue<bool>() ?? false));
                    existingGroupChoices.Add((netId, $"{netId} ({i18n.Text("Implicit network")})", mode, hasAuth));
                }
            }
            if (existingGroupChoices.Count > 0 && existingGroupChoices.All(g => g.Id != existingGroupId))
                existingGroupId = existingGroupChoices[0].Id;

            var connIds = sections.GetCollectionRows("connections").Select(r => r.Data["id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
            if (connIds.Contains(botId))
                botId = PickUnique(botId, connIds);
            var groupIds = existingGroupChoices.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
            if (groupIds.Contains(groupId))
                groupId = PickUnique("main", groupIds);
            var nodeIds = nodes.Select(r => r.Data["id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
            if (nodeIds.Contains(nodeId))
            {
                nodeId = PickUnique("survival", nodeIds);
                serverId = nodeId;
            }
        }

        static string PickUnique(string prefix, HashSet<string> used)
        {
            if (!used.Contains(prefix)) return prefix;
            for (var i = 2; i < 1000; i++)
            {
                var candidate = $"{prefix}-{i}";
                if (!used.Contains(candidate)) return candidate;
            }
            return $"{prefix}-{Guid.NewGuid():N}"[..Math.Min(32, prefix.Length + 5)];
        }

        string? ValidateStep1()
        {
            if (platform == "skip") return null;
            var id = botId.Trim();
            if (!LocalIdRegex().IsMatch(id))
                return i18n.Text("Connection ID must start with a letter or digit and use only letters, digits, '.', '_', '-'.");
            if (sections.GetCollectionRows("connections").Any(r => string.Equals(r.Data["id"]?.ToString(), id, StringComparison.Ordinal)))
                return i18n.Text("A bot connection with this ID already exists.");

            if (platform == "qq.official")
            {
                if (qqMode == "scan" && string.IsNullOrWhiteSpace(botTokenRef))
                    return i18n.Text("Complete Mobile QQ QR binding first, or switch to manual entry.");
                if (!Regex.IsMatch(botAccountId.Trim(), @"^[1-9][0-9]{0,31}$"))
                    return i18n.Text(qqMode == "scan"
                        ? "Complete Mobile QQ QR binding first, or switch to manual entry."
                        : "Enter a valid numeric QQ Official AppID.");
                if (string.IsNullOrWhiteSpace(botTokenRef))
                {
                    var s = botRawSecret.Trim();
                    if (s.Length < 32 || s.Length > 4096 || s.Contains('\r') || s.Contains('\n') || s.Contains('\0'))
                        return i18n.Text("AppSecret must be 32 to 4096 characters without line breaks.");
                }
            }
            else if (platform == "onebot.v11")
            {
                if (!QQNumberRegex().IsMatch(botAccountId.Trim()))
                    return i18n.Text("OneBot v11 requires a numeric bot QQ number.");
                if (!botEndpoint.Trim().StartsWith("ws://", StringComparison.OrdinalIgnoreCase)
                    && !botEndpoint.Trim().StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
                    return i18n.Text("OneBot v11 endpoint must start with ws:// or wss://.");
                if (!botGenerateSecret && string.IsNullOrWhiteSpace(botTokenRef))
                {
                    var s = botRawSecret.Trim();
                    if (s.Length < 32 || s.Length > 4096 || s.Contains('\r') || s.Contains('\n') || s.Contains('\0'))
                        return i18n.Text("Access Token must be 32 to 4096 characters or generated automatically.");
                }
            }
            else if (platform == "discord")
            {
                if (!DiscordIdRegex().IsMatch(botAccountId.Trim()))
                    return i18n.Text("Discord requires a numeric Application ID.");
                if (string.IsNullOrWhiteSpace(botTokenRef))
                {
                    var s = botRawSecret.Trim();
                    if (s.Length < 32 || s.Length > 4096 || s.Contains('\r') || s.Contains('\n') || s.Contains('\0'))
                        return i18n.Text("Discord Bot Token must be 32 to 4096 characters.");
                }
            }
            return null;
        }

        string? ValidateStep2()
        {
            if (!createServer)
                return platform == "skip" ? i18n.Text("Configure at least a bot or a game server node.") : null;

            if (!LocalIdRegex().IsMatch(nodeId.Trim()))
                return i18n.Text("Server node ID is invalid.");
            if (sections.GetCollectionRows("nodes").Any(r => string.Equals(r.Data["id"]?.ToString(), nodeId.Trim(), StringComparison.Ordinal)))
                return i18n.Text("A server node with this ID already exists.");
            if (!LocalIdRegex().IsMatch(serverId.Trim()))
                return i18n.Text("Server ID is invalid.");

            if (groupMode == "new")
            {
                if (!LocalIdRegex().IsMatch(groupId.Trim()))
                    return i18n.Text("Server group ID is invalid.");
                if (existingGroupChoices.Any(g => string.Equals(g.Id, groupId.Trim(), StringComparison.Ordinal)))
                    return i18n.Text("A server group or network with this ID already exists.");
            }
            else if (groupMode == "existing")
            {
                if (string.IsNullOrWhiteSpace(existingGroupId))
                    return i18n.Text("Select an existing server group.");
            }
            else
            {
                if (hasExplicitGroups)
                    return i18n.Text("Explicit server groups are already configured. Create a new group or join an existing one.");
                if (!LocalIdRegex().IsMatch(groupId.Trim()))
                    return i18n.Text("Network ID is invalid.");
            }

            if (!generateNodeToken)
            {
                var tok = rawNodeToken.Trim();
                if (!SecretRefRegex().IsMatch(tok) && (tok.Length < 32 || tok.Length > 4096 || tok.Contains('\r') || tok.Contains('\n') || tok.Contains('\0')))
                    return i18n.Text("Bridge token must be 32 to 4096 characters, a file:/env: reference, or generated automatically.");
            }
            return null;
        }

        async Task SaveAllAsync()
        {
            if (busy) return;
            ShowError("");
            var s1 = ValidateStep1();
            if (s1 is not null) { step = 1; Rebuild(); ShowError(s1); return; }
            var s2 = ValidateStep2();
            if (s2 is not null) { ShowError(s2); return; }
            if (sections.IsDirty)
            {
                ShowError(i18n.Text("You have unsaved configuration drafts. Save or discard them before running Quick Start."));
                return;
            }

            busy = true;
            RebuildFooter();
            try
            {
                var resolvedBotRef = botTokenRef.Trim();
                var plainBotToken = "";
                var createdNewBotToken = false;
                if (platform != "skip" && string.IsNullOrEmpty(resolvedBotRef))
                {
                    var key = $"{botId.Trim()}::{botGenerateSecret}::{botRawSecret.Trim()}";
                    if (cachedBotSecret?.Key == key)
                    {
                        resolvedBotRef = cachedBotSecret.Value.Ref;
                        plainBotToken = cachedBotSecret.Value.Value;
                        createdNewBotToken = botGenerateSecret && !string.IsNullOrEmpty(plainBotToken);
                    }
                    else
                    {
                        var temp = new JsonObject { ["id"] = botId.Trim() };
                        var val = await sections.ResolveInlineSecretAsync("connections", temp, botRawSecret.Trim(), botGenerateSecret);
                        resolvedBotRef = temp["token"]?.ToString() ?? "";
                        plainBotToken = val ?? "";
                        createdNewBotToken = botGenerateSecret && !string.IsNullOrEmpty(plainBotToken);
                        cachedBotSecret = (key, resolvedBotRef, plainBotToken);
                    }
                }

                var resolvedNodeRef = "";
                var plainBridgeToken = "";
                var createdNewToken = false;
                if (createServer)
                {
                    if (!generateNodeToken && SecretRefRegex().IsMatch(rawNodeToken.Trim()))
                    {
                        resolvedNodeRef = rawNodeToken.Trim();
                    }
                    else
                    {
                        var key = $"node-{nodeId.Trim()}::{generateNodeToken}::{rawNodeToken.Trim()}";
                        if (cachedNodeSecret?.Key == key)
                        {
                            resolvedNodeRef = cachedNodeSecret.Value.Ref;
                            plainBridgeToken = cachedNodeSecret.Value.Value;
                            createdNewToken = true;
                        }
                        else
                        {
                            var temp = new JsonObject { ["id"] = nodeId.Trim() };
                            var val = await sections.ResolveInlineSecretAsync("nodes", temp, rawNodeToken.Trim(), generateNodeToken);
                            resolvedNodeRef = temp["token"]?.ToString() ?? "";
                            plainBridgeToken = val ?? "";
                            cachedNodeSecret = (key, resolvedNodeRef, plainBridgeToken);
                            createdNewToken = true;
                        }
                    }
                }

                if (platform != "skip")
                {
                    var connObj = new JsonObject
                    {
                        ["id"] = botId.Trim(),
                        ["type"] = platform,
                        ["enabled"] = botEnabled,
                        ["endpoint"] = platform == "onebot.v11" ? botEndpoint.Trim() : "",
                        ["account_id"] = botAccountId.Trim(),
                        ["token"] = resolvedBotRef,
                        ["allow_insecure_remote"] = platform == "onebot.v11" && botAllowInsecureRemote,
                        ["options"] = platform == "qq.official"
                            ? new JsonObject { ["sandbox"] = botSandbox, ["intents"] = 33554432 }
                            : platform == "discord"
                                ? new JsonObject { ["intents"] = 37377, ["shard"] = new JsonArray(0, 1) }
                                : new JsonObject()
                    };
                    await sections.CommitRecordModalAsync("connections", connObj, null, "", false, saveNow: false);
                }

                var targetNetId = groupId.Trim();
                var targetMode = identityMode;
                var groupCreated = false;
                if (createServer)
                {
                    var currentGroups = sections.GetCollectionRows("server_groups");
                    var currentNodes = sections.GetCollectionRows("nodes");
                    if (groupMode == "new")
                    {
                        if (currentGroups.Count == 0 && currentNodes.Count > 0)
                        {
                            foreach (var implicitId in currentNodes.Select(n => n.Data["network_id"]?.ToString() ?? "").Where(x => x.Length > 0).Distinct(StringComparer.Ordinal))
                            {
                                var sample = currentNodes.First(n => string.Equals(n.Data["network_id"]?.ToString(), implicitId, StringComparison.Ordinal));
                                var backfill = new JsonObject
                                {
                                    ["id"] = implicitId,
                                    ["name"] = implicitId,
                                    ["identity_mode"] = sample.Data["identity_mode"]?.ToString() ?? "offline",
                                    ["whitelist_enabled"] = true
                                };
                                await sections.CommitRecordModalAsync("server_groups", backfill, null, "", false, saveNow: false);
                            }
                        }
                        var groupObj = new JsonObject
                        {
                            ["id"] = targetNetId,
                            ["name"] = string.IsNullOrWhiteSpace(groupName) ? targetNetId : groupName.Trim(),
                            ["identity_mode"] = identityMode,
                            ["whitelist_enabled"] = whitelistEnabled
                        };
                        await sections.CommitRecordModalAsync("server_groups", groupObj, null, "", false, saveNow: false);
                        groupCreated = true;
                    }
                    else if (groupMode == "existing")
                    {
                        targetNetId = existingGroupId;
                        var match = existingGroupChoices.FirstOrDefault(g => g.Id == targetNetId);
                        targetMode = string.IsNullOrEmpty(match.Mode) ? identityMode : match.Mode;
                    }

                    var hasAuth = currentNodes.Any(n => string.Equals(n.Data["network_id"]?.ToString(), targetNetId, StringComparison.Ordinal)
                        && (n.Data["session_authority"]?.GetValue<bool>() ?? false));

                    var nodeObj = new JsonObject
                    {
                        ["id"] = nodeId.Trim(),
                        ["network_id"] = targetNetId,
                        ["server_id"] = serverId.Trim(),
                        ["token"] = resolvedNodeRef,
                        ["identity_mode"] = targetMode,
                        ["session_authority"] = !hasAuth && sessionAuthority,
                        ["login_gate"] = loginGate,
                        ["actions"] = new JsonArray("chat.send", "inventory.read", "tps.read")
                    };
                    await sections.CommitRecordModalAsync("nodes", nodeObj, null, "", false, saveNow: false);
                }

                var ok = await sections.SaveAsync();
                if (!ok)
                {
                    var saveError = sections.StatusMessage;
                    await sections.LoadAsync(discardDraft: true);
                    ShowError(saveError);
                    return;
                }

                await settingsVm.SetQuickStartDismissedAsync(true);
                DisposeQrPanel();

                savedBot = platform != "skip";
                savedBotType = savedBot ? platform : "";
                savedBotId = botId.Trim();
                savedBotToken = plainBotToken;
                savedBotTokenRef = resolvedBotRef;
                hasNewBotToken = createdNewBotToken;
                savedGroup = groupCreated;
                savedGroupId = targetNetId;
                savedNode = createServer;
                savedNodeId = nodeId.Trim();
                savedNetworkId = targetNetId;
                savedServerId = serverId.Trim();
                savedIdentityMode = targetMode;
                savedBridgeToken = plainBridgeToken;
                savedBridgeTokenRef = resolvedNodeRef;
                hasNewToken = createdNewToken;

                stage = Stage.Done;
                Rebuild();
            }
            catch (Exception ex)
            {
                await sections.LoadAsync(discardDraft: true);
                ShowError(ex.Message);
            }
            finally
            {
                busy = false;
                if (stage != Stage.Done) RebuildFooter();
            }
        }

        void RebuildFooter()
        {
            footerPanel.Children.Clear();
            if (stage == Stage.Prompt)
            {
                var skipBtn = new Button { Content = i18n.Text("Not now"), IsCancel = true };
                skipBtn.Classes.Add("ultra-secondary");
                skipBtn.Click += async (_, _) =>
                {
                    if (dontShowAgain.IsChecked == true)
                        await settingsVm.SetQuickStartDismissedAsync(true);
                    dialog.Close();
                };
                var startBtn = new Button { Content = i18n.Text("Start setup") };
                startBtn.Classes.Add("ultra-primary");
                startBtn.Click += async (_, _) =>
                {
                    busy = true;
                    RebuildFooter();
                    try
                    {
                        await sections.EnsureLoadedAsync();
                        RefreshExistingGroups();
                        stage = Stage.Wizard;
                        step = 1;
                        Rebuild();
                    }
                    catch (Exception ex)
                    {
                        ShowError(ex.Message);
                    }
                    finally
                    {
                        busy = false;
                        RebuildFooter();
                    }
                };
                footerPanel.Children.Add(skipBtn);
                footerPanel.Children.Add(startBtn);
                return;
            }

            if (stage == Stage.Wizard)
            {
                var backBtn = new Button
                {
                    Content = i18n.Text(step == 1 ? "Cancel" : "Back"),
                    IsEnabled = !busy
                };
                backBtn.Classes.Add("ultra-secondary");
                backBtn.Click += (_, _) =>
                {
                    ShowError("");
                    if (step == 1) dialog.Close();
                    else { step = 1; Rebuild(); }
                };
                footerPanel.Children.Add(backBtn);

                if (step == 1)
                {
                    var nextBtn = new Button { Content = i18n.Text("Next: Server setup"), IsEnabled = !busy };
                    nextBtn.Classes.Add("ultra-primary");
                    nextBtn.Click += (_, _) =>
                    {
                        var err = ValidateStep1();
                        if (err is not null) { ShowError(err); return; }
                        ShowError("");
                        DisposeQrPanel();
                        step = 2;
                        Rebuild();
                    };
                    footerPanel.Children.Add(nextBtn);
                }
                else
                {
                    var saveLabel = busy
                        ? "Saving..."
                        : !createServer
                            ? "Save bot configuration"
                            : generateNodeToken
                                ? "Save and generate token"
                                : "Save configuration";
                    var saveBtn = new Button
                    {
                        Content = i18n.Text(saveLabel),
                        IsEnabled = !busy && (createServer || platform != "skip")
                    };
                    saveBtn.Classes.Add("ultra-primary");
                    saveBtn.Click += async (_, _) => await SaveAllAsync();
                    footerPanel.Children.Add(saveBtn);
                }
                return;
            }

            if (savedNode)
            {
                var nodesBtn = new Button { Content = i18n.Text("Go to Servers") };
                nodesBtn.Classes.Add("ultra-secondary");
                nodesBtn.Click += (_, _) =>
                {
                    allowDoneClose = true;
                    navigateTarget = "nodes";
                    dialog.Close();
                };
                footerPanel.Children.Add(nodesBtn);
            }
            if (savedBot)
            {
                var routesBtn = new Button { Content = i18n.Text("Go to Routes") };
                routesBtn.Classes.Add("ultra-secondary");
                routesBtn.Click += (_, _) =>
                {
                    allowDoneClose = true;
                    navigateTarget = "routes";
                    dialog.Close();
                };
                footerPanel.Children.Add(routesBtn);
            }
            var doneBtn = new Button { Content = i18n.Text("I have saved it, done") };
            doneBtn.Classes.Add("ultra-primary");
            doneBtn.Click += (_, _) =>
            {
                allowDoneClose = true;
                dialog.Close();
            };
            footerPanel.Children.Add(doneBtn);
        }

        void Rebuild()
        {
            DisposeQrPanel();
            contentHost.Children.Clear();

            if (stage == Stage.Prompt)
            {
                titleText.Text = i18n.Text("Quick Start");
                subtitleText.Text = i18n.Text("Set up a bot platform and a Minecraft server node in one guided flow.");
                rootPanel.MinWidth = 460;

                var desc = new TextBlock
                {
                    Text = i18n.Text("You can bind a QQ Official bot with one-click QR scan (when Core is connected), create a server group or node, and copy your one-time Bridge token immediately after saving."),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20
                };
                contentHost.Children.Add(desc);
                contentHost.Children.Add(dontShowAgain);
                RebuildFooter();
                return;
            }

            rootPanel.MinWidth = 600;
            if (stage == Stage.Wizard && step == 1)
            {
                titleText.Text = i18n.Text("Quick Start · 1 / 2 Bot Platform");
                subtitleText.Text = i18n.Text("Choose a platform and fill in the main settings.");

                var pickerPanel = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
                foreach (var (id, label) in new[]
                {
                    ("qq.official", "QQ Official (QR)"),
                    ("onebot.v11", "OneBot v11"),
                    ("discord", "Discord"),
                    ("skip", "Skip bot")
                })
                {
                    var btn = new Button { Content = i18n.Text(label) };
                    btn.Classes.Add(platform == id ? "ultra-primary" : "ultra-secondary");
                    btn.Click += (_, _) =>
                    {
                        ShowError("");
                        platform = id;
                        botAccountId = "";
                        botTokenRef = "";
                        botRawSecret = "";
                        botAllowInsecureRemote = false;
                        botBoundViaQr = false;
                        botGenerateSecret = id == "onebot.v11";
                        qqMode = id == "qq.official" && api.IsAuthenticated ? "scan" : "manual";
                        botId = id == "qq.official" ? "qq-main" : id == "discord" ? "discord-main" : "onebot-main";
                        cachedBotSecret = null;
                        Rebuild();
                    };
                    pickerPanel.Children.Add(btn);
                }
                contentHost.Children.Add(pickerPanel);

                if (platform != "skip")
                {
                    var idBox = new TextBox { Text = botId, Watermark = "qq-main" };
                    idBox.TextChanged += (_, _) => botId = idBox.Text ?? "";
                    contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Connection ID *"), idBox));

                    if (platform == "qq.official")
                    {
                        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                        var scanBtn = new Button { Content = i18n.Text("One-click QR Setup") };
                        scanBtn.Classes.Add(qqMode == "scan" ? "ultra-primary" : "ultra-secondary");
                        scanBtn.Click += (_, _) =>
                        {
                            qqMode = "scan";
                            if (!botBoundViaQr) { botAccountId = ""; botRawSecret = ""; botTokenRef = ""; }
                            ShowError("");
                            Rebuild();
                        };
                        var manualBtn = new Button { Content = i18n.Text("Manual Entry") };
                        manualBtn.Classes.Add(qqMode == "manual" ? "ultra-primary" : "ultra-secondary");
                        manualBtn.Click += (_, _) => { qqMode = "manual"; ShowError(""); Rebuild(); };
                        modeRow.Children.Add(scanBtn);
                        modeRow.Children.Add(manualBtn);
                        contentHost.Children.Add(modeRow);

                        if (qqMode == "scan")
                        {
                            qqBindPanel = new QQOfficialQuickBindPanel(
                                api,
                                dialog,
                                (appId, secretRef) =>
                                {
                                    botAccountId = appId;
                                    botTokenRef = secretRef;
                                    botRawSecret = "";
                                    botGenerateSecret = false;
                                    botEnabled = true;
                                    botBoundViaQr = true;
                                    if (botId.StartsWith("qq-main", StringComparison.Ordinal) && appId.Length >= 6)
                                    {
                                        var connIds = sections.GetCollectionRows("connections").Select(r => r.Data["id"]?.ToString() ?? "").ToHashSet(StringComparer.Ordinal);
                                        botId = PickUnique($"qq-{appId[^6..]}", connIds);
                                        idBox.Text = botId;
                                    }
                                    ShowError("");
                                },
                                ShowError,
                                autoStart: false);
                            contentHost.Children.Add(qqBindPanel.View);
                        }
                        else
                        {
                            var appBox = new TextBox { Text = botAccountId, Watermark = "AppID" };
                            appBox.TextChanged += (_, _) => botAccountId = appBox.Text ?? "";
                            contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Official application / AppID"), appBox));

                            var secBox = new TextBox { Text = string.IsNullOrEmpty(botRawSecret) ? botTokenRef : botRawSecret, PasswordChar = '●', Watermark = i18n.Text("AppSecret (32+ chars) or file:...") };
                            secBox.TextChanged += (_, _) =>
                            {
                                var v = (secBox.Text ?? "").Trim();
                                if (v.StartsWith("file:", StringComparison.Ordinal) || v.StartsWith("env:", StringComparison.Ordinal) || v.Length == 0)
                                { botTokenRef = v; botRawSecret = ""; }
                                else { botTokenRef = ""; botRawSecret = v; }
                            };
                            contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("AppSecret"), secBox));

                            var sandboxCheck = new CheckBox { Content = i18n.Text("Use sandbox environment"), IsChecked = botSandbox };
                            sandboxCheck.IsCheckedChanged += (_, _) => botSandbox = sandboxCheck.IsChecked == true;
                            contentHost.Children.Add(sandboxCheck);
                        }
                    }
                    else if (platform == "onebot.v11")
                    {
                        var qqBox = new TextBox { Text = botAccountId, Watermark = "123456789" };
                        qqBox.TextChanged += (_, _) => botAccountId = qqBox.Text ?? "";
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Bot QQ Number *"), qqBox));

                        var epBox = new TextBox { Text = botEndpoint, Watermark = "ws://127.0.0.1:3001" };
                        epBox.TextChanged += (_, _) => botEndpoint = epBox.Text ?? "";
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("WebSocket Endpoint *"), epBox));

                        var genCheck = new CheckBox { Content = i18n.Text("Generate random Access Token automatically"), IsChecked = botGenerateSecret };
                        var tokBox = new TextBox { Text = botRawSecret, PasswordChar = '●', IsEnabled = !botGenerateSecret, Watermark = i18n.Text("Access Token (32+ chars)") };
                        genCheck.IsCheckedChanged += (_, _) =>
                        {
                            botGenerateSecret = genCheck.IsChecked == true;
                            tokBox.IsEnabled = !botGenerateSecret;
                        };
                        tokBox.TextChanged += (_, _) => botRawSecret = tokBox.Text ?? "";
                        contentHost.Children.Add(genCheck);
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Access Token"), tokBox));
                        var insecureCheck = new CheckBox { Content = i18n.Text("Allow insecure remote ws:// (needed for LAN/remote OneBot)"), IsChecked = botAllowInsecureRemote };
                        insecureCheck.IsCheckedChanged += (_, _) => botAllowInsecureRemote = insecureCheck.IsChecked == true;
                        contentHost.Children.Add(insecureCheck);
                    }
                    else if (platform == "discord")
                    {
                        var appBox = new TextBox { Text = botAccountId, Watermark = "Application ID" };
                        appBox.TextChanged += (_, _) => botAccountId = appBox.Text ?? "";
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Application ID *"), appBox));

                        var tokBox = new TextBox { Text = botRawSecret, PasswordChar = '●', Watermark = i18n.Text("Discord Bot Token (32+ chars)") };
                        tokBox.TextChanged += (_, _) => botRawSecret = tokBox.Text ?? "";
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Bot Token *"), tokBox));
                    }

                    var enabledCheck = new CheckBox { Content = i18n.Text("Enable this bot after saving"), IsChecked = botEnabled };
                    enabledCheck.IsCheckedChanged += (_, _) => botEnabled = enabledCheck.IsChecked == true;
                    contentHost.Children.Add(enabledCheck);
                }

                RebuildFooter();
                return;
            }

            if (stage == Stage.Wizard && step == 2)
            {
                titleText.Text = i18n.Text("Quick Start · 2 / 2 Server Group & Node");
                subtitleText.Text = i18n.Text("Create a server group (or directly add a server node) and prepare the Bridge token.");

                var createServerCheck = new CheckBox { Content = i18n.Text("Also create a game server node"), IsChecked = createServer };
                createServerCheck.IsCheckedChanged += (_, _) => { createServer = createServerCheck.IsChecked == true; Rebuild(); };
                contentHost.Children.Add(createServerCheck);

                if (!createServer)
                {
                    var skipServerNotice = new TextBlock
                    {
                        Text = i18n.Text(platform == "skip"
                            ? "Select a bot platform on step 1 or enable creating a game server node."
                            : "Only the bot configuration will be saved. You can add server nodes later in Game servers."),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 12
                    };
                    skipServerNotice.Classes.Add("ultra-muted");
                    var noticeCard = new Border { Child = skipServerNotice };
                    noticeCard.Classes.Add("ultra-subcard");
                    contentHost.Children.Add(noticeCard);
                }

                if (createServer)
                {
                    var modeRow = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
                    var newBtn = new Button { Content = i18n.Text("New Server Group + Node") };
                    newBtn.Classes.Add(groupMode == "new" ? "ultra-primary" : "ultra-secondary");
                    newBtn.Click += (_, _) => { groupMode = "new"; sessionAuthority = true; Rebuild(); };
                    modeRow.Children.Add(newBtn);

                    if (existingGroupChoices.Count > 0)
                    {
                        var existBtn = new Button { Content = i18n.Text("Join Existing Group") };
                        existBtn.Classes.Add(groupMode == "existing" ? "ultra-primary" : "ultra-secondary");
                        existBtn.Click += (_, _) =>
                        {
                            groupMode = "existing";
                            var match = existingGroupChoices.FirstOrDefault(g => g.Id == existingGroupId);
                            sessionAuthority = !match.HasAuthority;
                            Rebuild();
                        };
                        modeRow.Children.Add(existBtn);
                    }
                    if (!hasExplicitGroups)
                    {
                        var directBtn = new Button { Content = i18n.Text("Direct Server Node") };
                        directBtn.Classes.Add(groupMode == "none" ? "ultra-primary" : "ultra-secondary");
                        directBtn.Click += (_, _) => { groupMode = "none"; Rebuild(); };
                        modeRow.Children.Add(directBtn);
                    }
                    contentHost.Children.Add(modeRow);

                    if (groupMode == "new")
                    {
                        var gIdBox = new TextBox { Text = groupId, Watermark = "main" };
                        gIdBox.TextChanged += (_, _) => groupId = gIdBox.Text ?? "";
                        var gNameBox = new TextBox { Text = groupName, Watermark = "Main" };
                        gNameBox.TextChanged += (_, _) => groupName = gNameBox.Text ?? "";
                        var modeCombo = new ComboBox { ItemsSource = new[] { "offline", "online", "forwarded" }, SelectedItem = identityMode, HorizontalAlignment = HorizontalAlignment.Stretch };
                        modeCombo.SelectionChanged += (_, _) => identityMode = modeCombo.SelectedItem?.ToString() ?? "offline";
                        var wlCheck = new CheckBox { Content = i18n.Text("Enable binding whitelist"), IsChecked = whitelistEnabled };
                        wlCheck.IsCheckedChanged += (_, _) => whitelistEnabled = wlCheck.IsChecked == true;

                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Server group ID *"), gIdBox));
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Server group name"), gNameBox));
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Identity mode *"), modeCombo));
                        contentHost.Children.Add(wlCheck);
                    }
                    else if (groupMode == "existing")
                    {
                        var combo = new ComboBox
                        {
                            ItemsSource = existingGroupChoices.Select(g => g.Label).ToList(),
                            SelectedIndex = Math.Max(0, existingGroupChoices.FindIndex(g => g.Id == existingGroupId)),
                            HorizontalAlignment = HorizontalAlignment.Stretch
                        };
                        combo.SelectionChanged += (_, _) =>
                        {
                            if (combo.SelectedIndex >= 0 && combo.SelectedIndex < existingGroupChoices.Count)
                            {
                                existingGroupId = existingGroupChoices[combo.SelectedIndex].Id;
                                var match = existingGroupChoices[combo.SelectedIndex];
                                sessionAuthority = !match.HasAuthority;
                                Rebuild();
                            }
                        };
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Existing server group *"), combo));
                    }
                    else
                    {
                        var netBox = new TextBox { Text = groupId, Watermark = "main" };
                        netBox.TextChanged += (_, _) => groupId = netBox.Text ?? "";
                        var modeCombo = new ComboBox { ItemsSource = new[] { "offline", "online", "forwarded" }, SelectedItem = identityMode, HorizontalAlignment = HorizontalAlignment.Stretch };
                        modeCombo.SelectionChanged += (_, _) => identityMode = modeCombo.SelectedItem?.ToString() ?? "offline";
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Network ID *"), netBox));
                        contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Identity mode *"), modeCombo));
                    }

                    var nIdBox = new TextBox { Text = nodeId, Watermark = "survival" };
                    nIdBox.TextChanged += (_, _) => nodeId = nIdBox.Text ?? "";
                    var sIdBox = new TextBox { Text = serverId, Watermark = "survival" };
                    sIdBox.TextChanged += (_, _) => serverId = sIdBox.Text ?? "";
                    contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Node ID *"), nIdBox));
                    contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Server ID *"), sIdBox));

                    var genTokenCheck = new CheckBox { Content = i18n.Text("Generate random Bridge token automatically"), IsChecked = generateNodeToken };
                    var nodeTokBox = new TextBox { Text = rawNodeToken, PasswordChar = '●', IsEnabled = !generateNodeToken, Watermark = i18n.Text("Custom Bridge token (32+ chars) or file:...") };
                    genTokenCheck.IsCheckedChanged += (_, _) =>
                    {
                        generateNodeToken = genTokenCheck.IsChecked == true;
                        nodeTokBox.IsEnabled = !generateNodeToken;
                    };
                    nodeTokBox.TextChanged += (_, _) => rawNodeToken = nodeTokBox.Text ?? "";
                    contentHost.Children.Add(genTokenCheck);
                    contentHost.Children.Add(ModalDialog.LabeledControl(i18n.Text("Bridge Token"), nodeTokBox));

                    var gateCheck = new CheckBox { Content = i18n.Text("Enable login gate"), IsChecked = loginGate };
                    gateCheck.IsCheckedChanged += (_, _) => loginGate = gateCheck.IsChecked == true;
                    contentHost.Children.Add(gateCheck);
                }

                RebuildFooter();
                return;
            }

            // Stage.Done
            titleText.Text = i18n.Text("Setup complete · Configure token on your server");
            subtitleText.Text = i18n.Text("Your changes have been saved. Copy the one-time Bridge token below into your game server configuration.");

            var summaryCard = new Border
            {
                Child = new TextBlock
                {
                    Text = string.Join("\n", new[]
                    {
                        savedBot ? $"{i18n.Text("Bot connection")}: {savedBotId} ({savedBotType})" : null,
                        savedGroup ? $"{i18n.Text("Server group")}: {savedGroupId}" : null,
                        savedNode ? $"{i18n.Text("Game server node")}: {savedNodeId} -> {savedNetworkId}/{savedServerId} ({savedIdentityMode})" : null
                    }.Where(s => s is not null)),
                    TextWrapping = TextWrapping.Wrap
                }
            };
            summaryCard.Classes.Add("ultra-subcard");
            contentHost.Children.Add(summaryCard);

            if (savedBot && hasNewBotToken)
            {
                var botTokenStack = new StackPanel { Spacing = 8 };
                botTokenStack.Children.Add(BuildCopyRow(i18n, dialog, "Bot Access Token reference", savedBotTokenRef));
                botTokenStack.Children.Add(BuildCopyRow(i18n, dialog, "Bot Access Token (shown once)", savedBotToken));
                var botTokenCard = new Border { Child = botTokenStack };
                botTokenCard.Classes.Add("ultra-subcard");
                contentHost.Children.Add(botTokenCard);
            }

            if (savedNode)
            {
                var endpointBase = api.ConfiguredEndpoint ?? new Uri($"http://127.0.0.1:{DesktopSettings.DefaultCorePort}/");
                var wsScheme = endpointBase.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
                var bridgeUrl = $"{wsScheme}://{endpointBase.Authority}/bridge/v1";

                var detailStack = new StackPanel { Spacing = 8 };
                if (endpointBase.IsLoopback)
                {
                    var warn = new TextBlock
                    {
                        Text = i18n.Text("Core is currently listening on loopback. Remote Minecraft servers cannot reach this address until you switch network access to LAN/Public in Settings."),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 12
                    };
                    warn.Bind(TextBlock.ForegroundProperty, warn.GetResourceObservable("UltraWarningBrush"));
                    detailStack.Children.Add(warn);
                }

                detailStack.Children.Add(BuildCopyRow(i18n, dialog, "Game server WebSocket URL", bridgeUrl));
                detailStack.Children.Add(BuildCopyRow(i18n, dialog, "Node identifier", savedNodeId));
                detailStack.Children.Add(BuildCopyRow(i18n, dialog, "Assigned server group", savedNetworkId));
                detailStack.Children.Add(BuildCopyRow(i18n, dialog, "Server identifier / Verification mode", $"{savedServerId} / {DisplayFormatters.IdentityModeLabel(savedIdentityMode)}"));
                detailStack.Children.Add(BuildCopyRow(i18n, dialog, "Plugin auth headers", $"X-SBU-Client: sbu-bridge-v1 | X-SBU-Node-ID: {savedNodeId} | Authorization: Bearer <token>"));
                detailStack.Children.Add(hasNewToken
                    ? BuildCopyRow(i18n, dialog, "Connection token (shown once)", savedBridgeToken)
                    : BuildCopyRow(i18n, dialog, "Connection token reference", savedBridgeTokenRef));

                var tokenCard = new Border { Child = detailStack };
                tokenCard.Classes.Add("ultra-subcard");
                contentHost.Children.Add(tokenCard);
            }

            if (savedBotType == "qq.official")
            {
                contentHost.Children.Add(QQOfficialQuickBindPanel.BuildChecklist(i18n));
            }

            RebuildFooter();
        }

        static Control BuildCopyRow(LocalizationService i18n, Window owner, string label, string value)
        {
            var grid = new Grid { ColumnSpacing = 8, ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var tb = new TextBox { Text = value, IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"), FontSize = 12 };
            var copyBtn = new Button { Content = i18n.Text("Copy") };
            copyBtn.Classes.Add("ultra-secondary");
            copyBtn.Click += async (_, _) =>
            {
                if (owner.Clipboard is null) return;
                await owner.Clipboard.SetTextAsync(value);
                copyBtn.Content = i18n.Text("Copied");
            };
            Grid.SetColumn(tb, 0);
            Grid.SetColumn(copyBtn, 1);
            grid.Children.Add(tb);
            grid.Children.Add(copyBtn);
            return ModalDialog.LabeledControl(i18n.Text(label), grid);
        }

        dialog.Closing += (_, e) =>
        {
            if (busy || (stage == Stage.Done && (hasNewToken || hasNewBotToken) && !allowDoneClose))
                e.Cancel = true;
        };
        dialog.Closed += (_, _) => DisposeQrPanel();

        if (startInWizard)
        {
            await sections.EnsureLoadedAsync();
            RefreshExistingGroups();
        }
        Rebuild();
        await dialog.ShowDialog(owner);
        return navigateTarget;
    }
}
