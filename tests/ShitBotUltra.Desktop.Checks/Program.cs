using System.Text.Json;
using System.Text.Json.Nodes;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("Assertion failed: " + message);
}

static void CheckLocalization()
{
    var i18n = LocalizationService.Current;
    i18n.SetPreference("zh-CN");
    Assert(i18n.IsChinese, "Expected zh-CN to set IsChinese=true");
    Assert(i18n.Text("Overview") == "概览", "Expected Overview -> 概览");
    Assert(i18n.Text("Discord Bot") == "Discord 机器人", "Expected Discord Bot translation");
    Assert(i18n.Text("Change Core admin token") == "修改 Core 管理员口令", "Expected admin token dialog translation");
    Assert(i18n.Text("Stopping managed Core...") == "正在停止由 Desktop 启动的 Core...", "Expected exit core stopping translation");
    Assert(i18n.Text("Desktop stops the Core process it started itself when exiting. Minimizing to the tray keeps Core running.").Contains("退出 Desktop 时会自动停止", StringComparison.Ordinal), "Expected updated Dashboard exit copy");
    Assert(i18n.Text("Network Access") == "网络访问与局域网/公网开放", "Expected Network Access translation");
    Assert(i18n.Text("Glass & Blur") == "外观与模糊玻璃", "Expected Glass & Blur translation");
    Assert(i18n.Text("Collapse sidebar") == "收起侧边栏", "Expected Collapse sidebar translation");
    Assert(i18n.Text("Expand sidebar") == "展开侧边栏", "Expected Expand sidebar translation");
    Assert(i18n.Text("View What's Changed") == "查看更新日志", "Expected View What's Changed translation");
    Assert(i18n.Text("Password reset & SMTP") == "密码重置与 SMTP", "Expected Password reset & SMTP translation");
    Assert(i18n.Text("Reset password") == "重置密码", "Expected Reset password translation");
    Assert(i18n.Text("Set recovery email") == "设置找回邮箱", "Expected Set recovery email translation");
    Assert(i18n.Text("Test SMTP") == "测试 SMTP", "Expected Test SMTP translation");
    Assert(i18n.Text("Change player password") == "修改玩家密码", "Expected Change player password translation");
    Assert(i18n.Text("Email subject template (optional)") == "邮件主题模板（可选）", "Expected Email subject template translation");
    Assert(i18n.Text("Enter a valid whole number for integer fields.") == "整数字段必须输入有效的整数。", "Expected Integer validation translation");
    Assert(i18n.Text("Live · Cache & DB") == "已实时生效 · 缓存与数据库", "Expected Live · Cache & DB translation");
    Assert(i18n.Text("Unsaved edits") == "有未保存修改", "Expected Unsaved edits translation");
    Assert(i18n.Text("Restart required") == "需重启切换底层连接", "Expected Restart required translation");
    Assert(i18n.Text("Offline (config.yaml)") == "离线模式 (config.yaml)", "Expected Offline (config.yaml) translation");
    Assert(i18n.Text("Create") == "创建", "Expected Create translation");
    Assert(i18n.Text("Loading configuration...") == "正在加载配置...", "Expected Loading configuration... translation");
    Assert(i18n.Text("Changes are cached in memory, persisted to the database, and active immediately.") == "配置已写入内存缓存与数据库并实时生效，无需重启 Core。", "Expected live hint translation");
    Assert(i18n.Text("Click Save to apply immediately and persist to cache & database.") == "点击保存即可立即热更新生效并写入缓存与数据库。", "Expected dirty hint translation");
    Assert(i18n.Text("HTTP listener or database engine changed. Restart Core to switch connection.") == "HTTP 监听或数据库存储引擎已变更，重启 Core 后切换底层连接。", "Expected restart hint translation");
    Assert(i18n.Text("Core is not connected. Changes write to local config.yaml for next startup.") == "Core 未连接，修改直接写入本地 config.yaml，下次启动生效。", "Expected offline hint translation");
    Assert(i18n.Text("This removes the record immediately. Core rejects deletion if another record still references it.") == "此操作将立即删除该记录；若其他记录仍引用它，Core 会拒绝删除。", "Expected instant delete confirm translation");
    Assert(i18n.Text("Core is currently offline. Connect or start Core to manage this group's live blacklist and commands.") == "当前未连接 Core（离线模式），连接或启动 Core 后即可管理该群组的在线黑名单与指令诊断。", "Expected offline group notice translation");
    Assert(i18n.Text("Policy edits apply immediately once you click Save in the toolbar above.") == "点击上方工具栏“保存”后，策略修改将立即写入缓存与数据库并生效。", "Expected group policy hint translation");
    Assert(i18n.Text("The schedule stays synced with Core's live task cache. Saving edits reloads tasks immediately; a manual run does not move the next scheduled time.") == "调度与 Core 实时任务缓存保持同步，保存修改后任务会立即重载；手动执行不会改变下次计划时间。", "Expected tasks live hint translation");
    Assert(i18n.Text("Snapshot and latest 100 runs loaded.") == "已加载快照及最近 100 次运行记录。", "Expected tasks snapshot status translation");
    Assert(i18n.Text("No game networks configured yet. Add a Minecraft server node to get started.") == "尚未配置游戏网络，添加一个 Minecraft 服务器节点即可开始。", "Expected dashboard empty networks translation");
    Assert(i18n.Text("Loaded live configuration from Core. Restart Core to apply pending HTTP or database changes.") == "已从 Core 加载实时配置。重启 Core 以应用待生效的 HTTP 或数据库变更。", "Expected loaded live restart-required translation");
    Assert(i18n.Text("Connected to Core live cache & database. Changes take effect immediately without restart.") == "已连接 Core 实时缓存与数据库，修改无需重启即可立即生效。", "Expected connected live cache & db translation");
    Assert(i18n.Text("Core is offline. Editing local config.yaml directly; changes will load on next Core start.") == "Core 当前离线，正在直接编辑本地 config.yaml，下次启动 Core 时生效。", "Expected offline editing translation");
    Assert(i18n.Text("Saved to Core database & config.yaml. Restart Core to switch database or listener transport.") == "已保存至 Core 数据库与 config.yaml，重启 Core 后切换数据库或监听传输。", "Expected saved restart-required translation");
    Assert(i18n.Text("Saved to Core cache & database and activated immediately.") == "已写入 Core 缓存与数据库并立即生效。", "Expected saved live translation");
    Assert(i18n.Text("Core is offline. Saved to local config.yaml; changes will load on next Core start.") == "Core 当前离线，已保存至本地 config.yaml，下次启动 Core 时生效。", "Expected saved offline translation");
    Assert(i18n.Text("Failed to create a unique secret name after multiple conflicts.") == "多次冲突后仍无法生成唯一的凭据名称。", "Expected secret conflict exhaustion translation");
    Assert(i18n.Text("A secret name is required.") == "必须提供凭据名称。", "Expected secret name required translation");
    Assert(i18n.Text("A configuration revision is required.") == "必须提供配置版本号。", "Expected revision required translation");
    Assert(i18n.Text("Core's live configuration changed while offline. Reload and merge before saving.") == "离线期间 Core 的实时配置已发生变更，请重新加载并合并后再保存。", "Expected offline-to-live conflict translation");
    Assert(i18n.Text("This Core instance was not started by this Desktop session. Restart it from its own host.") == "此 Core 实例并非由当前 Desktop 会话启动，请在其所属宿主中重启。", "Expected non-managed restart error translation");
    Assert(i18n.Text("This group is not yet loaded in the live runtime snapshot. Click Refresh to sync.") == "该群组尚未出现在实时运行快照中，请点击刷新以同步。", "Expected live snapshot pending group notice translation");
    Assert(i18n.Text("Auto refresh (WS 2s)") == "实时自动刷新 (WS 2s)", "Expected Auto refresh (WS 2s) translation");
    Assert(i18n.Text("Auto-refresh telemetry live over WebSocket (2s) while connected") == "连接 Core 后通过 WebSocket 实时自动刷新遥测数据 (2s)", "Expected WS 2s auto-refresh tooltip translation");
    Assert(i18n.Text("Removal changes this draft only. Core rejects saving if another record still references it.") == "移除仅修改当前草稿。若其他记录仍引用此记录，Core 会拒绝保存。", "Expected restored draft removal translation");
    Assert(i18n.Text("The schedule uses the running Core snapshot. Configuration edits require a Core restart; a manual run does not move the next scheduled time.") == "调度采用 Core 运行快照。修改配置后须重启；手动执行不会改变下次计划时间。", "Expected restored tasks restart translation");
    Assert(i18n.Text("Policy edits stay in the draft until you click Save in the toolbar above. Restart Core to activate changes.") == "策略修改会保存在草稿中，点击上方工具栏“保存”并重启 Core 后生效。", "Expected restored group policy draft translation");
    Assert(i18n.Text("This group is staged in config.yaml only. Save & restart Core to manage its live blacklist and commands.") == "该群组目前仅暂存于 config.yaml 草稿中，保存并重启 Core 后即可管理其在线黑名单与指令诊断。", "Expected restored staged group translation");
    Assert(i18n.Text("Snapshot and latest 100 runs loaded. Saved configuration changes require a Core restart.") == "已加载快照及最近 100 次运行记录。保存的配置修改需要重启 Core。", "Expected restored tasks snapshot restart translation");
    Assert(i18n.Text("No game networks configured yet. Add a Minecraft server node and restart Core to get started.") == "尚未配置游戏网络。请先添加 Minecraft 服务器节点并重启 Core。", "Expected restored empty networks restart translation");

    i18n.SetPreference("en-US");
    Assert(!i18n.IsChinese, "Expected en-US to set IsChinese=false");
    Assert(i18n.Text("Discord Bot") == "Discord Bot", "Expected English passthrough");
    Assert(i18n.Text("Network Access") == "Network Access", "Expected Network Access English passthrough");
    Console.WriteLine("[PASS] CheckLocalization");
}

static async Task CheckCredentialReaderAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), "sbu-desktop-checks-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(dir, "secrets"));
    try
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "config.yaml"), "config_version: 1\nhttp:\n  listen: 127.0.0.1:17880\n  admin_token: file:admin.token\n");
        await File.WriteAllTextAsync(Path.Combine(dir, "secrets", "admin.token"), "admin123\n");
        var token = await CoreCredentialReader.TryReadAdminTokenAsync(dir);
        Assert(token == "admin123", $"Expected admin123 to be accepted (got {token})");

        await File.WriteAllTextAsync(Path.Combine(dir, "secrets", "admin.token"), "short\n");
        var rejected = false;
        try { await CoreCredentialReader.TryReadAdminTokenAsync(dir); }
        catch (InvalidDataException) { rejected = true; }
        Assert(rejected, "Expected <8 byte admin token to throw InvalidDataException");
    }
    finally
    {
        Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckCredentialReaderAsync");
}

