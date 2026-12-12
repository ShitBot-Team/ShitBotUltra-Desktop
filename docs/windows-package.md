# Windows 打包与分发说明

Desktop 通过 `scripts/pack-windows.ps1` 构建并产出 Windows 发布压缩包（支持 `x64` 与 `arm64`，`Compact` 与 `Standalone` 两种分发形式）。

---

## Compact 与 Standalone 对比

| 分发模式 | 包含内容 | 目标环境要求 | 体积实测（含 `sbu.exe`） |
| --- | --- | --- | --- |
| **`Compact`** | 精简目录 + 内置 `sbu.exe` + 校验清单 ZIP | Windows Server 2012 / 2012 R2+、Windows 7/8/10/11；需预装对应架构 `.NET 8 Desktop Runtime` | 解压约 **48.16 MB**，Release ZIP 约 **18.85 MB**（`Debug` 打包 **19.23 MB**） |
| **`Standalone`** | 压缩单文件 `ShitBotUltra.Desktop.exe` + `bundle-manifest.json` | Windows Server 2012 / 2012 R2+、Windows 7/8/10/11；**免装任何运行环境**（Win10 1809 以下自动软件渲染） | 单 EXE 约 **29.58 MB**，Release ZIP 约 **24.44 MB**（`Debug` 打包 **24.97 MB**） |

> 两种版本都建议保留主程序名称 **`ShitBotUltra.Desktop.exe`**，以便自更新流程准确校验与替换。

---

## 核心体积与兼容性优化点

为了在开箱即用前提下最大化压缩一体化发布体积并兼容老版本 Windows Server：
- **跨代兼容性设计（Server 2012+）**：锁定 `.NET 8` + `Avalonia 11.3.23`（Avalonia 12 已移除 Win7/Server 2012 支持）；`app.manifest` 声明 Win7 / Server 2012 / 2012 R2 / Win10+ 兼容 GUID；`Program.cs` 在低于 Win10 1809 时直接切换 `Win32RenderingMode.Software`，避免因缺少 WDDM / DirectX / WebView2 导致闪退。
- **剔除非 Windows 后端与多余资源**：显式引用 `Avalonia` + `Avalonia.Win32` + `Avalonia.Skia` + `Avalonia.Themes.Fluent`，省略跨平台 Meta 包带来的 `Avalonia.X11` / `Avalonia.Native` / `Tmds.DBus.Protocol`；`<SatelliteResourceLanguages>` 限定仅携带 `en` / `en-US` / `zh-CN` / `zh-Hans`。
- **IL 裁剪与无反射 JSON 源生成**：全部 HTTP / SSE / 配置 DTO 均通过 `[JsonSerializable]` 源生成上下文 `CoreJsonContext` 完成序列化/反序列化，XAML 全量启用 `AvaloniaUseCompiledBindingsByDefault`，使 `Standalone` 安全开启 `PublishTrimmed=true`（`TrimMode=partial`）与 `EnableCompressionInSingleFile=true`。
- **内置精简版 Core 引擎**：Core 侧已用原生 CDP 客户端替换 `chromedp` 并用 `lib/pq` 替换 `pgx`，配合 `-trimpath -ldflags "-s -w"` 剥离调试符号；`ChromeHeadlessShell` 保留在**图片模板**页面内按需一键下载，不预先塞入安装包。

---

## 常用打包命令

请在 **Windows** 环境下运行（Release 模式会从 `ShitBotUltra` GitHub Release 拉取已签名/校验的 Core 可执行文件，不依赖本地 Go/Git；Debug 模式则支持本地源码编译 `tools/core-host`）：

```powershell
# Debug + Compact（使用本地 Core 源码）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

# Debug + Standalone（单文件全自包含）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra

# Release + Standalone（从 ShitBotUltra 最新正式 Release 拉取并校验 Core）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Release -Distribution Standalone -Version 1.0.0
```

若本机离线调试或直接调用 `dotnet build`，也可使用 `-CoreSource`、`-CoreReleaseTag` 等 MSBuild 参数（详见 `ShitBotUltra.Desktop.csproj`）。

---

## Core 资产获取与清单安全约定

- Release 构建严格要求从 `ShitBot-Team/ShitBotUltra` 仓库指定或最新正式 Release 下载匹配目标架构（`win-x64` / `win-arm64`）的 EXE 或 ZIP 资产，并在解包前验证 SHA-256、ZIP 安全路径以及 PE 架构头，不会静默回退到源码构建。
- 输出根目录中的 `bundle-manifest.json` 精确记录发布文件清单（路径、字节数、SHA-256），绝不包含运行生成的配置、`data/`、`secrets/`、`logs/` 等用户数据目录，确保日后在线更新不覆写用户存档。
