# ShitBotUltra Desktop

**ShitBotUltra Desktop** 是 [ShitBotUltra Core](https://github.com/ShitBot-Team/ShitBotUltra) 的原生 Windows 桌面客户端与运行管理控制台（基于 C# / .NET 8 + Avalonia UI 11.3）。软件内置 `sbu.exe` 托管 Core 进程，开箱即用，无需手动启动命令行终端或编写复杂启动脚本，同时向下兼容 **Windows Server 2012 / 2012 R2+** 及无独立显卡的轻量 VPS。

---

## 核心功能

- **开箱自动运行 Core**：首次启动静默拉起随包内置的 `sbu.exe` 并自动完成本机鉴权；最小化到系统托盘后继续后台挂机，正常退出或从托盘退出时自动优雅关闭自身启动的 Core 进程。
- **工作台与实时资源监控**：提供在线玩家、绑定统计、游戏网络总览，以及 **Core 主程序与各 Minecraft 服务器节点实时性能监控**（CPU、物理内存 RSS、Go Heap/Sys、协程数、数据库引擎、节点内存/CPU/TPS/MSPT），支持 15 秒自动刷新与节点级隐藏/恢复配置。
- **服务器群组与隔离工作区**：集中查看每个自定义服务器群组（`server_groups`）的认证模式与绑定策略，管理组内隔离黑名单、执行指令健康检查与空跑模拟测试。
- **全能配置与多数据库支持**：可视化编辑服务器、机器人适配器（OneBot v11 / QQ 官方 / Discord）、群组、路由、命令、定时任务、绑定与 **多数据库引擎（SQLite / PostgreSQL / MySQL / MariaDB）**，支持保存在前一键连通性测试。
- **内置无头浏览器下载器**：在 **图片模板** 页面内置 ChromeHeadlessShell 管理面板，支持国内 `npmmirror`、Google 官方源或自定义 HTTPS ZIP 直链一键下载、实时进度条、CDP 版本探测与热启用（不预先塞入安装包，按需下载）。
- **本地插件与旧库导入**：可视化上传与分网络授权 JS 本地插件；支持 ShitBot schema 7 及 EasyBot SQLite 数据预览冲突与备份事务导入。
- **双模式发布与自更新**：提供轻量依赖的 `Compact` 与单文件全自包含的 `Standalone` 两种分发包，均内置安全 SHA-256 校验自更新流程。

---

## 获取与快速使用

前往 [GitHub Releases](https://github.com/ShitBot-Team/ShitBotUltra-Desktop/releases)（或 [ShitBotUltra Core Releases](https://github.com/ShitBot-Team/ShitBotUltra/releases) 汇总页）下载对应架构的版本：

| 发行模式 | 说明 | 目标系统要求 |
| --- | --- | --- |
| **Compact** | 精简目录版（Framework-dependent） | Windows Server 2012 / 2012 R2+、Windows 7/8/10/11，需预装对应架构 `.NET 8 Desktop Runtime` |
| **Standalone（全内置开箱版）** | 单文件自包含版（.NET 8 + UI + Core 单 EXE） | Windows Server 2012 / 2012 R2+、Windows 7/8/10/11，**免装任何运行环境**（Win10 1809 以下自动切换纯 CPU 软件渲染） |

1. 解压压缩包到独立目录（不要放进只读的 `Program Files` 目录，配置、数据库、日志与插件会保存在程序同级目录下）。
2. 双击运行 **`ShitBotUltra.Desktop.exe`**（务必保留程序原名，切勿重命名 EXE，以免影响自更新校验定位）。
3. 程序会自动拉起 Core 并连接；如需通过网页访问控制台，点击右上角 **打开 WebUI** 即可在默认浏览器打开（初始默认口令为 `admin123`，首次建议及时更改）。

---

## 开发与打包

构建与开发前置要求：Windows、`.NET 8 SDK`，及（仅 Debug 本地源码构建 Core 时需）`Go 1.24+`。

```powershell
# 运行离线逻辑与本地单元测试
dotnet restore tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj
dotnet run --no-restore --project tests\ShitBotUltra.Desktop.Checks\ShitBotUltra.Desktop.Checks.csproj

# 使用本地 Core 源码构建 Debug Compact 测试包
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Compact -CoreSource ..\ShitBotUltra

# 构建 Standalone 单文件版本
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\pack-windows.ps1 `
  -Architecture x64 -Configuration Debug -Distribution Standalone -CoreSource ..\ShitBotUltra
```

更多细节请参阅：
- [架构与运行机制](docs/desktop-architecture.md)
- [Windows 打包与分发契约](docs/windows-package.md)
- [本地化开发约定](docs/localization.md)
- [Core 项目文档](https://github.com/ShitBot-Team/ShitBotUltra)

---

## 开源许可与声明

Copyright © 2026 ShitBot-Team and contributors.  
SPDX-License-Identifier: `AGPL-3.0-only`（完整协议正文见 [LICENSE](LICENSE)）