static void CheckContractsAndFormatters()
{
    LocalizationService.Current.SetPreference("zh-CN");
    Assert(DisplayFormatters.ProtocolLabel("discord") == "Discord 机器人", "ProtocolLabel discord mismatch");
    Assert(DisplayFormatters.ProtocolLabel("onebot.v11") == "OneBot v11", "ProtocolLabel onebot mismatch");
    Assert(DisplayFormatters.FormatOwner("discord", "111222", "999") == "Discord · 999", "FormatOwner discord mismatch");

    var statusJson = """
    {
      "component": "shitbotteam.ultra.core",
      "version": "1.0.0",
      "admin_api_version": 1,
      "bridge_protocol_version": 1,
      "instance_id": "abc",
      "state": "running",
      "url": "http://127.0.0.1:17880",
      "nodes": [],
      "adapters": [],
      "webui_enabled": true,
      "default_admin_token": true,
      "has_custom_admin_token": false,
      "public_listener": true
    }
    """;
    var status = JsonSerializer.Deserialize(statusJson, CoreJsonContext.Default.CoreStatus);
    Assert(status is not null && status.DefaultAdminToken && !status.HasCustomAdminToken && status.PublicListener, "Expected CoreStatus boolean flags parsed");

    var browserJson = """
    {
      "platform": "win64",
      "supported": true,
      "runtime_enabled": true,
      "runtime_browser_path": "C:\\\\browsers\\\\chrome-headless-shell.exe",
      "runtime_browser_version": "HeadlessChrome/134.0.0.0",
      "managed": { "installed": true, "version": "134.0.0.0", "platform": "win64", "size": 1024 },
      "task": { "phase": "installed", "progress": 100 }
    }
    """;
    var browserState = JsonSerializer.Deserialize<BrowserState>(browserJson);
    Assert(browserState is not null && browserState.RuntimeEnabled && browserState.Managed.Installed, "Expected BrowserState deserialized");
    Assert(DisplayFormatters.EventTitle("browser.download.changed") == "无头浏览器任务状态更新", "Expected browser event title localization");
    Assert(DisplayFormatters.EventTitle("rendering.browser") == "无头浏览器任务状态更新", "Expected rendering.browser event title localization");
    Assert(DisplayFormatters.EventTitle("blacklist.changed") == "黑名单已更新", "Expected blacklist event title localization");

    var telemetryDashJson = """
    {
      "generated_at": "2026-12-12T06:00:00Z",
      "counts": { "players": 5, "online": 2, "bound": 3, "whitelist_only": 1, "unlisted": 1 },
      "host_metrics": { "cpu_percent": 12.5, "num_cpu": 4, "memory_rss_bytes": 52428800, "heap_alloc_bytes": 10485760, "sys_bytes": 33554432, "goroutines": 32, "os": "windows", "arch": "amd64", "database_driver": "sqlite" },
      "node_statuses": [
        { "id": "survival", "network_id": "main", "server_id": "survival", "connected": true, "platform": "paper", "telemetry": { "online_players": 2, "max_players": 20, "used_memory_bytes": 536870912, "max_memory_bytes": 1073741824, "cpu_percent": 18.2, "tps": 20.0, "mspt": 11.4 } }
      ]
    }
    """;
    var dash = JsonSerializer.Deserialize(telemetryDashJson, CoreJsonContext.Default.DashboardSnapshot);
    Assert(dash?.HostMetrics?.DatabaseDriver == "sqlite", "Expected CoreHostMetrics deserialized via source gen");
    Assert(dash is not null && dash.NodeStatuses.Count == 1 && dash.NodeStatuses[0].Telemetry?.CpuPercent == 18.2, "Expected NodeTelemetry deserialized");
    var row = NodeTelemetryRow.From(dash!.NodeStatuses[0]);
    Assert(row.TpsText == "20" && row.CpuText == "18.2%", $"Unexpected NodeTelemetryRow formatting: {row}");
    var reported = dash.NodeStatuses[0];
    var offline = NodeTelemetryRow.From(reported with { Connected = false });
    Assert(offline.PlayersText == "—" && offline.TpsText == "—" && offline.MsptText == "—",
        "Disconnected nodes must not show prior samples");
    var unsampled = NodeTelemetryRow.From(reported with { Telemetry = null });
    Assert(unsampled.Connected && unsampled.PlayersText == "—" && unsampled.TpsText == "—",
        "Connected nodes must show missing values without changing connection state");
    var zero = NodeTelemetryRow.From(reported with { Telemetry = new ServerPerformanceMetrics { OnlinePlayers = 0 } });
    Assert(zero.PlayersText == "0" && zero.TpsText == "—",
        "Reported zero players must not be confused with missing data, and absent capacity must not show / 0");
    Assert(shitbotteam.ultra.desktop.ViewModels.SectionsViewModel.SectionChoices.Any(c => c.Value == "server_groups")
        && shitbotteam.ultra.desktop.ViewModels.SectionsViewModel.SectionChoices.Any(c => c.Value == "database")
        && shitbotteam.ultra.desktop.ViewModels.SectionsViewModel.SectionChoices.Any(c => c.Value == "password_reset"),
        "Expected server_groups, database and password_reset sections registered");
    Assert(DisplayFormatters.ActionLabel("password.reset") == "重置玩家密码", "Expected password.reset action label");
    Assert(DisplayFormatters.ActionLabel("password.change") == "修改玩家密码", "Expected password.change action label");
    Assert(DisplayFormatters.CapabilityLabel("game.password.reset") == "重置玩家密码", "Expected game.password.reset capability label");
    Assert(DisplayFormatters.CapabilityLabel("game.password.change") == "修改玩家密码", "Expected game.password.change capability label");
    Assert(DisplayFormatters.EventTitle("password.reset") == "已执行密码重置", "Expected password.reset event title localization");

    var schemaVm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(new CoreApiClient(new HttpClient()));
    var nodeFields = schemaVm.GetFields("nodes", new JsonObject { ["actions"] = new JsonArray() }, persisted: false);
    var actionsField = nodeFields.First(f => f.Path == "actions");
    Assert(actionsField.Choices!.Any(c => c.Value == "password.reset") && actionsField.Choices!.Any(c => c.Value == "password.change"),
        "Expected password.reset and password.change in node GameActions choices");

    var prObjDraft = new JsonObject();
    var prFields = schemaVm.GetFields("password_reset", prObjDraft, persisted: false);
    var cooldownField = prFields.First(f => f.Path == "cooldown_seconds");
    Assert(cooldownField.DefaultValue == "60", $"Expected password_reset cooldown_seconds default 60, got {cooldownField.DefaultValue}");
    var execModeField = prFields.First(f => f.Path == "execution_mode");
    Assert(execModeField.DefaultValue == "bridge", $"Expected password_reset execution_mode default bridge, got {execModeField.DefaultValue}");
    Assert(prFields.Any(f => f.Path == "smtp.subject_template") && prFields.Any(f => f.Path == "smtp.body_template"),
        "Expected smtp.subject_template and smtp.body_template fields in password_reset schema");

    var permJson = JsonSerializer.Serialize(
        new ActionPermissionCheckPayload(new ActionPlayerRef("Steve", "", "offline"), "sbu.admin"),
        CoreJsonContext.Default.ActionPermissionCheckPayload);
    Assert(permJson.Contains("\"permission\":\"sbu.admin\"", StringComparison.Ordinal), $"Unexpected perm payload JSON: {permJson}");
    var phJson = JsonSerializer.Serialize(
        new ActionPlaceholderResolvePayload(new ActionPlayerRef("Steve", "", "offline"), "%player_name%"),
        CoreJsonContext.Default.ActionPlaceholderResolvePayload);
    Assert(phJson.Contains("\"text\":\"%player_name%\"", StringComparison.Ordinal), $"Unexpected placeholder payload JSON: {phJson}");
    var actionsVm = new shitbotteam.ultra.desktop.ViewModels.ActionsViewModel(new CoreApiClient(new HttpClient()));
    actionsVm.SelectedAction = new ActionOption("permission.check", "Check game permission", false);
    Assert(actionsVm.UsesPlayer && actionsVm.UsesPermission && !actionsVm.UsesPlaceholder && !actionsVm.UsesParameters,
        "Expected typed permission.check flags on ActionsViewModel");
    actionsVm.SelectedAction = new ActionOption("placeholder.resolve", "Resolve placeholders", false);
    Assert(actionsVm.UsesPlayer && !actionsVm.UsesPermission && actionsVm.UsesPlaceholder && !actionsVm.UsesParameters,
        "Expected typed placeholder.resolve flags on ActionsViewModel");
    var invalidIntRejected = false;
    try { schemaVm.WriteFieldValue("password_reset", prObjDraft, cooldownField, "abc"); }
    catch (InvalidDataException) { invalidIntRejected = true; }
    Assert(invalidIntRejected, "Expected invalid integer text to throw InvalidDataException");
    schemaVm.WriteFieldValue("password_reset", prObjDraft, cooldownField, "90");
    Assert(prObjDraft["cooldown_seconds"]?.GetValue<long>() == 90, "Expected valid integer text stored as JSON number");

    var hostStateJson = """
    {
      "enabled": true,
      "can_install": true,
      "repository": "ShitBot-Team/ShitBotUltra-CLI",
      "current_version": "1.0.0",
      "phase": "available",
      "release": {
        "version": "1.2.0",
        "url": "https://github.com/ShitBot-Team/ShitBotUltra-CLI/releases/tag/1.2.0",
        "notes": "v1.2.0 notes",
        "changelog": [
          { "version": "1.2.0", "url": "https://github.com/ShitBot-Team/ShitBotUltra-CLI/releases/tag/1.2.0", "notes": "Added reset" }
        ],
        "asset_name": "sbu.zip",
        "size": 1024,
        "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
        "available": true
      }
    }
    """;
    var hostState = JsonSerializer.Deserialize(hostStateJson, CoreJsonContext.Default.HostUpdateState);
    Assert(hostState is not null && hostState.Enabled && hostState.Release?.Changelog.Count == 1 && hostState.Release.Changelog[0].Name is null,
        "Expected HostUpdateState and ReleaseChangelogEntry with null/omitted Name deserialized");
    var prRow = PasswordResetRecordRow.From(new PasswordResetRecord
    {
        Id = "rec-1",
        NetworkId = "main",
        NodeId = "survival",
        PlayerName = "Steve",
        DeliveryMode = "email",
        Status = "success",
        RequireForceChange = true,
        CreatedAt = DateTimeOffset.Parse("2026-12-18T10:00:00Z")
    });
    Assert(prRow.IsSuccess && prRow.StatusLabel == "成功" && prRow.SummaryLine.Contains("邮件", StringComparison.Ordinal), $"Unexpected PasswordResetRecordRow: {prRow}");
    Console.WriteLine("[PASS] CheckContractsAndFormatters");
}

