using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using shitbotteam.ultra.desktop.Services;
using shitbotteam.ultra.desktop.ViewModels;

namespace shitbotteam.ultra.desktop.Models;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(CoreStatus))]
[JsonSerializable(typeof(DashboardSnapshot))]
[JsonSerializable(typeof(CoreHostMetrics))]
[JsonSerializable(typeof(ServerPerformanceMetrics))]
[JsonSerializable(typeof(NodeStatusInfo))]
[JsonSerializable(typeof(CoreConnectionsSnapshot))]
[JsonSerializable(typeof(CoreConfigurationDocument))]
[JsonSerializable(typeof(CoreConfigurationSaveResult))]
[JsonSerializable(typeof(CoreErrorEnvelope))]
[JsonSerializable(typeof(CoreError))]
[JsonSerializable(typeof(BrowserState))]
[JsonSerializable(typeof(BrowserVersions))]
[JsonSerializable(typeof(BrowserProbeResult))]
[JsonSerializable(typeof(BrowserDownloadRequest))]
[JsonSerializable(typeof(BrowserApplyRequest))]
[JsonSerializable(typeof(DesktopSettings))]
[JsonSerializable(typeof(CoreInstanceInfo))]
[JsonSerializable(typeof(ConfigurationValidationResult))]
[JsonSerializable(typeof(ConfigurationTextRequest))]
[JsonSerializable(typeof(WebUiRequest))]
[JsonSerializable(typeof(AdminTokenChangeRequest))]
[JsonSerializable(typeof(AdminTokenChangeResult))]
[JsonSerializable(typeof(ServerGroupsResponse))]
[JsonSerializable(typeof(ServerGroupDetail))]
[JsonSerializable(typeof(BlacklistResponse))]
[JsonSerializable(typeof(BlacklistEntry))]
[JsonSerializable(typeof(BlacklistAddRequest))]
[JsonSerializable(typeof(CommandDiagnosticsResponse))]
[JsonSerializable(typeof(CommandDiagnostic))]
[JsonSerializable(typeof(CommandSimulationRequest))]
[JsonSerializable(typeof(CommandSimulationResult))]
[JsonSerializable(typeof(DatabaseStatus))]
[JsonSerializable(typeof(DatabaseConfigPayload))]
[JsonSerializable(typeof(DatabaseTestResult))]
[JsonSerializable(typeof(ImportPreviewRequest))]
[JsonSerializable(typeof(EmptyObjectRequest))]
[JsonSerializable(typeof(BrowserProbeRequest))]
[JsonSerializable(typeof(SecretCreateRequest))]
[JsonSerializable(typeof(TaskExecuteRequest))]
[JsonSerializable(typeof(PluginEnableRequest))]
[JsonSerializable(typeof(PluginGrantPayload))]
[JsonSerializable(typeof(TemplateSaveFilesRequest))]
[JsonSerializable(typeof(TemplateSaveDefaultsRequest))]
[JsonSerializable(typeof(TemplatePublishRequest))]
[JsonSerializable(typeof(TemplateRenderRequest))]
[JsonSerializable(typeof(UpdateInstallRequest))]
[JsonSerializable(typeof(ActionExecuteEnvelope))]
[JsonSerializable(typeof(ActionTextPayload))]
[JsonSerializable(typeof(ActionCommandPayload))]
[JsonSerializable(typeof(ActionKickPayload))]
[JsonSerializable(typeof(ActionPlayerPayload))]
[JsonSerializable(typeof(AddBindingRequest))]
[JsonSerializable(typeof(BindingsExportPayload))]
[JsonSerializable(typeof(PlayersExportPayload))]
[JsonSerializable(typeof(DesktopUpdatePlan))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class CoreJsonContext : JsonSerializerContext
{
    public static readonly CoreJsonContext PrettyDefault = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        WriteIndented = true
    });
}
