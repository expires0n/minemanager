# Translations

English strings are the source keys. Turkish is built in (`Lang*.cs`), and every
user-visible string should go through `L.T("...")` or `L.F("...", args)`.

## Fix a string without rebuilding

Create `lang\tr.ini` beside `MineManager.exe`, or
`%LOCALAPPDATA%\MineManager\lang\tr.ini` (the LocalAppData file wins). The format
is one `English source=Turkish value` pair per line:

```ini
# Comments start with # or ;
Check for updates=Güncellemeleri denetle
Saved: {0}=Kaydedildi: {0}
```

- Blank lines and lines without `=` are ignored.
- `\n` and `\t` in either side become a newline/tab.
- Unknown keys are harmless; they simply never match.
- The override is loaded when the language changes; restart the app after editing.
- Values are inserted into `string.Format`, so keep placeholders such as `{0}`.

## Add a language

The current `L.SetLanguage` accepts `tr` and falls back to English. A new language
needs a code path, not just a file:

1. Add the code to `L.SetLanguage` and `AppSettings` validation.
2. Register a dictionary (or reuse `lang\<code>.ini` for the whole UI).
3. Add the language button on **Settings**.
4. Translate the catalog descriptions in `TweaksData`/`ConfigData` through keys,
   not hard-coded Turkish.
5. Run `Smoke.exe`; it currently renders English and Turkish, so extend the matrix.

## Rules

- Do not translate command names, registry paths, file names or PowerShell syntax.
- Keep the English key byte-for-byte identical to `L.T` call sites; a changed key
  silently falls back to English.
- Keep placeholders and their order.
- Prefer short labels; the custom controls clip rather than ellipsize in some rows.
- Avoid machine translation for safety text (Danger, Irreversible, restore point).
