# 界面语言说明

桌面端支持简体中文、英文和跟随 Windows 系统语言。在 Settings 中切换后会立即预览效果，保存后下次启动生效，放弃修改则恢复之前保存的选择。旧配置没有语言项时默认跟随系统语言。

语言设置独立于浅色/深色主题，也不会改动 Core 或 WebUI 的语言。桌面端自己的界面文案、弹窗和常见状态提示会随语言切换；Core 返回的原始报错、日志、更新说明、JSON/YAML 和用户输入内容保持原样。

## 新增语言

词条按模块拆分为 `Pages`、`Messages`、`Design`、`Lifecycle`、`Sections`、`Workflows`、`Updates` 等字典，运行时合并为 `FrozenDictionary<string, string>` 并配合源生成正则格式化动态消息。

添加新语言时，在设置下拉框中加入稳定代号和显示名，在 `LocalizationService` 中处理归一化，然后补齐词条和动态文案格式。注意保持存储值和筛选键与语言无关，保留占位符及用户/服务器原始数据。
