using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace shitbotteam.ultra.desktop.Models;

public sealed record CoreHostMetrics
{
    [JsonPropertyName("measured_at")]
    public DateTimeOffset MeasuredAt { get; init; }

    [JsonPropertyName("uptime_seconds")]
    public long UptimeSeconds { get; init; }

    [JsonPropertyName("os")]
    public string Os { get; init; } = string.Empty;

    [JsonPropertyName("arch")]
    public string Arch { get; init; } = string.Empty;

    [JsonPropertyName("num_cpu")]
    public int NumCpu { get; init; }

    [JsonPropertyName("cpu_percent")]
    public double? CpuPercent { get; init; }

    [JsonPropertyName("memory_rss_bytes")]
    public ulong MemoryRssBytes { get; init; }

    [JsonPropertyName("heap_alloc_bytes")]
    public ulong HeapAllocBytes { get; init; }

    [JsonPropertyName("heap_sys_bytes")]
    public ulong HeapSysBytes { get; init; }

    [JsonPropertyName("sys_bytes")]
    public ulong SysBytes { get; init; }

    [JsonPropertyName("goroutines")]
    public int Goroutines { get; init; }

    [JsonPropertyName("database_driver")]
    public string DatabaseDriver { get; init; } = "sqlite";
}

public sealed record ServerPerformanceMetrics
{
    [JsonPropertyName("measured_at")]
    public DateTimeOffset MeasuredAt { get; init; }

    [JsonPropertyName("tps")]
    public double? Tps { get; init; }

    [JsonPropertyName("tps_5m")]
    public double? Tps5Minutes { get; init; }

    [JsonPropertyName("tps_15m")]
    public double? Tps15Minutes { get; init; }

    [JsonPropertyName("mspt")]
    public double? Mspt { get; init; }

    [JsonPropertyName("online_players")]
    public int OnlinePlayers { get; init; }

    [JsonPropertyName("max_players")]
    public int MaxPlayers { get; init; }

    [JsonPropertyName("used_memory_bytes")]
    public long UsedMemoryBytes { get; init; }

    [JsonPropertyName("max_memory_bytes")]
    public long MaxMemoryBytes { get; init; }

    [JsonPropertyName("cpu_percent")]
    public double? CpuPercent { get; init; }

    [JsonPropertyName("system_used_memory_bytes")]
    public long SystemUsedMemoryBytes { get; init; }

    [JsonPropertyName("system_total_memory_bytes")]
    public long SystemTotalMemoryBytes { get; init; }
}

public sealed record NodeCompatibilityInfo
{
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("core_version")]
    public string CoreVersion { get; init; } = string.Empty;

    [JsonPropertyName("core_protocol_version")]
    public int CoreProtocolVersion { get; init; }

    [JsonPropertyName("min_protocol_version")]
    public int MinProtocolVersion { get; init; }

    [JsonPropertyName("max_protocol_version")]
    public int MaxProtocolVersion { get; init; }

    [JsonPropertyName("client_protocol_version")]
    public int ClientProtocolVersion { get; init; }

    [JsonPropertyName("client_mc_api_version")]
    public string ClientMcApiVersion { get; init; } = string.Empty;

    [JsonPropertyName("client_adapter_version")]
    public string ClientAdapterVersion { get; init; } = string.Empty;

    [JsonPropertyName("min_mc_api_version")]
    public string MinMcApiVersion { get; init; } = string.Empty;

    [JsonPropertyName("latest_mc_api_version")]
    public string LatestMcApiVersion { get; init; } = string.Empty;

    [JsonPropertyName("min_adapter_version")]
    public string MinAdapterVersion { get; init; } = string.Empty;

    [JsonPropertyName("latest_adapter_version")]
    public string LatestAdapterVersion { get; init; } = string.Empty;

    [JsonPropertyName("update_required")]
    public bool UpdateRequired { get; init; }

    [JsonPropertyName("update_available")]
    public bool UpdateAvailable { get; init; }

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    [JsonPropertyName("update_url")]
    public string UpdateUrl { get; init; } = string.Empty;

    [JsonPropertyName("features")]
    public string[] Features { get; init; } = [];
}

public sealed record NodeStatusInfo
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("server_id")]
    public string ServerId { get; init; } = string.Empty;

    [JsonPropertyName("connected")]
    public bool Connected { get; init; }

    [JsonPropertyName("boot_id")]
    public string BootId { get; init; } = string.Empty;

    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("protocol_version")]
    public int ProtocolVersion { get; init; }

    [JsonPropertyName("mc_api_version")]
    public string McApiVersion { get; init; } = string.Empty;

    [JsonPropertyName("adapter_version")]
    public string AdapterVersion { get; init; } = string.Empty;

    [JsonPropertyName("minecraft_version")]
    public string MinecraftVersion { get; init; } = string.Empty;

    [JsonPropertyName("features")]
    public string[] Features { get; init; } = [];

    [JsonPropertyName("compatibility")]
    public NodeCompatibilityInfo? Compatibility { get; init; }

    [JsonPropertyName("last_error_code")]
    public string LastErrorCode { get; init; } = string.Empty;

    [JsonPropertyName("last_error_message")]
    public string LastErrorMessage { get; init; } = string.Empty;

    [JsonPropertyName("last_attempt_at")]
    public string LastAttemptAt { get; init; } = string.Empty;

    [JsonPropertyName("capabilities")]
    public string[] Capabilities { get; init; } = [];

    [JsonPropertyName("allowed_actions")]
    public string[] AllowedActions { get; init; } = [];

    [JsonPropertyName("since")]
    public string Since { get; init; } = string.Empty;

    [JsonPropertyName("telemetry")]
    public ServerPerformanceMetrics? Telemetry { get; init; }
}

