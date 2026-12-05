# ShitBotUltra Desktop 计划与实现状态

更新日期：2026-12-05。以 `decacd4ca5190f8c0a595a097df5c16476327668` 为本轮基线，完成原生界面、自动连接、Core 管理表单及发行 / 更新流程的源码实现。按维护者要求未构建、测试或启动应用，不能把静态检查称为 Windows 运行验收。

## 组件边界

Desktop 采用 C# / .NET 10、WinUI 3 / XAML，通过 Core 管理 API 工作，不复制机器人、数据库或游戏业务。公共协议、身份与配置规则以 [Core](https://github.com/ShitBot-Team/ShitBotUltra) 维护的契约为准。具体源码与使用边界见 [Desktop 实现](docs/desktop-architecture.md)。

## 本轮完成

1. 新设置打开 Desktop 即启动或发现本地 Core，核对运行元数据并自动鉴权；高级手动连接用于外部实例。
2. 读取 Core 发布的实际 URL / PID / 实例 ID，支持动态端口；停止、重启及强制停止只针对自己启动的进程。
3. 重写原生工作台、分组导航、卡片布局、明暗主题和连接状态；缓存页面并保护未保存草稿，保留中英文与托盘行为。
4. 节点、OneBot / QQ 官方、路由、命令、任务、绑定和渲染均有专用表单，统一 ETag / 会话校验；保留配置原文和高级 JSON。
5. 补齐玩家 / 背包、绑定与无账号白名单、远程动作；完善插件授权、模板草稿预览与导入冲突处理。
6. Release 默认下载并校验 Core 最新正式发行，不编译 Core 源码；Debug 才使用最新源码。Compact 目录包与 Standalone 单 EXE分别覆盖轻量与自包含分发需求。
7. Desktop 独立 Release 检查、SHA-256 下载、完整 manifest 核对、安装 helper 交接、备份与失败回退；Core 宿主更新继续走其自身接口。
8. 管理请求绑定连接会话，SSE 有界重连与合并刷新，防止旧响应覆盖新连接。

## 后续验收与外部依赖

维护者需自行完成 Windows x64 / ARM64 构建、首次启动与自动登录、托盘、原生布局 / DPI、QQ / 游戏 / Chromium 联调及安装回退验收。本轮没有构建产物或运行结果。

默认 Release 打包需要 Core 仓库先发布符合 [发行资产契约](docs/windows-package.md) 的 Windows 宿主与校验 / 许可信息。2026-12-05 复核时尚无正式 Core Release，默认入口会明确报错，不偷偷拉源码代替。

离线配置事务仍保持禁用，不能绕过 Core 锁。Chromium 安装器、系统级安装 / 卸载与其他组件仓库不在本次交付中。后续实施以维护者具体授权为准。

## 公共文档

- [Core 总体规划](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/01-总体规划.md)
- [Core 协议配置与迁移](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/03-协议配置与迁移.md)
- [扩展接口与数据导入](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/docs/plan/06-扩展接口与数据导入.md)
- [公共 AGENTS.md](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/AGENTS.md) 与 [贡献指南](https://github.com/ShitBot-Team/ShitBotUltra/blob/main/CONTRIBUTING.md)

遵守本仓库 [AGPL-3.0-only LICENSE](LICENSE)。补丁由维护者自行应用与提交，本轮未创建提交、推送或 PR。
