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

CheckLocalization();
await CheckCredentialReaderAsync();
CheckContractsAndFormatters();
CheckConfigurationRecordRow();
Console.WriteLine("ALL_DESKTOP_CHECKS_PASSED");