public sealed record NodeTelemetryRow(
    string Id,
    string DisplayName,
    string NetworkId,
    bool Connected,
    string Platform,
    string StateLabel,
    string PlayersText,
    string MemoryText,
    string CpuText,
    string TpsText,
    string MsptText,
    double MemoryPercent,
    double CpuPercentValue,
    bool HasMemoryBar,
    bool HasCpuBar,
    string HideTooltip)
{
    public bool IsOffline => !Connected;
    public static NodeTelemetryRow From(NodeStatusInfo node)
    {
        var zh = Services.LocalizationService.Current.IsChinese;
        var title = !string.IsNullOrWhiteSpace(node.ServerId) && !string.Equals(node.ServerId, node.Id, StringComparison.Ordinal)
            ? $"{node.ServerId} ({node.Id})"
            : node.Id;
        var perf = node.Connected ? node.Telemetry : null;
        var state = Services.DisplayFormatters.ConnectionStateLabel(node.Connected ? "online" : "offline");
        var players = perf is null || perf.OnlinePlayers < 0 ? "—"
            : perf.MaxPlayers > 0 ? $"{perf.OnlinePlayers} / {perf.MaxPlayers}"
            : perf.OnlinePlayers.ToString(CultureInfo.CurrentCulture);
        var memText = "—";
        var memPct = 0d;
        var hasMem = false;
        if (perf is { MaxMemoryBytes: > 0 })
        {
            hasMem = true;
            memPct = Math.Clamp(100d * perf.UsedMemoryBytes / perf.MaxMemoryBytes, 0, 100);
            memText = $"{Services.DisplayFormatters.FormatByteSize(perf.UsedMemoryBytes)} / {Services.DisplayFormatters.FormatByteSize(perf.MaxMemoryBytes)} ({memPct:0.#}%)";
        }
        else if (perf is { UsedMemoryBytes: > 0 })
        {
            memText = Services.DisplayFormatters.FormatByteSize(perf.UsedMemoryBytes);
        }

        var cpuPct = perf?.CpuPercent ?? 0d;
        var hasCpu = perf?.CpuPercent is not null;
        var cpuText = perf?.CpuPercent is { } c ? $"{c:0.#}%" : "—";
        var tpsText = perf?.Tps is { } t && double.IsFinite(t) && t >= 0 ? $"{t:0.##}" : "—";
        var msptText = perf?.Mspt is { } m && double.IsFinite(m) && m >= 0 ? $"{m:0.##} ms" : "—";
        return new NodeTelemetryRow(
            node.Id,
            title,
            node.NetworkId,
            node.Connected,
            string.IsNullOrWhiteSpace(node.Platform) ? "Minecraft" : node.Platform,
            state,
            players,
            memText,
            cpuText,
            tpsText,
            msptText,
            memPct,
            Math.Clamp(cpuPct, 0, 100),
            hasMem,
            hasCpu,
            zh ? "在概览中隐藏此服务器" : "Hide this server in Overview");
    }
}

public sealed record CoreStatus
{
    [JsonPropertyName("component")]
    public string Component { get; init; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("admin_api_version")]
    public int AdminApiVersion { get; init; }

    [JsonPropertyName("bridge_protocol_version")]
    public int BridgeProtocolVersion { get; init; }

    [JsonPropertyName("instance_id")]
    public string InstanceId { get; init; } = string.Empty;

    [JsonPropertyName("state")]
    public string State { get; init; } = "unknown";

    [JsonPropertyName("url")]
    public string? Url { get; init; }

    [JsonPropertyName("started_at")]
    public DateTimeOffset? StartedAt { get; init; }

    [JsonPropertyName("nodes")]
    public List<JsonElement> Nodes { get; init; } = [];

    [JsonPropertyName("adapters")]
    public List<JsonElement> Adapters { get; init; } = [];

    [JsonPropertyName("last_error")]
    public string? LastError { get; init; }

    [JsonPropertyName("webui_enabled")]
    public bool WebUiEnabled { get; init; }

    [JsonPropertyName("default_admin_token")]
    public bool DefaultAdminToken { get; init; }

    [JsonPropertyName("has_custom_admin_token")]
    public bool HasCustomAdminToken { get; init; }

    [JsonPropertyName("public_listener")]
    public bool PublicListener { get; init; }

    [JsonPropertyName("host_metrics")]
    public CoreHostMetrics? HostMetrics { get; init; }
}

public sealed record PlayerCounts
{
    [JsonPropertyName("players")]
    public int Players { get; init; }

    [JsonPropertyName("online")]
    public int Online { get; init; }

    [JsonPropertyName("bound")]
    public int Bound { get; init; }

    [JsonPropertyName("whitelist_only")]
    public int WhitelistOnly { get; init; }

    [JsonPropertyName("unlisted")]
    public int Unlisted { get; init; }
}

public sealed record DashboardSnapshot
{
    [JsonPropertyName("generated_at")]
    public DateTimeOffset GeneratedAt { get; init; }

    [JsonPropertyName("counts")]
    public PlayerCounts Counts { get; init; } = new();

    [JsonPropertyName("networks")]
    public List<JsonElement> Networks { get; init; } = [];

    [JsonPropertyName("host_metrics")]
    public CoreHostMetrics? HostMetrics { get; init; }

