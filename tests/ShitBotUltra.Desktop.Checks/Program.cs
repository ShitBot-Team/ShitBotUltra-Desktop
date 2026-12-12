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

    i18n.SetPreference("en-US");
    Assert(!i18n.IsChinese, "Expected en-US to set IsChinese=false");
    Assert(i18n.Text("Discord Bot") == "Discord Bot", "Expected English passthrough");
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
      "public_listener": true
    }
    """;
    var status = JsonSerializer.Deserialize<CoreStatus>(statusJson);
    Assert(status is not null && status.DefaultAdminToken && status.PublicListener, "Expected CoreStatus boolean flags parsed");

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
        && shitbotteam.ultra.desktop.ViewModels.SectionsViewModel.SectionChoices.Any(c => c.Value == "database"),
        "Expected server_groups and database sections registered");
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

CheckLocalization();
await CheckCredentialReaderAsync();
CheckContractsAndFormatters();
CheckConfigurationRecordRow();
CheckKillOnCloseJob();
Console.WriteLine("ALL_DESKTOP_CHECKS_PASSED");