static void CheckConfigurationRecordRow()
{
    LocalizationService.Current.SetPreference("zh-CN");
    var row = new ConfigurationRecordRow(new JsonObject
    {
        ["id"] = "dc-main",
        ["type"] = "discord",
        ["enabled"] = true,
        ["account_id"] = "111222333444555666"
    }, persisted: true, key: "id", section: "connections");

    Assert(row.Title == "dc-main", "Expected row title dc-main");
    Assert(row.Subtitle.Contains("Discord 机器人", StringComparison.Ordinal), $"Unexpected subtitle: {row.Subtitle}");
    Assert(row.EditLabel == "编辑", $"Unexpected edit label: {row.EditLabel}");
    Console.WriteLine("[PASS] CheckConfigurationRecordRow");
}

static void CheckKillOnCloseJob()
{
    var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.System);
    var powershell = Path.Combine(systemRoot, "WindowsPowerShell", "v1.0", "powershell.exe");
    var exe = File.Exists(powershell) ? powershell : Path.Combine(systemRoot, "cmd.exe");
    var args = File.Exists(powershell) ? "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 30\"" : "/c \"timeout /t 30 /nobreak >nul\"";
    using var process = WindowsConsoleControl.StartHiddenConsoleProcess(exe, args, systemRoot);
    try
    {
        Assert(!process.HasExited, "Expected hidden console child process to stay alive initially");
        using var job = WindowsConsoleControl.TryCreateKillOnCloseJob(process);
        Assert(job is not null && !job.IsInvalid, "Expected Win32 Kill-On-Close Job Object creation to succeed");
        job!.Dispose();
        Assert(process.WaitForExit(5000), "Expected closing Job Object to terminate the child process");
    }
    finally
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
    }
    Console.WriteLine("[PASS] CheckKillOnCloseJob");
}

static void CheckFixedEndpointAndPortArgs()
{
    var fixedUri = CoreEndpoint.FixedLocal(18888);
    Assert(fixedUri.AbsoluteUri == "http://127.0.0.1:18888/", $"Unexpected fixed URI: {fixedUri}");
    var wsUri = CoreEndpoint.BuildWebSocketUri(fixedUri, "42");
    Assert(wsUri.AbsoluteUri == "ws://127.0.0.1:18888/api/v1/ws?after=42", $"Unexpected WS URI: {wsUri}");
    Assert(CoreEndpoint.ParsePortFromArgs(["--port", "19001"]) == 19001, "Expected --port 19001");
    Assert(CoreEndpoint.ParsePortFromArgs(["--port=19002"]) == 19002, "Expected --port=19002");
    Assert(CoreEndpoint.ParsePortFromArgs(["-p", "19003"]) == 19003, "Expected -p 19003");
    Assert(CoreEndpoint.ParsePortFromArgs(["--port", "70000"]) is null, "Expected invalid port >65535 to return null");
    Console.WriteLine("[PASS] CheckFixedEndpointAndPortArgs");
}

static async Task CheckLocalConfigStoreAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), "sbu-localcfg-checks-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new LocalConfigStore(dir);
        var initial = await store.LoadSectionsAsync();
        Assert(!initial.FileExists && initial.Revision == "new", "Expected virtual defaults before config.yaml exists");
        Assert(initial.Sections["password_reset"]!["cooldown_seconds"]?.GetValue<int>() == 60, "Expected password_reset default cooldown_seconds == 60");
        Assert(initial.Sections["password_reset"]!["smtp"]!["subject_template"] is not null && initial.Sections["password_reset"]!["smtp"]!["body_template"] is not null,
            "Expected password_reset.smtp template defaults present");

        var secret = await store.CreateSecretAsync("dc-main.token", new string('a', 32));
        Assert(secret.Reference == "file:dc-main.token", $"Unexpected secret ref: {secret.Reference}");
        Assert(File.Exists(Path.Combine(dir, "secrets", "dc-main.token")), "Expected secret written directly on disk");

        // *.smtp and smtp.* secrets allow 8+ char values (e.g. 16-char QQ SMTP auth codes), while *.token still enforces 32+.
        var smtpSecret = await store.CreateSecretAsync("password_reset.smtp", "abcdefghijklmnop");
        Assert(smtpSecret.Reference == "file:password_reset.smtp", $"Unexpected smtp secret ref: {smtpSecret.Reference}");
        var smtpPrefixSecret = await store.CreateSecretAsync("smtp.qq", "12345678");
        Assert(smtpPrefixSecret.Reference == "file:smtp.qq", $"Unexpected smtp prefix secret ref: {smtpPrefixSecret.Reference}");
        var shortTokenRejected = false;
        try { await store.CreateSecretAsync("short.token", "12345678"); }
        catch (InvalidDataException) { shortTokenRejected = true; }
        Assert(shortTokenRejected, "Expected <32 char non-dsn/smtp secret to throw InvalidDataException");

        var patch = new JsonObject
        {
            ["connections"] = new JsonArray
            {
                new JsonObject
                {
                    ["id"] = "dc-main",
                    ["type"] = "discord",
                    ["enabled"] = true,
                    ["account_id"] = "111222333444555666",
                    ["token"] = secret.Reference,
                    ["endpoint"] = "",
                    ["options"] = new JsonObject
                    {
                        ["intents"] = 37377,
                        ["shard"] = new JsonArray(0, 1)
                    }
                }
            },
            ["nodes"] = new JsonArray
            {
                new JsonObject
                {
                    ["id"] = "survival",
                    ["network_id"] = "main",
                    ["server_id"] = "survival",
                    ["token"] = "file:survival.token",
                    ["identity_mode"] = "offline",
                    ["session_authority"] = true,
                    ["login_gate"] = true,
                    ["actions"] = new JsonArray("chat.send", "tps.read")
                }
            }
        };

        var saved = await store.SaveSectionsAsync(patch, initial.Revision);
        Assert(saved.FileExists && saved.Revision != "new", "Expected config.yaml created directly on disk");
        Assert(File.Exists(Path.Combine(dir, "config.yaml")), "Expected config.yaml file on disk");

        var reloaded = await store.LoadSectionsAsync();
        var conn = reloaded.Sections["connections"]!.AsArray()[0]!.AsObject();
        Assert(conn["account_id"]?.ToString() == "111222333444555666", "Expected numeric Discord ID preserved as string");
        Assert(conn["options"]!["shard"]!.AsArray().Count == 2, "Expected nested options.shard round-tripped");

        // Second save creates backup and enforces revision conflict
        var conflict = false;
        try { await store.SaveSectionsAsync(new JsonObject { ["database"] = new JsonObject { ["driver"] = "sqlite" } }, "wrong-rev"); }
        catch (InvalidDataException) { conflict = true; }
        Assert(conflict, "Expected stale revision to throw InvalidDataException");

        await store.SaveSectionsAsync(new JsonObject { ["database"] = new JsonObject { ["driver"] = "sqlite", ["dsn"] = "" } }, reloaded.Revision);
        Assert(Directory.GetFiles(Path.Combine(dir, "backups"), "config-*.yaml").Length == 1, "Expected backup file created on save");

        var afterDb = await store.LoadSectionsAsync();
        await store.SaveSectionsAsync(new JsonObject
        {
            ["password_reset"] = new JsonObject
            {
                ["enabled"] = true,
                ["cooldown_seconds"] = 120,
                ["temporary_password_length"] = 12,
                ["delivery_mode"] = "email",
                ["execution_mode"] = "bridge",
                ["smtp"] = new JsonObject
                {
                    ["enabled"] = true,
                    ["host"] = "smtp.qq.com",
                    ["port"] = 465,
                    ["security"] = "ssl",
                    ["password"] = smtpSecret.Reference,
                    ["from_address"] = "bot@qq.com",
                    ["recipient_domain"] = "qq.com"
                }
            }
        }, afterDb.Revision);
        var reloadedPr = await store.LoadSectionsAsync();
        var prObj = reloadedPr.Sections["password_reset"]!.AsObject();
        Assert(prObj["enabled"]?.ToString() == "true" && prObj["smtp"]!["password"]?.ToString() == "file:password_reset.smtp",
            "Expected password_reset section round-tripped in config.yaml");
    }
    finally
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckLocalConfigStoreAsync");
}

static async Task CheckLoopbackTokenReloadOnUnauthorizedAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), "sbu-token-reload-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(dir, "secrets"));
    try
    {
        await File.WriteAllTextAsync(Path.Combine(dir, "config.yaml"), "config_version: 1\nhttp:\n  listen: 127.0.0.1:17880\n  admin_token: file:admin.token\n");
        const string rotatedToken = "rotated-webui-token-2026-abcdef";
        await File.WriteAllTextAsync(Path.Combine(dir, "secrets", "admin.token"), rotatedToken + "\n");

        var seenTokens = new List<string?>();
        var handler = new StubHttpMessageHandler(request =>
        {
            var token = request.Headers.Authorization?.Parameter;
            seenTokens.Add(token);
            if (token != rotatedToken)
                return new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized);
            var json = """
            {
              "component": "shitbotteam.ultra.core",
              "version": "1.0.0",
              "admin_api_version": 1,
              "bridge_protocol_version": 1,
              "instance_id": "inst-1",
              "state": "running",
              "url": "http://127.0.0.1:17880",
              "nodes": [],
              "adapters": [],
              "webui_enabled": true,
              "default_admin_token": false,
              "public_listener": false
            }
            """;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        var api = new CoreApiClient(httpClient) { LocalConfigDirectoryOverride = dir };
        api.Configure(CoreEndpoint.FixedLocal(17880), "admin123", allowLocalTokenReload: true);
        var beforeVersion = api.ConnectionVersion;

        var status = await api.GetStatusAsync();
        Assert(status.InstanceId == "inst-1" && !status.DefaultAdminToken, "Expected status after transparent token refresh");
        Assert(api.ConnectionVersion == beforeVersion, "Expected ConnectionVersion to stay unchanged on in-place token reload");
        Assert(seenTokens.SequenceEqual(["admin123", rotatedToken]), $"Unexpected request token sequence: {string.Join(", ", seenTokens)}");
    }
    finally
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckLoopbackTokenReloadOnUnauthorizedAsync");
}