    [JsonPropertyName("node_statuses")]
    public List<NodeStatusInfo> NodeStatuses { get; init; } = [];

    [JsonPropertyName("nodes")]
    public int Nodes { get; init; }

    [JsonPropertyName("connected_nodes")]
    public int ConnectedNodes { get; init; }

    [JsonPropertyName("adapters")]
    public int Adapters { get; init; }

    [JsonPropertyName("enabled_adapters")]
    public int EnabledAdapters { get; init; }

    [JsonPropertyName("connected_adapters")]
    public int ConnectedAdapters { get; init; }

    [JsonPropertyName("routes")]
    public int Routes { get; init; }

    [JsonPropertyName("commands")]
    public int Commands { get; init; }
}

public sealed record CoreConnectionsSnapshot
{
    [JsonPropertyName("nodes")]
    public List<JsonElement> Nodes { get; init; } = [];

    [JsonPropertyName("adapters")]
    public List<JsonElement> Adapters { get; init; } = [];
}

public sealed record CoreTelemetryPayload
{
    [JsonPropertyName("host_metrics")]
    public CoreHostMetrics? HostMetrics { get; init; }

    [JsonPropertyName("nodes")]
    public List<NodeStatusInfo>? Nodes { get; init; }

    [JsonPropertyName("adapters")]
    public List<JsonElement>? Adapters { get; init; }
}

public sealed record CoreConfigurationDocument
{
    [JsonPropertyName("text")]
    public string Text { get; init; } = string.Empty;

    [JsonPropertyName("revision")]
    public string Revision { get; init; } = string.Empty;
}

public sealed record CoreConfigurationSaveResult
{
    [JsonPropertyName("document")]
    public CoreConfigurationDocument Document { get; init; } = new();

    [JsonPropertyName("restart_required")]
    public bool RestartRequired { get; init; }
}

public sealed record CoreConfigSectionsResponse
{
    [JsonPropertyName("revision")]
    public string Revision { get; init; } = string.Empty;

    [JsonPropertyName("config")]
    public System.Text.Json.Nodes.JsonObject Config { get; init; } = new();

    [JsonPropertyName("restart_required")]
    public bool RestartRequired { get; init; }
}

public sealed record CreateSecretResponse
{
    [JsonPropertyName("reference")]
    public string Reference { get; init; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; init; } = string.Empty;
}

public sealed record CoreErrorEnvelope
{
    [JsonPropertyName("error")]
    public CoreError? Error { get; init; }
}

public sealed record CoreError
{
    [JsonPropertyName("code")]
    public string Code { get; init; } = "CORE_ERROR";

    [JsonPropertyName("message")]
    public string Message { get; init; } = "The Core request failed.";
}

public sealed record CoreEvent(
    string? Id,
    string Type,
    string Data,
    DateTimeOffset ReceivedAt);

public sealed record GroupBindingPolicy
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    [JsonPropertyName("code_ttl_seconds")]
    public int CodeTtlSeconds { get; init; }

    [JsonPropertyName("max_attempts")]
    public int MaxAttempts { get; init; }

    [JsonPropertyName("attempt_window_seconds")]
    public int AttemptWindowSeconds { get; init; }

    [JsonPropertyName("max_players_per_identity")]
    public int MaxPlayersPerIdentity { get; init; }

    [JsonPropertyName("kick_on_unbind")]
    public bool KickOnUnbind { get; init; }
}

public sealed record ServerGroupDetail
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("identity_mode")]
    public string IdentityMode { get; init; } = "offline";

    [JsonPropertyName("whitelist_enabled")]
    public bool WhitelistEnabled { get; init; }

    [JsonPropertyName("binding")]
    public GroupBindingPolicy Binding { get; init; } = new();

    [JsonPropertyName("notes")]
    public string Notes { get; init; } = string.Empty;

    [JsonPropertyName("counts")]
    public PlayerCounts Counts { get; init; } = new();

    [JsonPropertyName("nodes")]
    public List<NodeStatusInfo> Nodes { get; init; } = [];

    [JsonPropertyName("routes")]
    public List<JsonElement> Routes { get; init; } = [];

    [JsonPropertyName("commands")]
    public List<JsonElement> Commands { get; init; } = [];

    [JsonPropertyName("blacklist_count")]
    public int BlacklistCount { get; init; }

    public string Label => string.IsNullOrWhiteSpace(Name) || Name == Id ? Id : $"{Name} ({Id})";
    public string SummaryLine
    {
        get
        {
            var zh = Services.LocalizationService.Current.IsChinese;
            var mode = Services.DisplayFormatters.IdentityModeLabel(IdentityMode);
            var wl = zh ? (WhitelistEnabled ? "白名单开启" : "白名单关闭") : (WhitelistEnabled ? "Whitelist ON" : "Whitelist OFF");
            return zh
                ? $"{mode} · {wl} · 节点 {Nodes.Count} · 路由 {Routes.Count} · 命令 {Commands.Count} · 黑名单 {BlacklistCount}"
                : $"{mode} · {wl} · {Nodes.Count} nodes · {Routes.Count} routes · {Commands.Count} cmds · {BlacklistCount} blocked";
        }
    }
}

public sealed record ServerGroupsResponse
{
    [JsonPropertyName("items")]
    public List<ServerGroupDetail> Items { get; init; } = [];
}

