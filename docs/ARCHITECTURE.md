# Architecture

## Shape

One WinForms process, one EXE, .NET Framework 4.8, C# 5. There is no service,
installer, updater or background agent. `build.bat` calls the in-box
`csc.exe` and embeds the icon, logo and manifest.

```
Program.Main
  Dpi.ResetFromSystem()       manual metrics, AutoScaleMode=None
  AppSettings.Load()          INI: language, theme, restore-point preference
  AppLog.Init()               LocalAppData log, 4 MB rotation
  Cli.Run(args)               optional headless commands, then exit
  SecurityContext             other interactive sessions?
  Aero.SetDark / DarkMode      custom theme + native dark mode
  MainForm                    10 pages, custom nav/command bar/status bar
```

## UI layer

`Aero*` controls are owner-drawn: buttons, check boxes, search box, progress,
cards, navigation, command bar, status bar and console. `AeroGridView` wraps
`DataGridView` for detail tables. Every pixel metric goes through `Dpi.Scale`;
`MainForm.OnDpiChanged` rescales the window. The manifest opts into PerMonitorV2
and `app.config` sets the WinForms DPI mode.

Pages are `UserControl`s added to a host panel. Long lists use manual scroll
positions rather than auto-scroll, so each page implements `Layout` and
`OnMouseWheel` consistently.

## Engines

| File | Responsibility |
| --- | --- |
| `ProcRunner` | Process start, output decoding, timeouts, cancellation, live-process tracking, protected PowerShell, `taskkill /T /F`. |
| `TweakEngine` | Preview, snapshot, apply, undo, restore point, danger/irreversible gates. |
| `TweaksData` | The 67-entry catalogue. Each entry has id, group, description, script, optional undo. |
| `ConfigEngine` | Feature/service/panel/remote actions, OpenSSH install/remove, update-cache cleanup. |
| `Uninstaller` | Registry inventory, installer-kind detection, silent args, leftover scan, backup packages. |
| `StartupScanner` | Run keys, Startup folders, `StartupApproved` read/write. |
| `Services` | WMI service inventory, protected-service guard, start/stop and startup-type changes with an undo record. |
| `DiskAnalyzer` | Folder/file aggregation, top folders, largest files, cancellation. |
| `StoreApps` | Current-user Appx/MSIX inventory and removal through a protected PowerShell script. |
| `Cli` | `--help`, `--version`, `--list-*`, `--export`, `--clean` with profiles and dry-run. |
| `Hardware` | WMI sections, signed drivers, diffing, masking. |
| `Diagnostics` | Read-only checks; no machine changes. |
| `BootTrust` | Secure Boot/2023 CA/BitLocker/OS-support checks and TPM-WMI evidence. |
| `SleepWake` | `powercfg /requests`, wake-armed devices, timers, Power-Troubleshooter events; exact wake/request undo. |
| `ShellExt` | Explorer context-menu handlers, CLSID servers and the per-user/machine block list. |
| `BrowserAudit` | Chrome/Edge policies (`ExtensionInstallForcelist`, `ExtensionSettings`), profiles and external extensions. |
| `NetAudit` | Hosts, WinINET, WinHTTP, static DNS and NRPT overrides with per-item undo. |
| `TrustAudit` | Defender exclusions and user certificate stores; machine roots are read-only. |
| `RecoveryTools` / `RecoveryReport` | DISM/SFC/CHKDSK execution and verdict parsing. |
| `PendingFiles` | Reboot delete queue read/write. |
| `RestorePoint` | `SRSetRestorePointW` with a PowerShell fallback. |
| `Paths` / `FileTools` | Trusted executable resolution and safe deletes. |

## Data flow

```
catalog/tweak -> Preview() -> confirm -> Snapshot() -> restore point? -> apply
                                      | fail
                                      +--> abort, log, no change

installed apps -> Uninstaller.Scan -> queue -> silent/interactive -> leftovers
Store/MSIX -> Appx inventory -> per-package removal -> re-list
disk root -> DiskAnalyzer -> folders + largest files -> optional cleanup
services WMI -> selected service -> sc start/stop/config -> undo TSV
hardware WMI -> sections -> diff vs LocalAppData snapshot -> masked report
boot/power/extension/policy/network/trust audit -> report rows -> per-item backup -> exact undo
```

## C# 5 constraints

The compiler is `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
(C# 5). Consequences:

- no `async`/`await`, string interpolation, null-conditional operators, tuples,
  expression-bodied members or pattern matching;
- no `Process.Kill(true)`; the tree is killed with `taskkill /T /F`;
- no SDK-style project, NuGet, analyzers or source generators;
- delegates and explicit `try/finally` replace modern convenience APIs.

## Build and packaging

- `build.bat` compiles `/target:winexe /platform:anycpu /codepage:65001` and copies
  `src\app.config` to `dist\MineManager.exe.config`.
- `packaging\make-portable.ps1` produces the zip (EXE, `.exe.config`, docs); `-SkipBuild`
  packages an existing binary. The release workflow builds, optionally signs the EXE
  with `SIGN_PFX_BASE64`/`SIGN_PFX_PASSWORD`, then packages so the zip contains the
  signed binary. It also generates notes from `CHANGELOG.md`, attests and publishes
  a pre-release.
- `tools\build-tests.ps1` builds `Smoke.exe` (offscreen UI renders), the
  recovery parser, path-safety, startup, disk-analyzer, service, boot-trust,
  sleep/wake, shell-extension, browser-audit, network-audit and trust-audit tests.

## Why not a modern stack

A self-contained .NET 8 single-file build is tens of megabytes, needs a runtime
download or trimming, and changes the deployment story. The current ceiling is
accepted deliberately: one small EXE that runs on a clean Windows 10/11 machine.
