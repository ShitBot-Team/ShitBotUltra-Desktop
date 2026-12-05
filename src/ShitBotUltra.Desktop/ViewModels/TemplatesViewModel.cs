using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml;
using shitbotteam.ultra.desktop.Models;
using shitbotteam.ultra.desktop.Services;

namespace shitbotteam.ultra.desktop.ViewModels;

public sealed record TemplateRow(string Id, string Published)
{
    public string PublishedLabel => Published.Length == 0
        ? LocalizationService.Current.Text("Not published")
        : LocalizationService.Current.Text("Published");
    public Visibility PublishedVisibility => Published.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    public Visibility UnpublishedVisibility => Published.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
}

public sealed record TemplateVersionOption(string Revision, string Label);

public partial class TemplatesViewModel : ObservableObject
{
    private readonly CoreApiClient _api;
    private readonly IUiDispatcher? _dispatcher;
    private long _session = -1;
    private string _revision = "";
    private string _savedFile = "";
    private string _savedStyle = "";
    private string _fileVersion = "";
    private readonly Dictionary<string, JsonElement> _manifests = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    [ObservableProperty] private string selectedId = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemplateHeading))]
    [NotifyPropertyChangedFor(nameof(HasTemplateVisibility))]
    private string currentId = "";
    [ObservableProperty] private string versionRevision = "";
    [ObservableProperty] private string filePath = "";
    [ObservableProperty] private string fileText = "";
    [ObservableProperty] private string theme = "{}";
    [ObservableProperty] private string css = "";
    [ObservableProperty] private string locale = "zh-CN";
    [ObservableProperty] private string metadata = "";
    [ObservableProperty] private string templateOverview = "";
    [ObservableProperty] private string providerName = "core.online";
    [ObservableProperty] private string providerRequest = "{\n  \"network_id\": \"\",\n  \"server_id\": \"\"\n}";
    [ObservableProperty] private string renderData = "{}";
    [ObservableProperty] private string statusMessage = "Connect to Core and refresh the template list.";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanEdit))] private bool isBusy;
    [ObservableProperty] private bool isSaving;

    public ObservableCollection<TemplateRow> Templates { get; } = [];
    public ObservableCollection<TemplateVersionOption> Versions { get; } = [];
    public ObservableCollection<string> Files { get; } = [];
    public IdentityOption[] ProviderPresets { get; } =
    [
        new("core.online", LocalizationService.Current.Text("Online players (core.online)")),
        new("core.profile", LocalizationService.Current.Text("Player profile (core.profile)")),
        new("core.inventory", LocalizationService.Current.Text("Player inventory (core.inventory)")),
        new("core.performance", LocalizationService.Current.Text("Server performance (core.performance)"))
    ];
    public bool CanEdit => !IsBusy;
    public Visibility HasTemplateVisibility => string.IsNullOrEmpty(CurrentId) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility OverviewVisibility => string.IsNullOrWhiteSpace(TemplateOverview) ? Visibility.Collapsed : Visibility.Visible;
    public string TemplateHeading
    {
        get
        {
            if (string.IsNullOrEmpty(CurrentId))
                return LocalizationService.Current.Text("Select and load a template");
            if (_manifests.TryGetValue(VersionRevision, out var manifest)
                && manifest.ValueKind == JsonValueKind.Object
                && manifest.TryGetProperty("name", out var nameProp)
                && nameProp.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(nameProp.GetString()))
            {
                return nameProp.GetString()!;
            }
            return CurrentId;
        }
    }
    [ObservableProperty] private bool hasPreview;
    public event Action? PreviewInvalidated;
    public void InvalidatePreview() { HasPreview = false; PreviewInvalidated?.Invoke(); }
    partial void OnCurrentIdChanged(string value) => InvalidatePreview();
    partial void OnTemplateOverviewChanged(string value) => OnPropertyChanged(nameof(OverviewVisibility));
    partial void OnVersionRevisionChanged(string value)
    {
        OnPropertyChanged(nameof(TemplateHeading));
        UpdateOverview();
        InvalidatePreview();
    }
    partial void OnProviderNameChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(ProviderRequest) || IsPresetRequest(ProviderRequest))
        {
            ProviderRequest = value switch
            {
                "core.profile" => "{\n  \"network_id\": \"\",\n  \"player_name\": \"\"\n}",
                "core.inventory" => "{\n  \"network_id\": \"\",\n  \"player_name\": \"\",\n  \"server_id\": \"\"\n}",
                "core.online" or "core.performance" => "{\n  \"network_id\": \"\",\n  \"server_id\": \"\"\n}",
                _ => ProviderRequest
            };
        }
    }
    partial void OnFilePathChanged(string value) => InvalidatePreview();
    partial void OnFileTextChanged(string value) => InvalidatePreview();
    partial void OnThemeChanged(string value) => InvalidatePreview();
    partial void OnCssChanged(string value) => InvalidatePreview();
    partial void OnLocaleChanged(string value) => InvalidatePreview();
    partial void OnRenderDataChanged(string value) => InvalidatePreview();
    public bool FileDirty => !string.IsNullOrEmpty(CurrentId) && FileDraft() != _savedFile;
    public bool IsDirty => FileDirty || (!string.IsNullOrEmpty(CurrentId) && StyleDraft() != _savedStyle);
    private string FileDraft() => JsonSerializer.Serialize(new[] { FilePath, DisplayFormatters.NormalizeLineEndings(FileText) });
    private string StyleDraft() => JsonSerializer.Serialize(new[]
    {
        DisplayFormatters.NormalizeLineEndings(Theme),
        DisplayFormatters.NormalizeLineEndings(Css),
        Locale
    });
    public TemplatesViewModel(CoreApiClient api, CoreEventStreamService? eventStream = null, IUiDispatcher? dispatcher = null)
    {
        _api = api;
        _dispatcher = dispatcher;
        if (eventStream is not null) eventStream.EventReceived += OnCoreEventReceived;
        LocalizationService.Current.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(TemplateHeading));
            UpdateOverview();
            OnBrowserLanguageChanged();
        };
    }

    private async Task RunAsync(Func<Task> action, bool isSaving = false)
    {
        if (IsBusy) return;
        IsBusy = true;
        IsSaving = isSaving;
        try { await action(); }
        catch (Exception ex) { StatusMessage = $"{ex.Message} Refresh the Core state before retrying a change."; }
        finally { IsSaving = false; IsBusy = false; }
    }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(async () =>
    {
        await RefreshListAsync(_api.ConnectionVersion);
        _ = RefreshBrowserStateAsync();
        StatusMessage = "Template list refreshed.";
    });

    private async Task RefreshListAsync(long session)
    {
        var data = await _api.ManagementRequestAsync(HttpMethod.Get, "api/v1/templates", session)
            ?? throw new InvalidDataException("Core returned no template list.");
        Templates.Clear();
        foreach (var item in data.GetProperty("items").EnumerateArray())
            Templates.Add(new TemplateRow(item.GetProperty("id").GetString() ?? "", item.GetProperty("published").GetString() ?? ""));
    }

    public Task ImportAsync(string file) => RunAsync(async () =>
    {
        var session = _api.ConnectionVersion;
        var value = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/templates", session, uploadPath: file)
            ?? throw new InvalidDataException("Core returned no template details.");
        await RefreshListAsync(session);
        SelectedId = value.GetProperty("id").GetString() ?? "";
        StatusMessage = "Template imported. Load it to inspect versions and preview before publishing.";
    }, isSaving: true);

    public Task OpenAsync() => RunAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(SelectedId)) throw new InvalidOperationException("Select a template first.");
        var session = _api.ConnectionVersion;
        var value = await _api.ManagementRequestAsync(HttpMethod.Get, Path(SelectedId), session)
            ?? throw new InvalidDataException("Core returned no template details.");
        _session = session;
        ApplyMetadata(value);
        var draft = value.GetProperty("draft").GetString();
        var published = value.GetProperty("published").GetString();
        VersionRevision = !string.IsNullOrEmpty(draft) ? draft : !string.IsNullOrEmpty(published) ? published : Versions.FirstOrDefault()?.Revision ?? "";
        var defaults = value.GetProperty("defaults");
        Css = defaults.TryGetProperty("css", out var cssValue) ? cssValue.GetString() ?? "" : "";
        Locale = defaults.TryGetProperty("locale", out var localeValue) ? localeValue.GetString() ?? "zh-CN" : "zh-CN";
        Theme = defaults.TryGetProperty("theme", out var themeValue) && themeValue.ValueKind == JsonValueKind.Object
            ? JsonSerializer.Serialize(themeValue, Pretty) : "{}";
        FilePath = ""; FileText = ""; _savedFile = FileDraft(); _savedStyle = StyleDraft();
        _fileVersion = VersionRevision;
        await LoadFilesCoreAsync();
        StatusMessage = "Template loaded. Changes are drafts until you explicitly publish.";
    });

    public Task LoadFilesAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        await LoadFilesCoreAsync();
        FilePath = ""; FileText = ""; _savedFile = FileDraft(); _fileVersion = VersionRevision;
        StatusMessage = "File list loaded for the selected version.";
    });
    private async Task LoadFilesCoreAsync()
    {
        RequireCurrent();
        var value = await _api.ManagementRequestAsync(HttpMethod.Get,
            Path(CurrentId) + "/files?revision=" + Uri.EscapeDataString(VersionRevision), _session)
            ?? throw new InvalidDataException("Core returned no file list.");
        Files.Clear();
        foreach (var item in value.GetProperty("items").EnumerateArray()) Files.Add(item.GetString() ?? "");
    }
    public Task OpenFileAsync(string path) => RunAsync(async () =>
    {
        RequireCurrent();
        var value = await _api.ManagementRequestAsync(HttpMethod.Get,
            Path(CurrentId) + "/file?revision=" + Uri.EscapeDataString(VersionRevision) + "&path=" + Uri.EscapeDataString(path), _session)
            ?? throw new InvalidDataException("Core returned no file.");
        FilePath = path; FileText = value.GetProperty("text").GetString() ?? ""; _savedFile = FileDraft(); _fileVersion = VersionRevision;
        StatusMessage = "File loaded; editing affects a local draft only until saved.";
    });

    public Task SaveFileAsync(bool delete) => RunAsync(async () =>
    {
        RequireCurrent();
        if (string.IsNullOrWhiteSpace(FilePath)) throw new InvalidOperationException("Enter a template file path first.");
        if (_fileVersion != VersionRevision) throw new InvalidOperationException("Load the selected version files before editing its draft.");
        var files = new Dictionary<string, string?> { [FilePath] = delete ? null : DisplayFormatters.NormalizeLineEndings(FileText) };
        var body = new { base_revision = VersionRevision, files };
        var result = await _api.ManagementRequestAsync(HttpMethod.Put, Path(CurrentId) + "/draft", _session, body, _revision)
            ?? throw new InvalidDataException("Core returned no template details.");
        ApplyMetadata(result);
        VersionRevision = result.GetProperty("draft").GetString() ?? "";
        _fileVersion = VersionRevision;
        if (delete) { FilePath = ""; FileText = ""; }
        _savedFile = FileDraft();
        await LoadFilesCoreAsync();
        await RefreshListAsync(_session);
        StatusMessage = "New draft saved. The published version was not changed.";
    }, isSaving: true);

    public Task SaveDefaultsAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        using var themeDocument = JsonDocument.Parse(Theme);
        if (themeDocument.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Theme must be a JSON object.");
        var body = new { theme = themeDocument.RootElement.Clone(), css = DisplayFormatters.NormalizeLineEndings(Css), locale = Locale };
        var result = await _api.ManagementRequestAsync(HttpMethod.Put, Path(CurrentId) + "/defaults", _session, body, _revision)
            ?? throw new InvalidDataException("Core returned no template details.");
        ApplyMetadata(result); _savedStyle = StyleDraft();
        StatusMessage = "Default style saved. Unsaved file edits were kept.";
    }, isSaving: true);

    public Task PublishAsync(bool restore) => RunAsync(async () =>
    {
        RequireCurrent();
        if (!restore && FileDirty) throw new InvalidOperationException("Save the file draft before publishing a content version.");
        object? body = restore ? null : new { version_revision = VersionRevision };
        var result = await _api.ManagementRequestAsync(HttpMethod.Post,
            Path(CurrentId) + (restore ? "/restore" : "/publish"), _session, body, _revision)
            ?? throw new InvalidDataException("Core returned no template details.");
        ApplyMetadata(result); await RefreshListAsync(_session);
        StatusMessage = restore ? "Built-in version restored; local edits were kept." : "Selected version published; local edits were kept.";
    }, isSaving: true);

    public Task ProviderAsync() => RunAsync(async () =>
    {
        RequireCurrent();
        using var input = JsonDocument.Parse(ProviderRequest);
        var result = await _api.ManagementRequestAsync(HttpMethod.Post,
            "api/v1/rendering/providers/" + CoreApiClient.ManagementSegment(ProviderName), _session, input.RootElement.Clone());
        RenderData = result is null ? "{}" : JsonSerializer.Serialize(result.Value, Pretty);
        StatusMessage = "Provider data loaded into the preview input.";
    });

    public async Task<byte[]?> RenderAsync()
    {
        byte[]? image = null;
        await RunAsync(async () =>
        {
            RequireCurrent();
            if (FileDirty) throw new InvalidOperationException("Save the file draft before rendering a preview.");
            InvalidatePreview();
            using var input = JsonDocument.Parse(RenderData);
            using var themeDocument = JsonDocument.Parse(Theme);
            if (themeDocument.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Theme must be a JSON object.");
            var result = await _api.ManagementRequestAsync(HttpMethod.Post, "api/v1/renders", _session,
                new { template_id = CurrentId, revision = VersionRevision, data = input.RootElement.Clone(),
                    ignore_defaults = true, theme = themeDocument.RootElement.Clone(), css = DisplayFormatters.NormalizeLineEndings(Css), locale = Locale })
                ?? throw new InvalidDataException("Core returned no render resource.");
            image = await _api.ReadRenderImageAsync(result.GetProperty("resource_id").GetString() ?? "", _session);
            HasPreview = true;
            StatusMessage = "Preview rendered by Core using the current style draft. Default styles have not been saved automatically.";
        });
        return image;
    }

    private void ApplyMetadata(JsonElement value)
    {
        CurrentId = value.GetProperty("id").GetString() ?? "";
        _revision = value.GetProperty("revision").GetString() ?? "";
        var published = value.TryGetProperty("published", out var pubProp) ? pubProp.GetString() ?? "" : "";
        var draft = value.TryGetProperty("draft", out var draftProp) ? draftProp.GetString() ?? "" : "";
        var selectedVersion = VersionRevision;
        Versions.Clear();
        _manifests.Clear();
        foreach (var item in value.GetProperty("versions").EnumerateArray())
        {
            var rev = item.GetProperty("revision").GetString() ?? "";
            var manifest = item.TryGetProperty("manifest", out var man) ? man.Clone() : default;
            _manifests[rev] = manifest;
            Versions.Add(new TemplateVersionOption(rev, FormatVersionLabel(item, manifest, rev, rev == published, rev == draft)));
        }
        VersionRevision = selectedVersion ?? "";
        UpdateOverview();
        Metadata = JsonSerializer.Serialize(value, Pretty);
    }

    private void UpdateOverview()
    {
        if (string.IsNullOrEmpty(CurrentId) || !_manifests.TryGetValue(VersionRevision, out var manifest) || manifest.ValueKind != JsonValueKind.Object)
        {
            TemplateOverview = string.Empty;
            return;
        }
        var zh = LocalizationService.Current.IsChinese;
        var parts = new List<string>();
        var ver = JsonText(manifest, "version");
        var author = JsonText(manifest, "author");
        var license = JsonText(manifest, "license");
        var w = manifest.TryGetProperty("width", out var wp) && wp.ValueKind == JsonValueKind.Number ? wp.GetInt32() : 0;
        var h = manifest.TryGetProperty("height", out var hp) && hp.ValueKind == JsonValueKind.Number ? hp.GetInt32() : 0;
        if (!string.IsNullOrEmpty(ver)) parts.Add($"v{ver}");
        if (!string.IsNullOrEmpty(author)) parts.Add((zh ? "作者: " : "Author: ") + author);
        if (w > 0 && h > 0) parts.Add($"{w}×{h}");
        if (!string.IsNullOrEmpty(license)) parts.Add(license);
        TemplateOverview = string.Join(" · ", parts);
    }

    private static string FormatVersionLabel(JsonElement item, JsonElement manifest, string rev, bool isPublished, bool isDraft)
    {
        var zh = LocalizationService.Current.IsChinese;
        var ver = JsonText(manifest, "version");
        var builtin = item.TryGetProperty("builtin", out var bp) && bp.ValueKind == JsonValueKind.True;
        var imported = item.TryGetProperty("imported_at", out var ts) ? DisplayFormatters.FormatTimestamp(ts.GetString()) : "";
        var shortRev = rev[..Math.Min(8, rev.Length)];
        var parts = new List<string>
        {
            string.IsNullOrEmpty(ver) ? shortRev : $"v{ver}",
            builtin ? (zh ? "内置" : "Built-in") : (zh ? "自定义" : "Custom")
        };
        if (!string.IsNullOrEmpty(imported) && imported != "—") parts.Add(imported);
        if (isPublished) parts.Add(zh ? "已发布" : "Published");
        if (isDraft) parts.Add(zh ? "草稿" : "Draft");
        return string.Join(" · ", parts);
    }

    private static string JsonText(JsonElement obj, string prop)
        => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static bool IsPresetRequest(string value)
    {
        var normalized = DisplayFormatters.NormalizeLineEndings(value).Trim();
        return normalized is "{\"network_id\":\"\",\"player_name\":\"\",\"server_id\":\"\"}"
            or "{\n  \"network_id\": \"\",\n  \"server_id\": \"\"\n}"
            or "{\n  \"network_id\": \"\",\n  \"player_name\": \"\"\n}"
            or "{\n  \"network_id\": \"\",\n  \"player_name\": \"\",\n  \"server_id\": \"\"\n}";
    }

    private void RequireCurrent()
    {
        if (string.IsNullOrWhiteSpace(CurrentId) || string.IsNullOrWhiteSpace(_revision)) throw new InvalidOperationException("Load a template first.");
        if (_session != _api.ConnectionVersion) throw new InvalidOperationException("The Core connection changed. Keep your draft and reload the template.");
    }
    private static string Path(string id) => "api/v1/templates/" + CoreApiClient.ManagementSegment(id);
}