public sealed record BlacklistEntry
{
    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("player_uuid")]
    public string PlayerUuid { get; init; } = string.Empty;

    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;

    [JsonPropertyName("created_at")]
    public long CreatedAt { get; init; }

    public string CreatedDisplay => CreatedAt > 0
        ? Services.DisplayFormatters.FormatTimestamp(DateTimeOffset.FromUnixTimeSeconds(CreatedAt))
        : "—";
    public string ReasonDisplay => string.IsNullOrWhiteSpace(Reason) ? "—" : Reason;
}

public sealed record BlacklistResponse
{
    [JsonPropertyName("items")]
    public List<BlacklistEntry> Items { get; init; } = [];
}

public sealed record BlacklistAddRequest(
    [property: JsonPropertyName("player_name")] string PlayerName,
    [property: JsonPropertyName("player_uuid")] string PlayerUuid,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("kick")] bool Kick);

public sealed record CommandDiagnostic
{
    [JsonPropertyName("command")]
    public string Command { get; init; } = string.Empty;

    [JsonPropertyName("node_id")]
    public string NodeId { get; init; } = string.Empty;

    [JsonPropertyName("group_id")]
    public string GroupId { get; init; } = string.Empty;

    [JsonPropertyName("route_ids")]
    public string[] RouteIds { get; init; } = [];

    [JsonPropertyName("healthy")]
    public bool Healthy { get; init; }

    [JsonPropertyName("issues")]
    public string[] Issues { get; init; } = [];

    public bool HasIssues => !Healthy;
    public string StateLabel => Services.LocalizationService.Current.Text(Healthy ? "Healthy" : "Attention");
    public string DetailDisplay => Issues.Length == 0
        ? (Services.LocalizationService.Current.IsChinese ? $"节点 {NodeId} · 配置正常" : $"Node {NodeId} · OK")
        : $"{NodeId} · {string.Join("; ", Issues)}";
}

public sealed record CommandDiagnosticsResponse
{
    [JsonPropertyName("items")]
    public List<CommandDiagnostic> Items { get; init; } = [];
}

public sealed record CommandSimulationRequest(
    [property: JsonPropertyName("command")] string Command,
    [property: JsonPropertyName("node_id")] string NodeId,
    [property: JsonPropertyName("route_id")] string RouteId,
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("args")] string[] Args);

public sealed record CommandSimulationResult
{
    [JsonPropertyName("matched")]
    public bool Matched { get; init; }

    [JsonPropertyName("allowed")]
    public bool Allowed { get; init; }

    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;

    [JsonPropertyName("command")]
    public string Command { get; init; } = string.Empty;

    [JsonPropertyName("rendered")]
    public string Rendered { get; init; } = string.Empty;

    [JsonPropertyName("cooldown_remaining_seconds")]
    public int CooldownRemainingSeconds { get; init; }

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("route_id")]
    public string RouteId { get; init; } = string.Empty;

    [JsonPropertyName("prefix")]
    public string Prefix { get; init; } = string.Empty;
}

public sealed record DatabaseStatus
{
    [JsonPropertyName("driver")]
    public string Driver { get; init; } = "sqlite";

    [JsonPropertyName("connected")]
    public bool Connected { get; init; }

    [JsonPropertyName("latency_ms")]
    public long LatencyMs { get; init; }

    [JsonPropertyName("max_open")]
    public int MaxOpen { get; init; }

    [JsonPropertyName("max_idle")]
    public int MaxIdle { get; init; }

    [JsonPropertyName("has_secret")]
    public bool HasSecret { get; init; }

    [JsonPropertyName("error")]
    public string Error { get; init; } = string.Empty;
}

public sealed record DatabaseConfigPayload(
    [property: JsonPropertyName("driver")] string Driver,
    [property: JsonPropertyName("dsn")] string Dsn,
    [property: JsonPropertyName("max_open_conns")] int MaxOpenConns,
    [property: JsonPropertyName("max_idle_conns")] int MaxIdleConns);

public sealed record DatabaseTestResult
{
    [JsonPropertyName("ok")]
    public bool Ok { get; init; }

    [JsonPropertyName("driver")]
    public string Driver { get; init; } = string.Empty;

    [JsonPropertyName("latency_ms")]
    public long LatencyMs { get; init; }
}

public sealed record NetworkAccessState
{
    [JsonPropertyName("listen")]
    public string Listen { get; init; } = "127.0.0.1:17880";

    [JsonPropertyName("mode")]
    public string Mode { get; init; } = "loopback";

    [JsonPropertyName("allowed_hosts")]
    public string[] AllowedHosts { get; init; } = [];

    [JsonPropertyName("allow_insecure_remote")]
    public bool AllowInsecureRemote { get; init; }

    [JsonPropertyName("tls_configured")]
    public bool TlsConfigured { get; init; }

    [JsonPropertyName("has_custom_admin_token")]
    public bool HasCustomAdminToken { get; init; }

    [JsonPropertyName("restart_required")]
    public bool RestartRequired { get; init; }
}

public sealed record NetworkAccessSnapshot(NetworkAccessState State, string ETag);

public sealed record NetworkAccessUpdateRequest
{
    [JsonPropertyName("mode")]
    public string Mode { get; init; } = "loopback";

