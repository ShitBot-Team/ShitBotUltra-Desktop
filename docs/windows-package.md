# Windows 打包与分发说明

Desktop 通过 `scripts/pack-windows.ps1` 构建并产出 Windows 发布压缩包（支持 `x64` 与 `arm64`，`Compact` 与 `Standalone` 两种分发形式）。

---

## Compact 与 Standalone 对比

| 分发模式 | 包含内容 | 目标环境要求 | 体积优化特点 |
| --- | --- | --- | --- |
| **`Compact`（默认推荐）** | 完整应用目录 + 内置 `sbu.exe` + 校验清单 ZIP | Windows 10 (19041)+；需系统已安装对应架构的 `.NET 10 Desktop Runtime` 与 `Windows App Runtime 2.7` | 精简掉未使用的 AI / ML / DirectML / ONNX 子包及无关语言包，实测 x64 压缩包约 **20.1 MiB** |
| **`Standalone`** | 压缩单文件 `ShitBotUltra.Desktop.exe` + `bundle-manifest.json` | Windows 10 (19041)+；免装任何 .NET 或 Windows App Runtime | 自包含全部运行时并在启动时自动解包，同样移除 AI/ML/DirectML 冗余包并剥离 Core 调试符号，实测 x64 压缩包约 **72.7 MiB** |

> 两种版本都必须保留主程序名称 **`ShitBotUltra.Desktop.exe`**。WinUI 3 无包装（unpackaged）运行时依赖 EXE 同名 `.pri` 资源索引定位界面与图标，随意改名会导致启动无法找到 XAML 资源。

---

## 核心优化点

为了尽量减小一体化发布体积同时确保 WinUI 3 XAML `{x:Bind}` 与反射稳定性：
- **按需引用 Windows App SDK 模块**：项目仅引入 `Base`、`Foundation`、`InteractiveExperiences`、`WinUI`、`DWrite` 与 `Runtime`，跳过全量 meta-package 自带的 `AI` / `ML`（`onnxruntime.dll` + `DirectML.dll` 合计约 40 MB）/ `Widgets` / `Search` 子包。
- **裁剪多余语言资源**：`<SatelliteResourceLanguages>` 限定仅随包携带 `en` / `en-US` / `zh-CN` / `zh-Hans`。
- **剥离多余调试符号**：Release 默认禁用 `.pdb` 输出；内嵌 `sbu.exe` 启用 `-trimpath -ldflags "-s -w"` 去除无用符号表（Debug 打包也默认启用，需调试 Go 符号时可传 `-KeepCoreSymbols`）。
- **最大化压缩**：在支持 `.NET 6+` 的打包环境（如 GitHub Actions `pwsh`）自动使用 `CompressionLevel.SmallestSize`。

---

## 常用打包命令

请在 **Windows** 环境下运行（Release 模式会从 `ShitBotUltra` GitHub Release 拉取已签名/校验的 Core 可执行文件，不依赖本地 Go/Git；Debug 模式则支持本地源码编译 `tools/core-host`）：

```powershell
# Debug + Compact（使用本地 Core 源码）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

# Debug + Standalone
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra

# Release + Compact（从 ShitBotUltra 最新正式 Release 拉取并校验 Core）
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Release -Distribution Compact -Version 1.0.0
```

若本机离线调试或直接调用 `dotnet build`，也可使用 `-CoreSource`、`-CoreReleaseTag` 等 MSBuild 参数（详见 `ShitBotUltra.Desktop.csproj`）。

---

## Core 资产获取与清单安全约定

- Release 构建严格要求从 `ShitBot-Team/ShitBotUltra` 仓库指定或最新正式 Release 下载匹配目标架构（`win-x64` / `win-arm64`）的 EXE 或 ZIP 资产，并在解包前验证 SHA-256、ZIP 安全路径以及 PE 架构头，不会静默回退到源码构建。
- 输出根目录中的 `bundle-manifest.json` 精确记录发布文件清单（路径、字节数、SHA-256），绝不包含运行生成的配置、`data/`、`secrets/`、`logs/` 等用户数据目录，确保日后在线更新不覆写用户存档。
