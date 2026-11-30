# Contributing

Thanks for helping. MineManager is a portable, single-EXE Windows tool, so the
build constraints are part of the product.

## Build and test

Requirements: Windows 10/11, .NET Framework 4.8 (in-box on supported Windows),
and the in-box C# compiler. No NuGet, SDK-style project or Visual Studio is needed.

```bat
build.bat
powershell -ExecutionPolicy Bypass -File tools\build-tests.ps1
dist\tests\RecoveryReportTest.exe
dist\tests\Smoke.exe dist\shots
```

`build.bat` writes `dist\MineManager.exe` and its `.config`. The smoke test renders
every page in English/Turkish, light/dark and two widths, then writes PNGs.

## Code rules

- **C# 5 only** (the in-box `csc.exe`): no `async`, string interpolation, expression-bodied
  members, tuples, pattern matching or `Process.Kill(true)`.
- Keep the app a single EXE. Do not add DLLs or NuGet packages.
- Use `ProcRunner` for child processes and `Paths.Resolve` for executable paths; never
  pass a bare executable name to `Process.Start`.
- PowerShell goes through `ProcRunner.RunPowerShell`; it stops on errors and checks
  native exit codes.
- Scale every new pixel metric with `Dpi.Scale(...)`; `AutoScaleMode` is `None`.
- Put user-visible English strings through `L.T(...)` and add the Turkish entry in the
  matching `Lang*.cs` file. Community corrections can go in `lang\tr.ini` instead.
- Long operations need a Stop path and must call `ProcRunner.TryBeginJob`/`EndJob`.

## Tweaks and config actions

A tweak must be safe to preview and reverse:

- `UndoScript` is required unless the change is genuinely irreversible; then set
  `Irreversible = true` and explain it in the description.
- Set `Danger = true` for anything that changes security, updates, drivers, boot or
  personal data. Danger batches create a restore point first.
- Prefer documented registry values or `dism`/`sc` commands over undocumented binaries.
- Do not disable Defender, Windows Update or BitLocker by default.

## Pull requests

1. Keep the change focused and describe the user-visible effect.
2. Run both test executables and attach the relevant screenshot when the UI changed.
3. Update `CHANGELOG.md` under `[Unreleased]`.
4. Never commit `dist/`, logs, hardware snapshots, `.reg` backups or signing secrets.

By contributing you agree that your contribution is licensed under the MIT licence
in `LICENSE`.