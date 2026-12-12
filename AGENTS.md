# AGENTS.md

- **Repository**: `ShitBot-Team/ShitBotUltra-Desktop`
- **Component**: `shitbotteam.ultra.desktop`
- **Stack**: C# (.NET 8, Avalonia UI 11.3, AXAML compiled bindings, CommunityToolkit.Mvvm) + Go `core-host` (`sbu.exe`)
- **License**: `AGPL-3.0-only` (`ShitBot-Team and contributors`)
- **Org Rules**: Read `../ShitBotUltra/AGENTS.md` (or upstream `ShitBot-Team/ShitBotUltra/blob/main/AGENTS.md`). `AGENTS.md` is the only agent file; do not recreate `agent.md`.

## 1. Repository Map

- `src/ShitBotUltra.Desktop/` — Avalonia 11.3 application (`ShitBotUltra.Desktop.csproj`, `Program.cs`, `App.axaml/.cs`, `MainWindow.axaml/.cs`)
  - Targets `net8.0-windows` with `Avalonia` + `Avalonia.Win32` + `Avalonia.Skia` + `Avalonia.Themes.Fluent` (`11.3.23`), omitting cross-OS X11/macOS backends (`Avalonia.X11`, `Avalonia.Native`, `Tmds.DBus.Protocol`), restricting `.NET` satellite resources to `en;en-US;zh-CN;zh-Hans`, and using `Win32RenderingMode.Software` fallback below Windows 10 1809 so Windows Server 2012 / 2012 R2+ and headless VPS environments run cleanly.
  - `Assets/` — Multi-size `AppIcon.ico` and `Logo.png`
  - `Models/` — Admin API contracts (`CoreContracts.cs`, `BrowserContracts.cs`), settings, configuration & management row models
  - `Services/Core/` — HTTP/SSE Admin client (`CoreApiClient.cs`, `CoreBrowserApi.cs`, `CoreManagementApi.cs`), process launcher/owner, instance discovery, credential reader, batched log service
  - `Services/Localization/` — `LocalizationService` (`FrozenDictionary` + `[GeneratedRegex]`) and modular `LocalizationCatalog.*.cs` (`zh-CN` / `en-US`)
  - `Services/Platform/` — Win32 tray icon, hidden console + Job Object control, UI dispatchers, file picker
  - `Services/Updates/` — Self-update client (`GitHubReleaseClient`) & installer staging (`DesktopUpdateService`)
  - `Services/` — Shared helpers (`DesktopSettingsStore.cs`, `DisplayFormatters.cs`)
  - `ViewModels/`, `Views/{Dialogs,Pages}/` — MVVM pages and modal editors (`SectionsViewModel.{cs,Schema.cs}`, `TemplatesViewModel.{cs,Browser.cs}`)
- `tools/core-host/` — Thin Go host (`sbu.exe`) wrapping Core `runtime` (`serve`, `--webui`/`--no-webui`, `--debug`, `config validate`)
- `tests/ShitBotUltra.Desktop.Checks/` — Headless `net8.0` verification suite (no Avalonia GUI runtime required)
- `scripts/{pack-windows.ps1,core-release.ps1}` — Windows `Compact` / `Standalone` build & Core release fetcher
- `docs/` — Architecture (`desktop-architecture.md`), packaging contract (`windows-package.md`), localization (`localization.md`)
- `.github/workflows/{ci.yml,publish-release.yml}` — Windows CI & 4-target Release builder

## 2. Build, Test & Packaging Commands

All Windows builds and tests run via PowerShell:

```powershell
# Headless checks (add -p:OfflineNuGetOnly=true --source "$env:USERPROFILE\.nuget\packages" --ignore-failed-sources if offline)
dotnet restore tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj
dotnet run --no-restore --project tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj

# Debug packaging with local Core source checkout (CRITICAL: omitting -CoreSource clones remote GitHub HEAD)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

# Standalone single-file Debug package
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra

# Release packaging (downloads verified Core asset from ShitBotUltra GitHub Releases)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Release -Distribution Compact -Version 1.0.0
```

Testing `tools/core-host` requires a temporary `go.work` replacing `github.com/ShitBot-Team/ShitBotUltra@v0.0.0=<abs-core-path>` (never commit `go.work` or local path `replace` in `go.mod`).

## 3. Architecture & Hard Invariants

1. **API-only Core interaction**: Desktop manages Core strictly over authenticated HTTP/SSE Admin API and local instance discovery (`run/instance.json` + `secrets/admin.token` verification + matching `InstanceId`). Never read/write SQLite or duplicate Core bot/binding/routing logic in C#.
2. **Managed vs. attached Core lifecycle**:
   - Auto-started `sbu.exe` runs hidden (`WindowsConsoleControl.StartHiddenConsoleProcess`) and is bound to a Win32 Kill-On-Close Job Object (`TryCreateKillOnCloseJob`).
   - Minimizing to tray hides the window and keeps Core running; exiting the window (when not minimizing to tray) or clicking tray **Exit** gracefully stops (`Ctrl+C`, force-kill fallback) only the Desktop-managed Core process. Never stop externally attached Core instances.
3. **Avalonia, trimming & single-file rules**:
   - Namespace stays `shitbotteam.ultra.desktop` (`Services` classes keep `shitbotteam.ultra.desktop.Services` regardless of subfolder).
   - Pin `Avalonia*` to `11.3.23` (`12.x` dropped Windows 7 / Server 2012 support); keep `AvaloniaUseCompiledBindingsByDefault=true`, `CoreJsonContext` source-generated JSON serialization, `PublishAot=false`, `PublishReadyToRun=false`, `PublishTrimmed=true` (`TrimMode=partial`) for `Standalone` (`PublishTrimmed=false` for `Compact`), and fixed entrypoint name `ShitBotUltra.Desktop.exe`.
   - Use `DesktopPaths.ExecutableDirectory` (based on `Environment.ProcessPath`) for portable user data and `AppContext.BaseDirectory` for bundled assets (`sbu.exe`, `Assets/`).
4. **Localization & checks**: Every user-visible string in XAML/ViewModels/Dialogs must have matching `en-US` -> `zh-CN` entries in `Services/Localization/LocalizationCatalog.*.cs`; update `tests/ShitBotUltra.Desktop.Checks` when adding models or localization contracts.
5. **Release & update contract**: Assets must match `ShitBotUltra.Desktop-win-{x64|arm64}-{compact|standalone}.zip` with `bundle-manifest.json` and SHA-256 checksums (`GitHubReleaseClient.cs`). Release mode in `pack-windows.ps1` must never silently fall back to compiling Core from source.

## 4. Git & CI

- Follow `../ShitBotUltra/AGENTS.md` (Conventional Commits, signed commits, no AI `Co-authored-by`, link PRs to issues).
- Never claim interactive GUI/DPI/tray rendering or external bot/game testing unless directly observed in a live Windows desktop session.