static void CheckDesktopSettingsAndWhatsChanged()
{
    var settings = new DesktopSettings
    {
        CorePort = 18888,
        GlassBlurRadius = 26,
        GlassSurfaceOpacity = 0.65,
        SidebarCollapsed = true,
        LastSeenAppVersion = "1.2.3"
    };
    var json = JsonSerializer.Serialize(settings, CoreJsonContext.PrettyDefault.DesktopSettings);
    var roundTripped = JsonSerializer.Deserialize(json, CoreJsonContext.PrettyDefault.DesktopSettings);
    Assert(roundTripped is not null && roundTripped.GlassBlurRadius == 26 && roundTripped.GlassSurfaceOpacity == 0.65
        && roundTripped.SidebarCollapsed && roundTripped.LastSeenAppVersion == "1.2.3",
        "Expected DesktopSettings appearance and version fields to round-trip via CoreJsonContext");

    var legacyJson = """{"corePort":17880,"coreEndpoint":"http://127.0.0.1:17880/"}""";
    var legacy = JsonSerializer.Deserialize(legacyJson, CoreJsonContext.PrettyDefault.DesktopSettings);
    Assert(legacy is not null && Math.Abs(legacy.GlassBlurRadius - 18d) < 0.001
        && Math.Abs(legacy.GlassSurfaceOpacity - 0.78d) < 0.001 && !legacy.SidebarCollapsed
        && legacy.StartCoreOnLaunch && legacy.ShowHostTelemetry,
        $"Expected legacy DesktopSettings JSON to retain Glass, Telemetry & Sidebar defaults, got blur={legacy?.GlassBlurRadius}, opacity={legacy?.GlassSurfaceOpacity}, collapsed={legacy?.SidebarCollapsed}");

    var explicitZeroJson = """{"corePort":17880,"glassBlurRadius":0,"glassSurfaceOpacity":0.45}""";
    var explicitZero = JsonSerializer.Deserialize(explicitZeroJson, CoreJsonContext.PrettyDefault.DesktopSettings);
    Assert(explicitZero is not null && Math.Abs(explicitZero.GlassBlurRadius) < 0.001 && Math.Abs(explicitZero.GlassSurfaceOpacity - 0.45d) < 0.001,
        "Expected explicit 0 blur radius to stay 0 rather than reverting to default");

    var clamped = (new DesktopSettings
    {
        GlassBlurRadius = 999,
        GlassSurfaceOpacity = 0.1
    }).NormalizeAppearance();
    Assert(Math.Abs(clamped.GlassBlurRadius - 40d) < 0.001 && Math.Abs(clamped.GlassSurfaceOpacity - 0.45d) < 0.001,
        "Expected NormalizeAppearance to clamp out-of-range blur and opacity");

    Assert(DesktopUpdateService.CompareVersionStrings("v1.3.0", "1.0.0") > 0, "Expected v1.3.0 > 1.0.0");
    Assert(DesktopUpdateService.CompareVersionStrings("1.2.0-rc.1", "1.2.0") < 0, "Expected prerelease < stable");
    Assert(DesktopUpdateService.CompareVersionStrings("1.0.0+abc123", "v1.0.0") == 0, "Expected metadata ignored in SemVer comparison");

    var combined = DisplayFormatters.FormatCombinedChangelogNotes([
        new ReleaseChangelogEntry("v1.3.0", "Release 1.3", "https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases/tag/v1.3.0", "Added frosted glass.", DateTimeOffset.UtcNow),
        new ReleaseChangelogEntry("v1.2.0", "Release 1.2", "https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases/tag/v1.2.0", "Added password reset.", DateTimeOffset.UtcNow.AddDays(-1))
    ]);
    Assert(combined.Contains("v1.3.0", StringComparison.Ordinal) && combined.Contains("v1.2.0", StringComparison.Ordinal),
        "Expected FormatCombinedChangelogNotes to include all intermediate versions");
    Console.WriteLine("[PASS] CheckDesktopSettingsAndWhatsChanged");
}

static async Task CheckPendingWhatsChangedPersistenceAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), "sbu-whatschanged-checks-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    try
    {
        using var updates = new DesktopUpdateService
        {
            PendingWhatsChangedPathOverride = Path.Combine(dir, "whats-changed-pending.json")
        };
        var pending = new PendingWhatsChanged("1.0.0", "1.3.0", [
            new ReleaseChangelogEntry("1.3.0", "1.3.0", "https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases/tag/1.3.0", "Notes 1.3", DateTimeOffset.UtcNow),
            new ReleaseChangelogEntry("1.1.0", "1.1.0", "https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases/tag/1.1.0", "Notes 1.1", DateTimeOffset.UtcNow.AddDays(-2))
        ]);
        await updates.SavePendingWhatsChangedAsync(pending);
        var loaded = await updates.TryReadPendingWhatsChangedAsync();
        Assert(loaded is not null && loaded.PreviousVersion == "1.0.0" && loaded.TargetVersion == "1.3.0" && loaded.Entries.Count == 2,
            "Expected whats-changed-pending.json to round-trip");
        updates.ClearPendingWhatsChanged();
        Assert(await updates.TryReadPendingWhatsChangedAsync() is null, "Expected ClearPendingWhatsChanged to remove pending file");
    }
    finally
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckPendingWhatsChangedPersistenceAsync");
}

