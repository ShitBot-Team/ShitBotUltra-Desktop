# Desktop languages

Desktop supports English, Simplified Chinese and the Windows display-language default. Choose a language in Settings and save preferences to keep it for the next launch. Changes are previewed immediately; discarding the unsaved preferences restores the saved choice. Existing preferences that do not contain a language setting follow Windows.

Desktop-owned labels, dialogs and common status/error messages use the shared localization catalog. Dynamic identifiers and paths are preserved. Core responses, logs, release notes, system errors, JSON/YAML and user-supplied data are shown as returned and may have a different language. Desktop does not change Core or WebUI language settings.

The catalog is split into modular partial dictionaries (`Pages`, `Messages`, `Design`, `Lifecycle`, `Sections`, `Workflows`, `Updates` plus shared entries) and merged lazily into a single `FrozenDictionary<string, string>` with source-generated `[GeneratedRegex]` dynamic formatters for fast UI lookup. Feature catalogs do not use competing static constructors. New native configuration editors, player / binding pages and update dialogs use the same lookup. The language setting is independent of the light / dark theme toggle.

For an additional Desktop language, add its stable language value and name to the Settings selector, normalize the value in `LocalizationService`, and provide corresponding catalog entries and dynamic message formatting. Keep stored values and filter keys language independent, and preserve placeholders and any user or server data in translations.