    [JsonPropertyName("listen")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Listen { get; init; }

    [JsonPropertyName("allowed_hosts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? AllowedHosts { get; init; }

    [JsonPropertyName("allow_insecure_remote")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? AllowInsecureRemote { get; init; }

    [JsonPropertyName("new_token")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NewToken { get; init; }
}

public sealed record CoreChangelogResponse
{
    [JsonPropertyName("repository")]
    public string Repository { get; set; } = string.Empty;

    [JsonPropertyName("from_version")]
    public string FromVersion { get; set; } = string.Empty;

    [JsonPropertyName("to_version")]
    public string ToVersion { get; set; } = string.Empty;

    [JsonPropertyName("items")]
    public List<ReleaseChangelogEntry> Items { get; set; } = [];
}

public sealed record HostUpdateRelease
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = string.Empty;

    [JsonPropertyName("changelog")]
    public List<ReleaseChangelogEntry> Changelog { get; set; } = [];

    [JsonPropertyName("asset_name")]
    public string AssetName { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("available")]
    public bool Available { get; set; }
}

public sealed record HostUpdateState
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("can_install")]
    public bool CanInstall { get; set; }

    [JsonPropertyName("repository")]
    public string Repository { get; set; } = string.Empty;

    [JsonPropertyName("current_version")]
    public string CurrentVersion { get; set; } = string.Empty;

    [JsonPropertyName("phase")]
    public string Phase { get; set; } = string.Empty;

    [JsonPropertyName("task_id")]
    public string TaskId { get; set; } = string.Empty;

    [JsonPropertyName("checked_at")]
    public DateTimeOffset? CheckedAt { get; set; }

    [JsonPropertyName("release")]
    public HostUpdateRelease? Release { get; set; }

    [JsonPropertyName("last_error")]
    public string LastError { get; set; } = string.Empty;

    [JsonPropertyName("backup")]
    public string Backup { get; set; } = string.Empty;
}

public sealed record PasswordResetActorRef
{
    [JsonPropertyName("platform")]
    public string Platform { get; init; } = string.Empty;

    [JsonPropertyName("scope")]
    public string Scope { get; init; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;
}

public sealed record PasswordResetRecord
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("node_id")]
    public string NodeId { get; init; } = string.Empty;

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("actor")]
    public PasswordResetActorRef? Actor { get; init; }

    [JsonPropertyName("delivery_mode")]
    public string DeliveryMode { get; init; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("require_force_change")]
    public bool RequireForceChange { get; init; }

    [JsonPropertyName("error_code")]
    public string ErrorCode { get; init; } = string.Empty;

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    [JsonPropertyName("created_at")]
    public DateTimeOffset CreatedAt { get; init; }

    [JsonPropertyName("completed_at")]
    public DateTimeOffset CompletedAt { get; init; }
}

public sealed record PasswordResetListResponse
{
    [JsonPropertyName("items")]
    public List<PasswordResetRecord> Items { get; init; } = [];
}