static async Task CheckSbuHeaderTokenlessLoopbackAndNewEndpointsAsync()
{
    var requests = new List<(string Method, string Path, string? SbuHeader, string? AuthHeader, string? Body)>();
    var handler = new StubHttpMessageHandler(request =>
    {
        request.Headers.TryGetValues(CoreApiClient.ClientHeaderName, out var sbuValues);
        var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
        requests.Add((
            request.Method.Method,
            request.RequestUri!.PathAndQuery,
            sbuValues?.FirstOrDefault(),
            request.Headers.Authorization?.ToString(),
            body));

        var path = request.RequestUri.AbsolutePath;
        if (path == "/api/v1/status")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"component":"shitbotteam.ultra.core","version":"1.2.0","admin_api_version":1,"bridge_protocol_version":1,"instance_id":"i1","state":"running","nodes":[],"adapters":[],"default_admin_token":true,"has_custom_admin_token":false}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/http/network-access" && request.Method == HttpMethod.Get)
        {
            var resp = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"listen":"127.0.0.1:17880","mode":"loopback","allowed_hosts":[],"allow_insecure_remote":false,"tls_configured":false,"has_custom_admin_token":false,"restart_required":false}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
            resp.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"rev-1\"");
            return resp;
        }
        if (path == "/api/v1/http/network-access" && request.Method == HttpMethod.Put)
        {
            var resp = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"listen":"0.0.0.0:17880","mode":"lan","allowed_hosts":["192.168.1.10:17880"],"allow_insecure_remote":true,"tls_configured":false,"has_custom_admin_token":true,"restart_required":true}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
            resp.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"rev-2\"");
            return resp;
        }
        if (path == "/api/v1/updates")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"enabled":true,"can_install":true,"repository":"ShitBot-Team/ShitBotUltra-CLI","current_version":"1.0.0","phase":"available"}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/updates/changelog")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"repository":"ShitBot-Team/ShitBotUltra-CLI","from_version":"1.0.0","to_version":"1.2.0","items":[{"version":"1.2.0","name":"v1.2.0","url":"https://github.com/ShitBot-Team/ShitBotUltra-CLI/releases/tag/1.2.0","notes":"Added password reset"}]}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/password-resets" && request.Method == HttpMethod.Get)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"items":[{"id":"pr-1","network_id":"main","node_id":"survival","player_name":"Steve","delivery_mode":"admin","status":"success","require_force_change":true}]}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/password-resets" && request.Method == HttpMethod.Post)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"record_id":"pr-2","network_id":"main","node_id":"survival","player_name":"Steve","execution_mode":"bridge","delivery_mode":"admin","delivered_via":["admin"],"require_force_change":true,"generated_password":"TempPass123!"}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/password-resets/test-smtp")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ok":true}""", System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/password-resets/emails" && request.Method == HttpMethod.Get)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"items":[{"network_id":"main","player_name":"Steve","email":"steve@qq.com"}]}""",
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (path == "/api/v1/password-resets/emails" && request.Method == HttpMethod.Put)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{"saved":true}""", System.Text.Encoding.UTF8, "application/json")
            };
        }
        return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
    });

    using var http = new HttpClient(handler);
    var api = new CoreApiClient(http);

    // Remote endpoint without token must still be rejected.
    var remoteRejected = false;
    try { api.Configure(new Uri("https://remote.example.com:17880/"), null); }
    catch (ArgumentException) { remoteRejected = true; }
    Assert(remoteRejected, "Expected remote endpoint with null token to throw ArgumentException");

    // Loopback tokenless auth must succeed and omit Authorization header while sending X-SBU-Client.
    var loopback = CoreEndpoint.FixedLocal(17880);
    Assert(await api.ProbeAsync(loopback), "Expected ProbeAsync to succeed");
    api.Configure(loopback, null, allowLocalTokenReload: true);
    Assert(api.IsAuthenticated, "Expected tokenless loopback session to report IsAuthenticated=true");

    var st = await api.GetStatusAsync();
    Assert(st.DefaultAdminToken && !st.HasCustomAdminToken, "Expected status flags");
    var netSnap = await api.GetNetworkAccessAsync();
    Assert(netSnap.State.Mode == "loopback" && netSnap.ETag == "\"rev-1\"", "Expected network-access GET + ETag");

    var changelog = await api.GetUpdateChangelogAsync("1.0.0", "1.2.0");
    Assert(changelog.Items.Count == 1 && changelog.Items[0].Version == "1.2.0", "Expected update changelog items");

    var resets = await api.ListPasswordResetsAsync("main", "Steve");
    Assert(resets.Items.Count == 1 && resets.Items[0].PlayerName == "Steve", "Expected password resets list");
    var outcome = await api.TriggerPasswordResetAsync(new PasswordResetTriggerRequest { NetworkId = "main", PlayerName = "Steve", DeliveryMode = "admin" });
    Assert(outcome.GeneratedPassword == "TempPass123!", "Expected trigger password reset response");
    var smtpTest = await api.TestPasswordResetSmtpAsync(new PasswordResetTestSmtpRequest { Host = "smtp.qq.com", Port = 465, Security = "ssl", FromAddress = "bot@qq.com" });
    Assert(smtpTest.Ok, "Expected test-smtp ok=true");
    var emails = await api.ListPasswordResetEmailsAsync("main");
    Assert(emails.Items.Count == 1 && emails.Items[0].Email == "steve@qq.com", "Expected recovery emails list");
    var emailSaved = await api.SetPasswordResetEmailAsync(new SetPlayerRecoveryEmailRequest("main", "Steve", "steve@qq.com"));
    Assert(emailSaved.Saved, "Expected set recovery email saved=true");

    Assert(requests.All(r => r.SbuHeader == "sbu-desktop"), "Expected X-SBU-Client: sbu-desktop on every HTTP request");
    Assert(requests.All(r => r.AuthHeader is null), "Expected no Authorization header on tokenless loopback requests");

    // Updating network access with NewToken should configure the new token for subsequent requests.
    var updatedNet = await api.UpdateNetworkAccessAsync(new NetworkAccessUpdateRequest
    {
        Mode = "lan",
        AllowedHosts = [],
        AllowInsecureRemote = true,
        NewToken = "custom-lan-token-123456"
    }, netSnap.ETag);
    Assert(updatedNet.State.Mode == "lan" && updatedNet.State.HasCustomAdminToken, "Expected network-access PUT response");
    Assert(requests[^1].Body is not null && requests[^1].Body!.Contains("\"allowed_hosts\":[]", StringComparison.Ordinal),
        $"Expected empty allowed_hosts array serialized in LAN mode, got: {requests[^1].Body}");
    var hostUpd = await api.GetHostUpdatesAsync(api.ConnectionVersion);
    Assert(hostUpd.Enabled && hostUpd.CurrentVersion == "1.0.0", "Expected typed HostUpdateState response");
    _ = await api.GetStatusAsync();
    Assert(requests[^1].AuthHeader == "Bearer custom-lan-token-123456", "Expected rotated token to be used on subsequent requests");

    api.ClearCredentials();
    Assert(!api.IsAuthenticated, "Expected ClearCredentials to clear IsAuthenticated on loopback");
    Console.WriteLine("[PASS] CheckSbuHeaderTokenlessLoopbackAndNewEndpointsAsync");
}

static async Task CheckDesktopConfigWorkflowAndUiContractsAsync()
{
    LocalizationService.Current.SetPreference("zh-CN");
    Assert(LocalizationService.Current.Text("Connection management") == "连接管理", "Expected Connection management translation");
    Assert(LocalizationService.Current.Text("Binding & security") == "绑定与安全", "Expected Binding & security translation");
    Assert(LocalizationService.Current.Text("Custom commands") == "自定义命令", "Expected Custom commands translation");
    Assert(LocalizationService.Current.Text("Synced with config.yaml") == "已同步 config.yaml", "Expected Synced with config.yaml translation");
    Assert(LocalizationService.Current.Text("Saved") == "已保存", "Expected Saved translation");
    Assert(LocalizationService.Current.Text("Edit record") == "编辑记录", "Expected Edit record translation");

    using var doc = JsonDocument.Parse("""{"id":"srv-1","network_id":"main","server_id":"survival","connected":true}""");
    var nodeRow = ConnectionRow.FromNode(doc.RootElement);
    Assert(nodeRow.RawId == "srv-1" && nodeRow.IsOnline, "Expected ConnectionRow.FromNode RawId");

    var dir = Path.Combine(Path.GetTempPath(), "sbu-vm-workflow-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new LocalConfigStore(dir);
        using var http = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        var api = new CoreApiClient(http);
        var vm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(api, store);
        await vm.EnsureLoadedAsync();
        Assert(vm.HasDocument, "Expected EnsureLoadedAsync to initialize draft");

        vm.ApplySmtpPreset("qq");
        Assert(vm.IsDirty && vm.GetSectionObject("password_reset")?["smtp"]?["host"]?.ToString() == "smtp.qq.com",
            "Expected ApplySmtpPreset(qq) to set smtp.qq.com");

        await vm.SaveDatabaseSecretAsync("database.dsn", "postgres://user:pass@127.0.0.1:5432/ultra");
        Assert(vm.GetSectionObject("database")?["dsn"]?.ToString() == "file:database.dsn" && vm.CreatedSecretValue == "",
            "Expected SaveDatabaseSecretAsync to store file:database.dsn and clear CreatedSecretValue");

        vm.DiscardDraftChanges();
        Assert(!vm.IsDirty, "Expected DiscardDraftChanges to reset dirty flag");

        vm.AddRecordTo("server_groups");
        var grpRows = vm.GetCollectionRows("server_groups");
        Assert(grpRows.Count == 1, "Expected added group row");
        Assert(vm.ToggleBoolean("server_groups", grpRows[0].Data, "whitelist_enabled"), "Expected ToggleBoolean to succeed");

        // Regression check: CommitRecordModalAsync rollback + retry with the same existingRow must not duplicate.
        await store.SaveSectionsAsync(new JsonObject { ["binding"] = new JsonObject { ["enabled"] = false } }, "new");
        var existingRow = grpRows[0];
        var editedClone = (JsonObject)existingRow.Data.DeepClone();
        editedClone["id"] = "group-1"; // keep ID
        editedClone["notes"] = "retry-notes";
        var failedOnConflict = false;
        try { await vm.CommitRecordModalAsync("server_groups", editedClone, existingRow, "", false, saveNow: true); }
        catch (InvalidDataException) { failedOnConflict = true; }
        Assert(failedOnConflict, "Expected stale revision SaveNow to fail and trigger draft rollback");
        await vm.CommitRecordModalAsync("server_groups", editedClone, existingRow, "", false, saveNow: false);
        var rowsAfterRetry = vm.GetCollectionRows("server_groups");
        Assert(rowsAfterRetry.Count == 1
            && rowsAfterRetry[0].Data["notes"]?.ToString() == "retry-notes"
            && vm.LastCommittedRecordKey == "group-1",
            "Expected CommitRecordModalAsync retry after rollback to update in place without duplicating");

        var staleSettingsVm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(api, store);
        await staleSettingsVm.EnsureLoadedAsync();
        staleSettingsVm.AddRecordTo("server_groups");
        var rowToEdit = staleSettingsVm.GetCollectionRows("server_groups")[0];
        var renameClone = (JsonObject)rowToEdit.Data.DeepClone();
        renameClone["id"] = "renamed-group";
        await staleSettingsVm.CommitRecordModalAsync("server_groups", renameClone, rowToEdit, "", false, saveNow: false);
        var afterRename = staleSettingsVm.GetCollectionRows("server_groups");
        Assert(afterRename.Count == 1 && afterRename[0].Data["id"]?.ToString() == "renamed-group" && staleSettingsVm.LastCommittedRecordKey == "renamed-group",
            "Expected CommitRecordModalAsync rename to replace row cleanly without duplicating");
    }
    finally
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckDesktopConfigWorkflowAndUiContractsAsync");
}

static async Task CheckLiveHttpSectionsAndInstantCrudAsync()
{
    var dir = Path.Combine(Path.GetTempPath(), "sbu-livehttp-checks-" + Guid.NewGuid().ToString("N"));
    try
    {
        var serverRev = 1;
        var serverConfig = new JsonObject
        {
            ["connections"] = new JsonArray(),
            ["server_groups"] = new JsonArray(),
            ["nodes"] = new JsonArray(),
            ["routes"] = new JsonArray(),
            ["commands"] = new JsonArray(),
            ["tasks"] = new JsonArray(),
            ["database"] = new JsonObject { ["driver"] = "sqlite", ["dsn"] = "" },
            ["binding"] = new JsonObject { ["enabled"] = true, ["code_ttl_seconds"] = 300, ["max_attempts"] = 5, ["attempt_window_seconds"] = 600, ["max_players_per_identity"] = 3, ["kick_on_unbind"] = true },
            ["rendering"] = new JsonObject(),
            ["password_reset"] = new JsonObject()
        };
        var patchFailure = System.Net.HttpStatusCode.OK;
        var patchIfMatches = new List<string?>();
        var secretCalls = new List<(string Name, bool HasValue, bool HasGenerate)>();
        var existingSecrets = new HashSet<string>(StringComparer.Ordinal) { "node-1.token" };

        HttpResponseMessage JsonResponse(System.Net.HttpStatusCode code, string json, string? etag = null)
        {
            var resp = new HttpResponseMessage(code)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrEmpty(etag))
                resp.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue($"\"{etag}\"");
            return resp;
        }

        var handler = new StubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            request.Headers.TryGetValues(CoreApiClient.ClientHeaderName, out var sbu);
            Assert(sbu?.FirstOrDefault() == "sbu-desktop", "Expected X-SBU-Client header on live config request");

            if (path == "/api/v1/config/sections" && request.Method == HttpMethod.Get)
            {
                var rev = $"rev-{serverRev}";
                var body = new JsonObject
                {
                    ["revision"] = rev,
                    ["config"] = serverConfig.DeepClone(),
                    ["restart_required"] = false
                }.ToJsonString();
                return JsonResponse(System.Net.HttpStatusCode.OK, body, rev);
            }
            if (path == "/api/v1/config/sections" && request.Method == HttpMethod.Patch)
            {
                var ifMatch = request.Headers.IfMatch.FirstOrDefault()?.Tag;
                patchIfMatches.Add(ifMatch);
                if (patchFailure != System.Net.HttpStatusCode.OK)
                    return JsonResponse(patchFailure, """{"error":{"code":"REVISION_CONFLICT","message":"conflict"}}""");
                Assert(ifMatch == $"\"rev-{serverRev}\"", $"Expected quoted If-Match \"rev-{serverRev}\", got {ifMatch}");
                var patchBody = JsonNode.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();
                var restartReq = false;
                foreach (var prop in patchBody)
                {
                    serverConfig[prop.Key] = prop.Value?.DeepClone();
                    if (prop.Key == "database") restartReq = true;
                }
                serverRev++;
                var rev = $"rev-{serverRev}";
                var body = new JsonObject
                {
                    ["revision"] = rev,
                    ["config"] = serverConfig.DeepClone(),
                    ["restart_required"] = restartReq
                }.ToJsonString();
                return JsonResponse(System.Net.HttpStatusCode.OK, body, rev);
            }
            if (path == "/api/v1/secrets" && request.Method == HttpMethod.Post)
            {
                var rawBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;
                var name = root.GetProperty("name").GetString()!;
                var hasValue = root.TryGetProperty("value", out _);
                var hasGenerate = root.TryGetProperty("generate", out _);
                Assert(!hasGenerate, "POST /api/v1/secrets must not include unknown 'generate' field");
                secretCalls.Add((name, hasValue, hasGenerate));
                if (existingSecrets.Contains(name))
                    return JsonResponse(System.Net.HttpStatusCode.Conflict, """{"error":{"code":"REVISION_CONFLICT","message":"exists"}}""");
                existingSecrets.Add(name);
                var val = hasValue ? root.GetProperty("value").GetString()! : new string('x', 48);
                return JsonResponse(System.Net.HttpStatusCode.Created, new JsonObject
                {
                    ["reference"] = "file:" + name,
                    ["value"] = val
                }.ToJsonString());
            }
            if (path == "/api/v1/groups" && request.Method == HttpMethod.Get)
            {
                var items = new JsonArray();
                foreach (var g in serverConfig["server_groups"]!.AsArray().OfType<JsonObject>())
                {
                    items.Add(new JsonObject
                    {
                        ["id"] = g["id"]?.ToString() ?? "",
                        ["name"] = g["name"]?.ToString() ?? "",
                        ["identity_mode"] = g["identity_mode"]?.ToString() ?? "offline",
                        ["whitelist_enabled"] = g["whitelist_enabled"]?.DeepClone() ?? true,
                        ["binding"] = new JsonObject { ["enabled"] = true, ["code_ttl_seconds"] = 300, ["max_attempts"] = 5, ["attempt_window_seconds"] = 600, ["max_players_per_identity"] = 3, ["kick_on_unbind"] = true },
                        ["counts"] = new JsonObject(),
                        ["nodes"] = new JsonArray(),
                        ["routes"] = new JsonArray(),
                        ["commands"] = new JsonArray(),
                        ["blacklist_count"] = 0
                    });
                }
                return JsonResponse(System.Net.HttpStatusCode.OK, new JsonObject { ["items"] = items }.ToJsonString());
            }
            if (path.StartsWith("/api/v1/groups/", StringComparison.Ordinal) &&
                (path.EndsWith("/blacklist", StringComparison.Ordinal) || path.EndsWith("/commands/diagnose", StringComparison.Ordinal)))
            {
                return JsonResponse(System.Net.HttpStatusCode.OK, """{"items":[]}""");
            }
            if (path == "/api/v1/conversations")
            {
                return JsonResponse(System.Net.HttpStatusCode.OK, """{"items":[]}""");
            }
            return JsonResponse(System.Net.HttpStatusCode.NotFound, "{}");
        });

        using var http = new HttpClient(handler);
        var api = new CoreApiClient(http);
        var localStore = new LocalConfigStore(dir);
        var vm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(api, localStore);
        var groupsVm = new shitbotteam.ultra.desktop.ViewModels.GroupsViewModel(api);

        // Start offline -> EnsureLoadedAsync uses LocalConfigStore.
        await vm.EnsureLoadedAsync();
        Assert(vm.HasDocument && !vm.IsLiveHttpMode && !vm.RestartRequired, "Expected offline LocalConfigStore load first");

        // Authenticate -> EnsureLoadedAsync switches automatically to live HTTP mode.
        api.Configure(CoreEndpoint.FixedLocal(17880), null, allowLocalTokenReload: true);
        await vm.EnsureLoadedAsync();
        Assert(vm.IsLiveHttpMode && !vm.RestartRequired && !vm.IsDirty, "Expected EnsureLoadedAsync to reload from live HTTP API once authenticated");

        var saveEvents = 0;
        vm.ConfigurationSaved += () => saveEvents++;

        // 1. Create group-1 via CommitRecordModalAsync (default saveNow=true) -> immediate PATCH + GroupsViewModel sees group-1.
        var groupDraft = vm.CreateModalDraft("server_groups");
        groupDraft["id"] = "group-1";
        groupDraft["name"] = "Survival";
        groupDraft["whitelist_enabled"] = true;
        await vm.CommitRecordModalAsync("server_groups", groupDraft, null, "", generateRandom: false);
        Assert(vm.IsLiveHttpMode && !vm.RestartRequired && !vm.IsDirty, "Expected immediate live PATCH with no restart required");
        Assert(saveEvents == 1 && vm.LastCommittedRecordKey == "group-1", "Expected ConfigurationSaved event and LastCommittedRecordKey=group-1");
        Assert(patchIfMatches.Last() == "\"rev-1\"", $"Expected quoted If-Match rev-1, got {patchIfMatches.Last()}");

        await groupsVm.RefreshAsync("group-1");
        Assert(groupsVm.Groups.Count == 1 && groupsVm.Groups[0].Id == "group-1" && groupsVm.SelectedGroup?.Id == "group-1",
            "Expected GroupsViewModel.RefreshAsync to see newly created live group-1");

        // 2. Secret creation omits value on auto-generate, omits unknown generate field, and retries on 409 collision.
        var nodeDraft = new JsonObject { ["id"] = "node-1" };
        var genVal = await vm.ResolveInlineSecretAsync("nodes", nodeDraft, "", generateRandom: true);
        Assert(!string.IsNullOrEmpty(genVal) && secretCalls.Count == 2, $"Expected 409 collision retry (2 calls), got {secretCalls.Count}");
        Assert(secretCalls[0].Name == "node-1.token" && !secretCalls[0].HasValue && !secretCalls[0].HasGenerate,
            "Expected first secret call to omit value and generate fields");
        Assert(secretCalls[1].Name.StartsWith("node-1-", StringComparison.Ordinal) && secretCalls[1].Name.EndsWith(".token", StringComparison.Ordinal),
            $"Expected collision-renamed secret name, got {secretCalls[1].Name}");
        Assert(nodeDraft["token"]?.ToString() == "file:" + secretCalls[1].Name, "Expected renamed secret reference assigned to node token");

        // 3. ToggleBooleanAndSaveAsync commits immediately & rolls back cleanly on HTTP 409.
        var grpRow = vm.GetCollectionRows("server_groups")[0];
        Assert(await vm.ToggleBooleanAndSaveAsync("server_groups", grpRow.Data, "whitelist_enabled"), "Expected live ToggleBooleanAndSaveAsync to succeed");
        Assert(!vm.IsDirty && vm.GetCollectionRows("server_groups")[0].Data["whitelist_enabled"]?.GetValue<bool>() == false,
            "Expected whitelist_enabled toggled to false and saved live");

        patchFailure = System.Net.HttpStatusCode.Conflict;
        grpRow = vm.GetCollectionRows("server_groups")[0];
        Assert(!await vm.ToggleBooleanAndSaveAsync("server_groups", grpRow.Data, "whitelist_enabled"), "Expected ToggleBooleanAndSaveAsync to return false on 409");
        Assert(!vm.IsDirty && vm.IsErrorStatus && vm.GetCollectionRows("server_groups")[0].Data["whitelist_enabled"]?.GetValue<bool>() == false,
            "Expected failed ToggleBooleanAndSaveAsync to roll back cleanly");

        // 4. RemoveRecordAndSaveAsync rolls back cleanly on HTTP 400 and succeeds when Core accepts.
        patchFailure = System.Net.HttpStatusCode.BadRequest;
        grpRow = vm.GetCollectionRows("server_groups")[0];
        await vm.RemoveRecordAndSaveAsync("server_groups", grpRow);
        Assert(!vm.IsDirty && vm.IsErrorStatus && vm.GetCollectionRows("server_groups").Count == 1,
            "Expected failed RemoveRecordAndSaveAsync to roll back cleanly without ghost delete");

        patchFailure = System.Net.HttpStatusCode.OK;
        grpRow = vm.GetCollectionRows("server_groups")[0];
        await vm.RemoveRecordAndSaveAsync("server_groups", grpRow);
        Assert(!vm.IsDirty && !vm.IsErrorStatus && vm.GetCollectionRows("server_groups").Count == 0 && saveEvents == 3,
            "Expected RemoveRecordAndSaveAsync to PATCH Core immediately and fire ConfigurationSaved");
        Assert(vm.LastCommittedRecordKey == "", "Expected LastCommittedRecordKey cleared when removed record matched");

        // 5. Throwing ConfigurationSaved subscriber must not roll back committed _draft.
        Action throwingSubscriber = () => throw new InvalidOperationException("subscriber boom");
        vm.ConfigurationSaved += throwingSubscriber;
        try
        {
            var g2 = vm.CreateModalDraft("server_groups");
            g2["id"] = "group-2";
            await vm.CommitRecordModalAsync("server_groups", g2, null, "", generateRandom: false);
            Assert(!vm.IsDirty && vm.GetCollectionRows("server_groups").Count == 1
                && vm.GetCollectionRows("server_groups")[0].Data["id"]?.ToString() == "group-2",
                "Expected committed draft kept even if ConfigurationSaved subscriber throws");
            Assert(vm.IsErrorStatus && vm.StatusMessage == "subscriber boom", "Expected subscriber error surfaced via IsErrorStatus");
        }
        finally
        {
            vm.ConfigurationSaved -= throwingSubscriber;
        }
        Assert(vm.ConsumeLastCommittedRecordKey() == "group-2" && vm.LastCommittedRecordKey == "",
            "Expected ConsumeLastCommittedRecordKey to return and clear key");

        // 6. IsErrorStatus set on ApplyAdvancedDraft / SetSectionField validation errors.
        vm.SectionsText = "{invalid json";
        vm.ApplyAdvancedDraft();
        Assert(vm.IsErrorStatus, "Expected ApplyAdvancedDraft failure to set IsErrorStatus=true");
        vm.DiscardAdvancedDraft();
        var g2Row = vm.GetCollectionRows("server_groups")[0];
        var badIntField = new ConfigurationField("binding.max_attempts", "Maximum attempts", ConfigurationFieldKind.Integer);
        vm.SetSectionField("server_groups", g2Row.Data, badIntField, "not-an-int");
        Assert(vm.IsErrorStatus, "Expected SetSectionField failure to set IsErrorStatus=true");

        // 7. Offline -> live save rejects mismatched revision and succeeds when revisions match.
        var syncDir = Path.Combine(Path.GetTempPath(), "sbu-sync-checks-" + Guid.NewGuid().ToString("N"));
        try
        {
            var offlineStore = new LocalConfigStore(syncDir);
            var seeded = await offlineStore.SaveSectionsAsync(new JsonObject { ["binding"] = new JsonObject { ["enabled"] = true } }, "new");
            var offlineApi = new CoreApiClient(http);
            var offlineVm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(offlineApi, offlineStore);
            await offlineVm.EnsureLoadedAsync();
            Assert(!offlineVm.IsLiveHttpMode, "Expected offline load before auth");
            offlineVm.AddRecordTo("server_groups");
            offlineApi.Configure(CoreEndpoint.FixedLocal(17880), null, allowLocalTokenReload: true);

            // Mismatch: Core has rev-5, offline has SHA-256 revision -> conflict, no PATCH, restart callback skipped.
            var patchesBefore = patchIfMatches.Count;
            var restarted = false;
            await offlineVm.SaveAndRestartCoreAsync(() => { restarted = true; return Task.CompletedTask; });
            Assert(offlineVm.IsErrorStatus && offlineVm.IsDirty && !restarted && patchIfMatches.Count == patchesBefore,
                "Expected offline->live mismatched revision to fail without PATCH or restart");
            Assert(offlineVm.StatusMessage.Contains("changed while offline", StringComparison.Ordinal),
                $"Expected conflict message, got: {offlineVm.StatusMessage}");

            // Match: Core returns the exact offline revision -> seamless live PATCH succeeds.
            var matchingHandler = new StubHttpMessageHandler(req =>
            {
                if (req.RequestUri!.AbsolutePath == "/api/v1/config/sections" && req.Method == HttpMethod.Get)
                    return JsonResponse(System.Net.HttpStatusCode.OK, new JsonObject { ["revision"] = seeded.Revision, ["config"] = seeded.Sections.DeepClone(), ["restart_required"] = false }.ToJsonString(), seeded.Revision);
                if (req.RequestUri.AbsolutePath == "/api/v1/config/sections" && req.Method == HttpMethod.Patch)
                {
                    Assert(req.Headers.IfMatch.FirstOrDefault()?.Tag == $"\"{seeded.Revision}\"", "Expected matching quoted If-Match");
                    var patched = seeded.Sections.DeepClone().AsObject();
                    var bodyObj = JsonNode.Parse(req.Content!.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();
                    foreach (var p in bodyObj) patched[p.Key] = p.Value?.DeepClone();
                    return JsonResponse(System.Net.HttpStatusCode.OK, new JsonObject { ["revision"] = "live-after-sync", ["config"] = patched, ["restart_required"] = false }.ToJsonString(), "live-after-sync");
                }
                if (req.RequestUri.AbsolutePath == "/api/v1/rendering/browser/probe" && req.Method == HttpMethod.Post)
                    return JsonResponse(System.Net.HttpStatusCode.OK, """{"resolved_path":"C:\\chrome.exe","product":"HeadlessChrome/134.0.0.0"}""");
                if (req.RequestUri.AbsolutePath == "/api/v1/rendering/browser/apply" && req.Method == HttpMethod.Post)
                {
                    Assert(req.Headers.IfMatch.FirstOrDefault()?.Tag == $"\"{seeded.Revision}\"", "Expected ProbeAndApplyBrowserAsync to use live HTTP revision");
                    return JsonResponse(System.Net.HttpStatusCode.OK, """{"ok":true}""");
                }
                if (req.RequestUri.AbsolutePath == "/api/v1/rendering/browser" && req.Method == HttpMethod.Get)
                    return JsonResponse(System.Net.HttpStatusCode.OK, """{"platform":"win64","supported":true,"runtime_enabled":true,"runtime_browser_path":"C:\\chrome.exe","runtime_browser_version":"HeadlessChrome/134.0.0.0","managed":{"installed":false},"task":{"phase":"idle"}}""");
                return JsonResponse(System.Net.HttpStatusCode.NotFound, "{}");
            });
            using var matchHttp = new HttpClient(matchingHandler);
            var matchApi = new CoreApiClient(matchHttp);
            var matchVm = new shitbotteam.ultra.desktop.ViewModels.SectionsViewModel(matchApi, offlineStore);
            await matchVm.EnsureLoadedAsync();
            matchVm.AddRecordTo("server_groups");
            matchApi.Configure(CoreEndpoint.FixedLocal(17880), null, allowLocalTokenReload: true);
            Assert(await matchVm.SaveAsync() && matchVm.IsLiveHttpMode && !matchVm.IsDirty,
                "Expected offline->live save with matching revision to succeed");

            // 8. ProbeAndApplyBrowserAsync uses live HTTP revision (no LocalConfigStore) and TemplatesViewModel handles rendering.browser event.
            var eventStream = new CoreEventStreamService(matchApi);
            var templatesVm = new shitbotteam.ultra.desktop.ViewModels.TemplatesViewModel(matchApi, eventStream);
            templatesVm.BrowserPathInput = @"C:\chrome.exe";
            await templatesVm.ProbeAndApplyBrowserAsync();
            Assert(templatesVm.StatusMessage == "Browser probed and enabled immediately for image rendering.",
                $"Expected ProbeAndApplyBrowserAsync success via live HTTP revision, got: {templatesVm.BrowserTaskText} / {templatesVm.StatusMessage}");
        }
        finally
        {
            if (Directory.Exists(syncDir)) Directory.Delete(syncDir, true);
        }
    }
    finally
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
    Console.WriteLine("[PASS] CheckLiveHttpSectionsAndInstantCrudAsync");
}

CheckLocalization();
await CheckCredentialReaderAsync();
CheckContractsAndFormatters();
CheckConfigurationRecordRow();
CheckKillOnCloseJob();
CheckFixedEndpointAndPortArgs();
await CheckLocalConfigStoreAsync();
await CheckLoopbackTokenReloadOnUnauthorizedAsync();
CheckDesktopSettingsAndWhatsChanged();
await CheckPendingWhatsChangedPersistenceAsync();
await CheckSbuHeaderTokenlessLoopbackAndNewEndpointsAsync();
await CheckDesktopConfigWorkflowAndUiContractsAsync();
static async Task CheckLiveTelemetryStreamAsync()
{
    const string telemetryJson = """
    {
      "host_metrics": {
        "uptime_seconds": 125,
        "os": "windows",
        "arch": "amd64",
        "num_cpu": 8,
        "cpu_percent": 14.5,
        "memory_rss_bytes": 67108864,
        "heap_alloc_bytes": 12582912,
        "sys_bytes": 41943040,
        "goroutines": 42,
        "database_driver": "sqlite"
      },
      "nodes": [
        {
          "id": "survival",
          "network_id": "main",
          "server_id": "survival",
          "connected": true,
          "platform": "paper",
          "since": "2026-12-19T08:00:00Z",
          "capabilities": ["chat.send"],
          "telemetry": {
            "online_players": 4,
            "max_players": 40,
            "tps": 19.9,
            "mspt": 8.4,
            "used_memory_bytes": 1073741824,
            "max_memory_bytes": 2147483648,
            "cpu_percent": 22.1
          }
        }
      ],
      "adapters": [
        { "id": "bot-1", "type": "onebot.v11", "state": "connected" }
      ]
    }
    """;

    var parsed = JsonSerializer.Deserialize(telemetryJson, CoreJsonContext.Default.CoreTelemetryPayload);
    Assert(parsed?.HostMetrics?.UptimeSeconds == 125 && parsed.HostMetrics.Goroutines == 42, "Expected CoreTelemetryPayload HostMetrics parsed");
    Assert(parsed?.Nodes?.Count == 1 && parsed.Nodes[0].Telemetry?.OnlinePlayers == 4, "Expected CoreTelemetryPayload Nodes parsed");
    Assert(parsed?.Adapters?.Count == 1 && ConnectionRow.FromAdapter(parsed.Adapters[0]).IsOnline, "Expected CoreTelemetryPayload Adapters parsed");
    var nodeConnRow = ConnectionRow.FromNodeStatus(parsed!.Nodes![0]);
    Assert(nodeConnRow.RawId == "survival" && nodeConnRow.IsOnline, "Expected ConnectionRow.FromNodeStatus online row");

    // End-to-end CoreEventStreamService test: WS returns 404 -> falls back to SSE stream emitting telemetry + config.saved.
    var compactTelemetry = telemetryJson.Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
    using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    using var serverCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var serverTask = Task.Run(async () =>
    {
        for (var i = 0; i < 4 && !serverCts.IsCancellationRequested; i++)
        {
            using var client = await listener.AcceptTcpClientAsync(serverCts.Token);
            using var stream = client.GetStream();
            var buf = new byte[4096];
            var n = await stream.ReadAsync(buf, serverCts.Token);
            var reqText = System.Text.Encoding.ASCII.GetString(buf, 0, n);
            if (reqText.Contains("/api/v1/ws", StringComparison.Ordinal))
            {
                var resp404 = "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(resp404), serverCts.Token);
            }
            else if (reqText.Contains("/api/v1/events", StringComparison.Ordinal))
            {
                var body = $"id: 0\nevent: telemetry\ndata: {compactTelemetry}\n\nid: 1\nevent: config.saved\ndata: {{\"restart_required\":false}}\n\n";
                var resp200 = $"HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n{body}";
                await stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(resp200), serverCts.Token);
                await stream.FlushAsync(serverCts.Token);
                break;
            }
        }
    });

    using var http = new HttpClient();
    var api = new CoreApiClient(http);
    api.Configure(CoreEndpoint.FixedLocal(port), null, allowLocalTokenReload: false);
    await using var eventStream = new CoreEventStreamService(api);
    var telemetryPayloads = new List<string>();
    var receivedEvents = new List<CoreEvent>();
    var gotConfigSaved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    eventStream.TelemetryReceived += data =>
    {
        telemetryPayloads.Add(data);
        throw new InvalidOperationException("telemetry subscriber error must not kill stream");
    };
    eventStream.EventReceived += ev =>
    {
        receivedEvents.Add(ev);
        if (ev.Type == "config.saved") gotConfigSaved.TrySetResult();
    };

    await eventStream.StartAsync();
    await gotConfigSaved.Task.WaitAsync(TimeSpan.FromSeconds(5));
    await eventStream.StopAsync();
    serverCts.Cancel();
    try { await serverTask; } catch (OperationCanceledException) { }

    Assert(telemetryPayloads.Count == 1, $"Expected 1 TelemetryReceived callback, got {telemetryPayloads.Count}");
    Assert(receivedEvents.Count == 1 && receivedEvents[0].Type == "config.saved",
        $"Expected only config.saved in EventReceived, got: {string.Join(", ", receivedEvents.Select(e => e.Type))}");
    var snapshot = eventStream.Snapshot();
    Assert(snapshot.Count == 1 && snapshot[0].Type == "config.saved",
        $"Expected telemetry excluded from EventStream Snapshot history, got: {string.Join(", ", snapshot.Select(e => e.Type))}");

    var prevHost = new CoreHostMetrics { CpuPercent = 12.5, MemoryRssBytes = 100 };
    var mergedKeepCpu = shitbotteam.ultra.desktop.ViewModels.MainViewModel.MergeHostMetrics(
        prevHost, new CoreHostMetrics { CpuPercent = null, MemoryRssBytes = 200 });
    Assert(mergedKeepCpu?.CpuPercent == 12.5 && mergedKeepCpu.MemoryRssBytes == 200,
        "Expected MergeHostMetrics to preserve previous non-null CpuPercent when next.CpuPercent is null");
    var mergedUpdateCpu = shitbotteam.ultra.desktop.ViewModels.MainViewModel.MergeHostMetrics(
        prevHost, new CoreHostMetrics { CpuPercent = 31.2, MemoryRssBytes = 250 });
    Assert(mergedUpdateCpu?.CpuPercent == 31.2 && mergedUpdateCpu.MemoryRssBytes == 250,
        "Expected MergeHostMetrics to apply non-null next.CpuPercent");

    Console.WriteLine("[PASS] CheckLiveTelemetryStreamAsync");
}

static async Task CheckQuickStartAndQQBindAsync()
{
    var legacyJson = """{"corePort":17880}""";
    var legacy = JsonSerializer.Deserialize(legacyJson, CoreJsonContext.Default.DesktopSettings);
    Assert(legacy is not null && !legacy.QuickStartDismissed, "Expected legacy DesktopSettings to default QuickStartDismissed=false");

    var taskSample = new QQOfficialBindTask
    {
        Id = "0123456789abcdef0123456789abcdef",
        QrCodeUrl = "https://q.qq.com/qqbot/openclaw/connect.html?task_id=abc&_wv=2",
        IntervalSeconds = 2,
        ExpiresAt = DateTimeOffset.Parse("2026-12-26T12:00:00Z")
    };
    var taskRoundTrip = JsonSerializer.Deserialize(
        JsonSerializer.Serialize(taskSample, CoreJsonContext.Default.QQOfficialBindTask),
        CoreJsonContext.Default.QQOfficialBindTask);
    Assert(taskRoundTrip?.Id == taskSample.Id && taskRoundTrip.QrCodeUrl == taskSample.QrCodeUrl,
        "Expected QQOfficialBindTask CoreJsonContext round-trip");

    var pollSample = new QQOfficialBindPollResult
    {
        Status = "created",
        AppId = "102030",
        SecretReference = "file:qq-official-102030.secret"
    };
    var pollRoundTrip = JsonSerializer.Deserialize(
        JsonSerializer.Serialize(pollSample, CoreJsonContext.Default.QQOfficialBindPollResult),
        CoreJsonContext.Default.QQOfficialBindPollResult);
    Assert(pollRoundTrip?.Status == "created" && pollRoundTrip.SecretReference == pollSample.SecretReference,
        "Expected QQOfficialBindPollResult CoreJsonContext round-trip");

    var fakePng = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
    var seenMethods = new List<string>();
    using var http = new HttpClient(new StubHttpMessageHandler(req =>
    {
        seenMethods.Add($"{req.Method} {req.RequestUri!.AbsolutePath}");
        Assert(req.Headers.TryGetValues(CoreApiClient.ClientHeaderName, out var vals) && vals.Single() == CoreApiClient.ClientHeaderValue,
            "Expected X-SBU-Client header on QQ bind request");
        if (req.Method == HttpMethod.Post && req.RequestUri.AbsolutePath == "/api/v1/qq-official/bind-tasks")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.Created)
            {
                Content = new StringContent(JsonSerializer.Serialize(taskSample, CoreJsonContext.Default.QQOfficialBindTask), System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (req.Method == HttpMethod.Post && req.RequestUri.AbsolutePath == $"/api/v1/qq-official/bind-tasks/{taskSample.Id}/poll")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(pollSample, CoreJsonContext.Default.QQOfficialBindPollResult), System.Text.Encoding.UTF8, "application/json")
            };
        }
        if (req.Method == HttpMethod.Get && req.RequestUri.AbsolutePath == $"/api/v1/qq-official/bind-tasks/{taskSample.Id}/qr.png")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(fakePng) { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png") } }
            };
        }
        if (req.Method == HttpMethod.Delete && req.RequestUri.AbsolutePath == $"/api/v1/qq-official/bind-tasks/{taskSample.Id}")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.NoContent);
        }
        return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
    }));
    var client = new CoreApiClient(http);
    client.Configure(CoreEndpoint.FixedLocal(17880), null, allowLocalTokenReload: false);

    var created = await client.CreateQQOfficialBindTaskAsync();
    Assert(created.Id == taskSample.Id, "Expected created bind task id");
    var qrBytes = await client.GetQQOfficialBindQrPngAsync(created.Id);
    Assert(qrBytes.SequenceEqual(fakePng), "Expected PNG bytes from GetQQOfficialBindQrPngAsync");
    var polled = await client.PollQQOfficialBindTaskAsync(created.Id);
    Assert(polled.Status == "created" && polled.AppId == "102030", "Expected created poll result");
    await client.DeleteQQOfficialBindTaskAsync(created.Id);
    Assert(seenMethods.Count == 4, $"Expected 4 bind HTTP calls, got {seenMethods.Count}");

    var i18n = LocalizationService.Current;
    i18n.SetPreference("zh-CN");
    Assert(i18n.Text("Quick Start") == "快速开始", "Expected Quick Start zh-CN translation");
    Assert(i18n.Text("One-click QR Setup") == "扫码一键创建", "Expected One-click QR Setup zh-CN translation");
    Assert(i18n.Text("Bridge Token (shown once)") == "桥接 Token（仅展示这一次）", "Expected Bridge Token zh-CN translation");

    Console.WriteLine("[PASS] CheckQuickStartAndQQBindAsync");
}

static void CheckNodeCompatibilityAndEvents()
{
    const string json = """
        {
          "id": "survival",
          "network_id": "main",
          "server_id": "survival",
          "connected": false,
          "platform": "paper",
          "protocol_version": 1,
          "mc_api_version": "0.1.0",
          "adapter_version": "0.1.0",
          "minecraft_version": "1.21.4",
          "features": ["compat.v1"],
          "last_error_code": "INCOMPATIBLE_VERSION",
          "last_error_message": "MC API version is too old",
          "compatibility": {
            "status": "incompatible",
            "core_version": "1.0.0",
            "core_protocol_version": 2,
            "min_protocol_version": 2,
            "max_protocol_version": 2,
            "client_protocol_version": 1,
            "client_mc_api_version": "0.1.0",
            "min_mc_api_version": "0.2.0",
            "latest_mc_api_version": "0.2.0",
            "update_required": true,
            "update_available": true,
            "message": "Please update MC API to 0.2.0",
            "update_url": "https://github.com/ShitBot-Team/ShitBotUltra-MC-API/releases"
          }
        }
        """;

    var node = JsonSerializer.Deserialize(json, CoreJsonContext.Default.NodeStatusInfo);
    Assert(node is not null, "Expected NodeStatusInfo deserialization");
    Assert(node!.Compatibility?.Status == "incompatible", "Expected incompatible status");
    Assert(node.Compatibility!.UpdateRequired, "Expected update_required=true");
    Assert(node.McApiVersion == "0.1.0", "Expected mc_api_version=0.1.0");
    Assert(node.LastErrorCode == "INCOMPATIBLE_VERSION", "Expected last_error_code");

    LocalizationService.Current.SetPreference("zh-CN");
    Assert(DisplayFormatters.CompatibilityLabel("latest") == "最新", "Expected latest zh label");
    Assert(DisplayFormatters.CompatibilityLabel("incompatible") == "不适配 · 需更新", "Expected incompatible zh label");
    var row = ConnectionRow.FromNodeStatus(node);
    Assert(row.HasCompatibility && row.ShowWarning && row.HasError, "Expected warning & error flags on incompatible node");
    Assert(row.VersionSummary.Contains("MC API 0.1.0", StringComparison.Ordinal) && row.VersionSummary.Contains("MC 1.21.4", StringComparison.Ordinal),
        $"Unexpected VersionSummary: {row.VersionSummary}");

    using var doc = JsonDocument.Parse(json);
    var rowFromJson = ConnectionRow.FromNode(doc.RootElement);
    Assert(rowFromJson.CompatibilityStatus == "incompatible" && rowFromJson.ShowWarning, "Expected FromNode compat parity");

    Assert(DisplayFormatters.EventTitle("node.incompatible") == "游戏节点版本不兼容", "Expected node.incompatible title");
    Assert(DisplayFormatters.EventTitle("node.outdated") == "游戏节点版本可更新", "Expected node.outdated title");
    Assert(DisplayFormatters.EventLevel("node.incompatible", "{}") == "ERROR", "Expected node.incompatible level ERROR");
    Assert(DisplayFormatters.EventLevel("node.outdated", "{}") == "WARN", "Expected node.outdated level WARN");
    var summary = DisplayFormatters.FormatEventSummary("node.incompatible", """{"node_id":"surv","mc_api_version":"0.1.0","protocol_version":1,"compatibility":{"message":"update now"}}""");
    Assert(summary.Contains("surv", StringComparison.Ordinal) && summary.Contains("update now", StringComparison.Ordinal), $"Unexpected compat event summary: {summary}");

    LocalizationService.Current.SetPreference("en-US");
    Assert(DisplayFormatters.CompatibilityLabel("outdated") == "Update available", "Expected outdated en label");

    Console.WriteLine("[PASS] CheckNodeCompatibilityAndEvents");
}

await CheckLiveHttpSectionsAndInstantCrudAsync();
await CheckLiveTelemetryStreamAsync();
await CheckQuickStartAndQQBindAsync();
CheckNodeCompatibilityAndEvents();
Assert(DisplayFormatters.EventTitle("admin_token.changed") == "Admin token updated" || DisplayFormatters.EventTitle("admin_token.changed") == "管理员口令已更新", "Expected admin_token.changed localization");
LocalizationService.Current.SetPreference("zh-CN");
Assert(DisplayFormatters.EventTitle("admin_token.changed") == "管理员口令已更新", "Expected admin_token.changed localization");
Console.WriteLine("ALL_DESKTOP_CHECKS_PASSED");

sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(responder(request));
}
