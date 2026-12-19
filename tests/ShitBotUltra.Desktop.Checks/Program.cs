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
    Assert(prFields.Any(f => f.Path == "smtp.subject_template") && prFields.Any(f => f.Path == "smtp.body_template"),
        "Expected smtp.subject_template and smtp.body_template fields in password_reset schema");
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
                ["execution_mode"] = "auto",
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
Assert(DisplayFormatters.EventTitle("admin_token.changed") == "管理员口令已更新", "Expected admin_token.changed localization");
Console.WriteLine("ALL_DESKTOP_CHECKS_PASSED");

sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(responder(request));
}