public sealed record PasswordResetTriggerRequest
{
    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("node_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NodeId { get; init; }

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("new_password")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NewPassword { get; init; }

    [JsonPropertyName("delivery_mode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DeliveryMode { get; init; }

    [JsonPropertyName("require_force_change")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RequireForceChange { get; init; }

    [JsonPropertyName("reason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    [JsonPropertyName("change_only")]
    public bool ChangeOnly { get; init; }
}

public sealed record PasswordResetOutcome
{
    [JsonPropertyName("record_id")]
    public string RecordId { get; init; } = string.Empty;

    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("node_id")]
    public string NodeId { get; init; } = string.Empty;

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("execution_mode")]
    public string ExecutionMode { get; init; } = string.Empty;

    [JsonPropertyName("delivery_mode")]
    public string DeliveryMode { get; init; } = string.Empty;

    [JsonPropertyName("delivered_via")]
    public string[] DeliveredVia { get; init; } = [];

    [JsonPropertyName("warnings")]
    public string[] Warnings { get; init; } = [];

    [JsonPropertyName("require_force_change")]
    public bool RequireForceChange { get; init; }

    [JsonPropertyName("force_change_applied")]
    public bool ForceChangeApplied { get; init; }

    [JsonPropertyName("plugin")]
    public string Plugin { get; init; } = string.Empty;

    [JsonPropertyName("generated_password")]
    public string GeneratedPassword { get; init; } = string.Empty;
}

public sealed record PasswordResetTestSmtpRequest
{
    [JsonPropertyName("host")]
    public string Host { get; init; } = string.Empty;

    [JsonPropertyName("port")]
    public int Port { get; init; }

    [JsonPropertyName("security")]
    public string Security { get; init; } = "ssl";

    [JsonPropertyName("username")]
    public string Username { get; init; } = string.Empty;

    [JsonPropertyName("password")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Password { get; init; }

    [JsonPropertyName("password_ref")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PasswordRef { get; init; }

    [JsonPropertyName("from_address")]
    public string FromAddress { get; init; } = string.Empty;

    [JsonPropertyName("from_name")]
    public string FromName { get; init; } = string.Empty;

    [JsonPropertyName("recipient_domain")]
    public string RecipientDomain { get; init; } = string.Empty;

    [JsonPropertyName("allow_insecure_remote")]
    public bool AllowInsecureRemote { get; init; }

    [JsonPropertyName("test_recipient")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TestRecipient { get; init; }
}

public sealed record PasswordResetTestSmtpResult
{
    [JsonPropertyName("ok")]
    public bool Ok { get; init; }
}

public sealed record PlayerRecoveryEmail
{
    [JsonPropertyName("network_id")]
    public string NetworkId { get; init; } = string.Empty;

    [JsonPropertyName("player_name")]
    public string PlayerName { get; init; } = string.Empty;

    [JsonPropertyName("email")]
    public string Email { get; init; } = string.Empty;

    [JsonPropertyName("updated_at")]
    public DateTimeOffset UpdatedAt { get; init; }
}

public sealed record PasswordResetEmailsResponse
{
    [JsonPropertyName("items")]
    public List<PlayerRecoveryEmail> Items { get; init; } = [];
}

public sealed record SetPlayerRecoveryEmailRequest(
    [property: JsonPropertyName("network_id")] string NetworkId,
    [property: JsonPropertyName("player_name")] string PlayerName,
    [property: JsonPropertyName("email")] string Email);

public sealed record SetPlayerRecoveryEmailResult
{
    [JsonPropertyName("saved")]
    public bool Saved { get; init; }
}

public sealed record QQOfficialBindTask
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("qrcode_url")]
    public string QrCodeUrl { get; init; } = string.Empty;

    [JsonPropertyName("interval_seconds")]
    public int IntervalSeconds { get; init; } = 2;

    [JsonPropertyName("expires_at")]
    public DateTimeOffset ExpiresAt { get; init; }
}

public sealed record QQOfficialBindPollResult
{
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    [JsonPropertyName("app_id")]
    public string? AppId { get; init; }

    [JsonPropertyName("secret_reference")]
    public string? SecretReference { get; init; }

    [JsonPropertyName("code")]
    public string? Code { get; init; }

    [JsonPropertyName("message")]
    public string? Message { get; init; }
}

// Reflection-free request DTOs for Trim/AOT serialization
public sealed record EmptyObjectRequest;
public sealed record ConfigurationValidationResult([property: JsonPropertyName("valid")] bool Valid);
public sealed record ConfigurationTextRequest([property: JsonPropertyName("text")] string Text);
public sealed record WebUiRequest([property: JsonPropertyName("enabled")] bool Enabled);
public sealed record AdminTokenChangeRequest([property: JsonPropertyName("new_token")] string NewToken, [property: JsonPropertyName("generate")] bool Generate);
public sealed record AdminTokenChangeResult([property: JsonPropertyName("updated")] bool Updated, [property: JsonPropertyName("token")] string Token);
public sealed record BrowserProbeRequest([property: JsonPropertyName("browser_path")] string BrowserPath);
public sealed record SecretCreateRequest(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("value"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Value = null);
public sealed record TaskExecuteRequest([property: JsonPropertyName("request_id")] string RequestId, [property: JsonPropertyName("revision")] string Revision);
public sealed record PluginEnableRequest([property: JsonPropertyName("version_revision")] string VersionRevision, [property: JsonPropertyName("grant")] JsonElement Grant, [property: JsonPropertyName("configuration")] JsonElement Configuration);
public sealed record PluginGrantPayload(
    [property: JsonPropertyName("capabilities")] string[] Capabilities,
    [property: JsonPropertyName("networks")] string[] Networks,
    [property: JsonPropertyName("nodes")] string[] Nodes,
    [property: JsonPropertyName("routes")] string[] Routes);
public sealed record TemplateSaveFilesRequest([property: JsonPropertyName("base_revision")] string BaseRevision, [property: JsonPropertyName("files")] Dictionary<string, string?> Files);
public sealed record TemplateSaveDefaultsRequest([property: JsonPropertyName("theme")] JsonElement Theme, [property: JsonPropertyName("css")] string Css, [property: JsonPropertyName("locale")] string Locale);
public sealed record TemplatePublishRequest([property: JsonPropertyName("version_revision")] string VersionRevision);
public sealed record TemplateRenderRequest(
    [property: JsonPropertyName("template_id")] string TemplateId,
    [property: JsonPropertyName("revision")] string Revision,
    [property: JsonPropertyName("data")] JsonElement Data,
    [property: JsonPropertyName("ignore_defaults")] bool IgnoreDefaults,
    [property: JsonPropertyName("theme")] JsonElement Theme,
    [property: JsonPropertyName("css")] string Css,
    [property: JsonPropertyName("locale")] string Locale);
public sealed record UpdateInstallRequest([property: JsonPropertyName("version")] string Version, [property: JsonPropertyName("sha256")] string Sha256);
public sealed record ActionExecuteEnvelope([property: JsonPropertyName("type")] string Type, [property: JsonPropertyName("payload")] JsonElement Payload);
public sealed record ActionPlayerRef([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("uuid")] string Uuid, [property: JsonPropertyName("identity_mode")] string IdentityMode);
public sealed record ActionTextPayload([property: JsonPropertyName("text")] string Text, [property: JsonPropertyName("origin_id")] string OriginId);
public sealed record ActionCommandPayload([property: JsonPropertyName("command")] string Command, [property: JsonPropertyName("actor_id")] string ActorId);
public sealed record ActionKickPayload([property: JsonPropertyName("player")] ActionPlayerRef Player, [property: JsonPropertyName("reason")] string Reason);
public sealed record ActionPlayerPayload([property: JsonPropertyName("player")] ActionPlayerRef Player);
public sealed record ActionPermissionCheckPayload([property: JsonPropertyName("player")] ActionPlayerRef Player, [property: JsonPropertyName("permission")] string Permission);
public sealed record ActionPlaceholderResolvePayload([property: JsonPropertyName("player")] ActionPlayerRef Player, [property: JsonPropertyName("text")] string Text);
public sealed record BindingOwnerRef([property: JsonPropertyName("platform")] string Platform, [property: JsonPropertyName("scope")] string Scope, [property: JsonPropertyName("id")] string Id);
public sealed record AddBindingRequest(
    [property: JsonPropertyName("network_id")] string NetworkId,
    [property: JsonPropertyName("player")] ActionPlayerRef Player,
    [property: JsonPropertyName("owner"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BindingOwnerRef? Owner);
public sealed record BindingsExportPayload([property: JsonPropertyName("network_id")] string? NetworkId, [property: JsonPropertyName("items")] BindingListRow[] Items);
public sealed record PlayersExportPayload([property: JsonPropertyName("network_id")] string? NetworkId, [property: JsonPropertyName("items")] PlayerListRow[] Items);
public sealed record DesktopUpdatePlan(
    [property: JsonPropertyName("schema_version")] int SchemaVersion,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("parent_pid")] int ParentPid,
    [property: JsonPropertyName("parent_start_utc_ticks")] long ParentStartUtcTicks,
    [property: JsonPropertyName("install_root")] string InstallRoot,
    [property: JsonPropertyName("payload_root")] string PayloadRoot,
    [property: JsonPropertyName("stage_root")] string StageRoot,
    [property: JsonPropertyName("entrypoint")] string Entrypoint,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("files")] IReadOnlyList<DesktopPayloadFile> Files);

public sealed record ConnectionRow(
    string Category,
    string Name,
    string State,
    string Details,
    string Subtitle = "",
    string CapabilitiesText = "",
    string SinceText = "",
    string LastError = "",
    bool IsOnline = false,
    bool IsWarning = false,
    string RawId = "",
    string CompatibilityStatus = "",
    string CompatibilityMessage = "",
    string VersionSummary = "")
{
    public bool ShowWarning => !IsOnline && IsWarning;
    public bool IsOffline => !IsOnline && !IsWarning;
    public bool HasError => !string.IsNullOrWhiteSpace(LastError);
    public bool HasCapabilities => !string.IsNullOrWhiteSpace(CapabilitiesText);
    public bool HasCompatibility => !string.IsNullOrWhiteSpace(CompatibilityStatus);

    public static ConnectionRow FromNodeStatus(NodeStatusInfo node)
    {
        var id = string.IsNullOrWhiteSpace(node.Id) ? "unknown" : node.Id;
        var network = node.NetworkId ?? "";
        var server = node.ServerId ?? "";
        var platform = node.Platform ?? "";
        var connected = node.Connected;
        var state = Services.DisplayFormatters.ConnectionStateLabel(connected ? "online" : "offline");
        var displayName = !string.IsNullOrWhiteSpace(server) && !string.Equals(server, id, StringComparison.Ordinal)
            ? $"{server} ({id})"
            : id;
        var subtitle = string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(platform) ? "Minecraft" : platform,
            string.IsNullOrWhiteSpace(network) ? "" : (Services.LocalizationService.Current.IsChinese ? $"网络: {network}" : $"Network: {network}")
        }.Where(s => !string.IsNullOrEmpty(s)));

        var capabilities = node.Capabilities is { Length: > 0 } ? node.Capabilities : (node.AllowedActions ?? []);
        var capText = string.Join(" · ", capabilities.Where(s => !string.IsNullOrEmpty(s)).Select(Services.DisplayFormatters.CapabilityLabel).Where(s => !string.IsNullOrEmpty(s)));
        var sinceText = connected && !string.IsNullOrWhiteSpace(node.Since)
            ? Services.DisplayFormatters.FormatTimestamp(node.Since)
            : "";
        var compatStatus = node.Compatibility?.Status ?? "";
        var compatMessage = node.Compatibility?.Message ?? "";
        var versionSummary = Services.DisplayFormatters.NodeVersionSummary(node);
        var lastError = !connected ? (node.LastErrorMessage ?? "") : "";
        var isWarning = !connected && (string.Equals(compatStatus, "incompatible", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(node.LastErrorCode));

        return new ConnectionRow(
            Services.LocalizationService.Current.Text("Game server"),
            displayName,
            state,
            string.Join(" · ", new[] { subtitle, versionSummary, sinceText }.Where(s => !string.IsNullOrEmpty(s))),
            subtitle,
            capText,
            sinceText,
            lastError,
            connected,
            isWarning,
            id,
            compatStatus,
            compatMessage,
            versionSummary);
    }

    public static ConnectionRow FromNode(JsonElement node)
    {
        var id = ReadString(node, "id", "unknown");
        var network = ReadString(node, "network_id", "");
        var server = ReadString(node, "server_id", "");
        var platform = ReadString(node, "platform", "");
        var connected = ReadBoolean(node, "connected");
        var since = ReadString(node, "since", "");
        var state = Services.DisplayFormatters.ConnectionStateLabel(connected ? "online" : "offline");
        var displayName = !string.IsNullOrWhiteSpace(server) && !string.Equals(server, id, StringComparison.Ordinal)
            ? $"{server} ({id})"
            : id;
        var subtitle = string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(platform) ? "Minecraft" : platform,
            string.IsNullOrWhiteSpace(network) ? "" : (Services.LocalizationService.Current.IsChinese ? $"网络: {network}" : $"Network: {network}")
        }.Where(s => !string.IsNullOrEmpty(s)));

        var capabilities = ReadStringList(node, "capabilities");
        if (capabilities.Length == 0) capabilities = ReadStringList(node, "allowed_actions");
        var capText = string.Join(" · ", capabilities.Select(Services.DisplayFormatters.CapabilityLabel).Where(s => !string.IsNullOrEmpty(s)));
        var sinceText = connected && !string.IsNullOrWhiteSpace(since)
            ? Services.DisplayFormatters.FormatTimestamp(since)
            : "";
        var mcApiVer = ReadString(node, "mc_api_version", "");
        var adapterVer = ReadString(node, "adapter_version", "");
        var mcVer = ReadString(node, "minecraft_version", "");
        var protoVer = (int)ReadInt64(node, "protocol_version");
        var compatStatus = "";
        var compatMessage = "";
        if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty("compatibility", out var compatObj) && compatObj.ValueKind == JsonValueKind.Object)
        {
            compatStatus = ReadString(compatObj, "status", "");
            compatMessage = ReadString(compatObj, "message", "");
        }
        var versionSummary = Services.DisplayFormatters.NodeVersionSummary(mcApiVer, adapterVer, mcVer, protoVer);
        var lastErrorCode = ReadString(node, "last_error_code", "");
        var lastErrorMsg = !connected ? ReadString(node, "last_error_message", "") : "";
        var isWarning = !connected && (string.Equals(compatStatus, "incompatible", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(lastErrorCode));

        return new ConnectionRow(
            Services.LocalizationService.Current.Text("Game server"),
            displayName,
            state,
            string.Join(" · ", new[] { subtitle, versionSummary, sinceText }.Where(s => !string.IsNullOrEmpty(s))),
            subtitle,
            capText,
            sinceText,
            lastErrorMsg,
            connected,
            isWarning,
            id,
            compatStatus,
            compatMessage,
            versionSummary);
    }

    public static ConnectionRow FromAdapter(JsonElement adapter)
    {
        var id = ReadString(adapter, "id", ReadString(adapter, "name", "unknown"));
        var type = ReadString(adapter, "type", "");
        var rawState = ReadString(adapter, "state", "unknown");
        var state = Services.DisplayFormatters.ConnectionStateLabel(rawState);
        var isOnline = rawState is "connected" or "online";
        var isWarning = rawState is "connecting" or "reconnecting" or "failed" or "error";
        var since = ReadString(adapter, "since", "");
        var lastError = ReadString(adapter, "last_error", "");
        var dropped = ReadInt64(adapter, "dropped");
        var protocol = Services.DisplayFormatters.ProtocolLabel(type);
        var capabilities = ReadStringList(adapter, "capabilities");
        var capText = string.Join(" · ", capabilities.Select(Services.DisplayFormatters.CapabilityLabel).Where(s => !string.IsNullOrEmpty(s)));
        var sinceText = isOnline && !string.IsNullOrWhiteSpace(since)
            ? Services.DisplayFormatters.FormatTimestamp(since)
            : "";
        var subParts = new List<string> { protocol };
        if (dropped > 0) subParts.Add(Services.LocalizationService.Current.IsChinese ? $"丢弃 {dropped} 条事件" : $"{dropped} dropped");
        var subtitle = string.Join(" · ", subParts.Where(s => !string.IsNullOrEmpty(s)));

        return new ConnectionRow(
            Services.LocalizationService.Current.Text("Bot adapter"),
            id,
            state,
            string.Join(" · ", new[] { subtitle, sinceText, lastError }.Where(s => !string.IsNullOrEmpty(s))),
            subtitle,
            capText,
            sinceText,
            lastError,
            isOnline,
            isWarning,
            id);
    }

    private static string ReadString(JsonElement element, string name, string fallback)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value))
        {
            if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return fallback;
            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : value.ToString();
        }
        return fallback;
    }

