# ShitBotUltra Desktop 架构说明

**ShitBotUltra Desktop** 基于 C# / .NET 8 与 Avalonia UI 11.3（`Avalonia.Win32` + `Avalonia.Skia` + `FluentTheme`）构建，为 [ShitBotUltra Core](https://github.com/ShitBot-Team/ShitBotUltra) 提供开箱即用的 Windows 原生管理界面与本地宿主托管能力。Desktop 在 Windows 10 1809+ 默认启用硬件 ANGLE 并在异常时回退，在 Windows Server 2012 / 2012 R2 / 2016 及无显卡 VPS 环境直接采用 `Win32RenderingMode.Software` 软件渲染。Desktop 本身不直接操作业务数据库或建立机器人连接，所有管理数据与实时事件均经由 Core 的本地 Admin HTTP/SSE API 完成。

---

## 模块职责与界面覆盖

| 模块 / 页面 | 负责能力 |
| --- | --- |
| **工作台 & 连接状态** | 展示在线玩家数、绑定统计、游戏服务器与机器人连接状态，实时呈现 **Core 主程序与各服务器节点的 CPU / 内存 / 堆内存 / 协程 / TPS / MSPT 遥测**（支持 15 秒自动刷新与逐节点隐藏设置），提供快捷入口、WebUI 一键浏览器打开及公网默认口令改密提醒 |
| **服务器群组（Groups）** | 集中浏览服务器群组关联的节点/路由/指令统计与隔离策略，管理群组独立黑名单（添加、在线踢出、移除），并提供指令健康诊断与空跑模拟器 |
| **配置分区（含多数据库与群组）** | 使用集中列表 + 居中编辑弹窗配置节点、适配器（OneBot v11 / QQ 官方 / Discord）、**服务器群组（`server_groups`）**、路由、命令、定时任务、绑定与 **多数据库（SQLite / PostgreSQL / MySQL / MariaDB）**；内置“测试数据库连接”连通性检查与共享 `If-Match` ETag 防覆盖 |
| **玩家 & 绑定白名单** | 按运行网络分页筛选玩家与累计时长，读取并导出玩家背包快照；支持带账号绑定及无账号白名单弹窗管理 |
| **数据导入** | 支持 **ShitBot schema 7** 与 **EasyBot SQLite** 数据源上传、冲突预览、一键排除异常行、可选迁移玩家统计/背包，以及带自动备份的事务提交和撤销 |
| **图片模板 & ChromeHeadlessShell** | 在线导入 ZIP 模板、编辑文件草稿与默认样式、预览渲染图片、发布与回滚版本；支持从 `npmmirror` / 官方源 / 自定义直链下载托管 **ChromeHeadlessShell**（含 SSE 实时进度条、取消与 CDP `Browser.getVersion` 探测热启用） |
| **插件 & 远程动作** | 可视化管理 JS 本地插件授权与启停；向在线游戏节点下发受控动作（遇到 `RESULT_UNKNOWN` 时提示人工核实，不盲目重发） |
| **定时任务、事件流与活动日志** | 展示真实调度快照、手工幂等触发；订阅 Core SSE 事件并在本地保留脱敏、轮转的活动日志 |

---

## Core 启动、附着与退出生命周期

Desktop 默认在首次打开时自动启动或接入本机 Core，配置文件、数据库、`secrets/`、插件与日志均存放在启动 EXE 所在目录。

1. **进程识别**：Core 就绪后原子写出 `run/instance.json`（含 `pid`、唯一 `instance_id`、实际监听 `url` 与启动时间）。Desktop 校验进程存活与启动时间后，仅在本机回环场景下按配置读取对应凭据并在 `/api/v1/status` 核对 `instance_id`。
2. **自有进程与外部附着隔离**：Desktop 启动内置的 `tools/core-host`（`sbu.exe`）时使用隐藏控制台并绑定 Windows **Kill-On-Close Job Object**。
   - **最小化到托盘**：通过 Avalonia 原生 Win32 托盘图标隐藏主窗口，托管中的 Core 继续后台运行。
   - **关闭主窗口（未启用托盘驻留）或从托盘点击退出**：Desktop 先发送 `Ctrl+C` 优雅关闭自身拉起的 Core 进程（超时后结束进程树），再安全退出。如果连接的是外部独立运行或远程 Core，Desktop 绝不会越权终止对方进程。
3. **会话隔离与异步取消**：每次重连、切换地址或修改口令都会递增内部会话版本，立即取消旧会话在途 HTTP 请求与 SSE 订阅，避免旧页面请求在重连后污染当前配置状态。

---

## 桌面端自更新机制

Desktop 自身更新与 Core `/updates` 宿主更新相互独立。检查 `ShitBot-Team/ShitBotUltra-Desktop` 最新正式 Release 时，按当前架构（`x64`/`arm64`）与安装形式（`compact`/`standalone`）匹配唯一安装包，严格核对：
- 压缩包 SHA-256 摘要
- 包内 `bundle-manifest.json` 的每个文件字节数与独立 SHA-256

用户确认安装并退出后，更新助手等待原 Desktop 进程释放锁并核对文件列表，仅替换程序本身发布文件并保留回滚备份；你的配置、数据库、`secrets/`、插件与历史数据完全不受影响。