    private static bool ReadBoolean(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static long ReadInt64(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : 0;

    private static string[] ReadStringList(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
        {
            return value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? "").Where(s => !string.IsNullOrEmpty(s)).ToArray();
        }
        return [];
    }
}

public sealed record CoreEventRow(
    string Id,
    string Type,
    string Title,
    string Summary,
    string RawData,
    string TimeDisplay,
    bool IsWarning,
    string Level,
    DateTimeOffset ReceivedAt)
{
    public bool IsError => string.Equals(Level, "ERROR", StringComparison.Ordinal);
    public bool IsWarn => string.Equals(Level, "WARN", StringComparison.Ordinal);
    public bool IsInfo => !IsError && !IsWarn;
    public bool IsNormal => !IsWarning;
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
    public bool HasRaw => !string.IsNullOrWhiteSpace(RawData);

    public static CoreEventRow From(CoreEvent value)
    {
        var raw = FormatRaw(value.Data);
        var id = value.Id ?? string.Concat(value.Type, ":", value.ReceivedAt.ToUnixTimeMilliseconds());
        var title = Services.DisplayFormatters.EventTitle(value.Type);
        var summary = Services.DisplayFormatters.FormatEventSummary(value.Type, value.Data);
        var level = Services.DisplayFormatters.EventLevel(value.Type, value.Data);
        var isWarning = level is "WARN" or "ERROR";
        return new CoreEventRow(id, value.Type, title, summary, raw, Services.DisplayFormatters.FormatTimestamp(value.ReceivedAt, includeSeconds: true), isWarning, level, value.ReceivedAt);
    }

    private static string FormatRaw(string data)
    {
        if (string.IsNullOrWhiteSpace(data)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(data);
            var pretty = JsonSerializer.Serialize(doc.RootElement, CoreJsonContext.PrettyDefault.JsonElement);
            return pretty.Length > 4096 ? string.Concat(pretty[..4093], "...") : pretty;
        }
        catch (JsonException)
        {
            return data.Length > 4096 ? string.Concat(data[..4093], "...") : data;
        }
    }
}
