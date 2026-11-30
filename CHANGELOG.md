# Changelog

All notable changes are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/). Until 1.0 every release is a beta, and a tag with a
pre-release suffix (`-beta`, `-rc`) is published as a GitHub pre-release.

> **MineManager is in public beta.** Every release is usable, but pages, catalogues and
> translations are still growing. See [ROADMAP.md](ROADMAP.md) for what comes next.

## [0.9.4] — 2026-11-30

Fourth beta. Six investigation tools, each with an exact per-item undo, plus new
entry points from the existing pages and full Turkish coverage.

### Added

- **Boot trust and support check** on Diagnostics — Secure Boot state, the 2023
  Secure Boot CA servicing record, OS support dates, BitLocker recovery readiness
  and TPM-WMI 1801/1808 evidence, with a plain-language summary.
- **Sleep and wake investigator** — kernel power requests, wake-armed and
  programmable devices, wake timers and recent Power-Troubleshooter events.
  Wake arming and SYSTEM request overrides are reversible; no process is killed.
- **Shell extension manager** from Startup — scans classic Explorer context-menu
  handlers in HKLM/HKCU and packaged verbs, resolves the CLSID server and publisher,
  writes the standard block list and restarts Explorer. Block/unblock is undoable.
- **Browser extension and policy audit** from Uninstaller — Chrome/Edge
  `ExtensionInstallForcelist` and `ExtensionSettings` policies, installed profile
  manifests, sensitive permissions, broad hosts, external installs and forced
  extensions. A single policy value or one `ExtensionSettings` entry is removed
  after a `.reg` backup, with exact undo; domain/MDM policy is called out.
- **Network override inspector** — hosts mappings, per-user WinINET proxies,
  WinHTTP, static DNS on DHCP adapters and NRPT rules. Each fix is per item and
  undoable; there is no blanket `netsh winsock reset`.
- **Trust exceptions audit** — Defender path/extension/process/IP exclusions and
  user Root/Disallowed certificate entries. Machine root CAs are counted but never
  bulk-removed. Removal uses a JSON/certificate backup and exact undo.
- **Eleven Diagnostics tool cards** in two columns at 760 px and wider, with
  auto-scroll on narrow windows.
- **Turkish translations** for all six tools and their dialogs.

### Changed

- Uninstaller links to the browser audit; Startup links to the shell-extension
  manager; Diagnostics links to all four new dialogs.
- The audit tools run scans in the background and keep the UI responsive.
- Shell block/unblock follows the hive where the block actually lives.
- `ExtensionSettings` removal edits only the selected extension and preserves
  the other policy entries.
- Sleep/wake hides `powercfg` permission errors instead of showing them as a
  fake blocker.

### Verification

- `build.bat`: 0 errors, 0 warnings.
- 13 test executables pass, including 18 browser-audit checks, 10 sleep/wake
  parser checks, 9 shell-extension round-trip checks and 8 trust-risk checks.
- Smoke render: 220 layouts (10 pages × 5 widths × 2 languages × 2 themes plus
  five dialogs × 2 languages × 2 themes).

## [0.9.3] — 2026-11-30

Third beta. A safety, correctness and platform pass over the whole app, plus a
read-only driver inventory and external translation overrides.

### Added

- **Persistent log** at `%LOCALAPPDATA%\MineManager\logs\MineManager.log` (4 MB rotation)
  for every run, tweak, restore and crash. The Settings page opens the folder.
- **Over-the-shoulder warning** when another interactive user is signed in, logged at startup.
- **Automatic restore point** before a batch that contains a Danger tweak (Settings can turn it off).
- **Boot delete queue** viewer on Recovery: shows pending file renames and can clear the queue.
- **Offline DISM source** picker (`sources\install.wim`/`.esd`) and a **Local source only** option;
  `RestoreHealth` receives `/Source` and `/LimitAccess` instead of silently reaching Windows Update.
- **Settings export/import** as a small INI file, validated key by key.
- **External translation overrides**: `lang\tr.ini` beside the EXE or under
  `%LOCALAPPDATA%\MineManager\lang\tr.ini`; no rebuild needed to correct a string.
- **Signed-driver inventory** in the Hardware report (60 devices, unsigned drivers marked).
- **Startup manager** — HKCU/HKLM Run, WoW64 Run, user/common Startup folders, reversible `StartupApproved` enable/disable.
- **Service manager** on the Startup page — searchable service inventory, start/stop, startup-type changes,
  protected-service guard and a startup-type undo record.
- **Disk space analyzer** — cancellable folder/file scan from any drive with the largest folders and files.
- **Cleanup profiles** — Safe, Standard and Deep presets with per-target profile metadata.
- **Store app removal** — per-user Appx/MSIX inventory with package details and guarded removal.
- **Command line mode** — `--help`, `--version`, `--list-tweaks`, `--list-clean`, `--list-startup`, `--export` and measured `--clean` with `--dry-run`/`--yes`.
- **Tweak search/filter**, danger and irreversible double confirmation, and an expanded dry-run preview.
- **Per-monitor DPI support** (PerMonitorV2 manifest, manual metrics, `OnDpiChanged`) and long-path awareness.
- **OpenSSH remove** and **Windows Update cache cleanup** config actions.

### Fixed

- PowerShell scripts now fail on native non-zero exits instead of reporting success.
- Protected script directory under `%ProgramData%` with an Administrators/SYSTEM-only ACL, UUID filenames
  and guaranteed deletion, closing the temp-script swap window.
- Executables are resolved from trusted roots; app-directory/PATH planting and bare names are rejected.
- DISM/SFC/CHKDSK no longer receive the 3600-second job timeout; Stop remains available.
- Output decoding uses the OEM code page for DISM/CHKDSK and UTF-16LE for SFC.
- Snapshot failure blocks apply instead of continuing without an undo file, and logs the reason.
- Snapshot and hardware files live under LocalAppData; sensitive hardware fields are salted hashes.
- OpenSSH install is reversible through the new remove action.
- Windows Update reset removes only stale `SoftwareDistribution.*`/`catroot2.*` folders.
- Child processes are terminated when the window closes or the app crashes.

### Changed

- README split into a short entry point plus focused docs; CI now builds and runs both test suites.
- Release workflow pins actions, generates notes from this changelog, supports Authenticode secrets
  and optional build provenance.

## [0.9.2] — 2026-11-25

Second beta. Adds the read-only **Diagnostics** page and a guided **Recovery** page, and turns the
repair "Finished" line into a report a non-expert can read. Safety work in cleanup, undo, uninstall
and feature installation rides along.

### Added

- **Diagnostics** — seven read-only checks in one page: system summary (Windows edition/build,
  uptime, free space, elevation), Restart Manager file/folder locks, Win32/HRESULT error decoder,
  `powercfg` battery capacity report, display-path measure/compare, local route lookup and a
  Windows event maintenance timeline.
- **Recovery** — one **Start all** button runs the documented order: DISM `CheckHealth` →
  `ScanHealth` → `RestoreHealth` → `sfc /scannow` → `chkdsk C: /scan`. Live log, Stop button and
  per-step state.
- **Recovery report** — after the run, a warning report gives every step one of six verdicts
  (Clean, Repaired, Issues found, Failed, Stopped, Unclear), the important log line and a restart
  note when needed. The same text stays in the summary strip and opens again from **Report**;
  **Copy log** copies the full log.
- **Hardware change tracking** — the next Hardware reading shows what changed since the previous
  one (value, appearance, missing item) instead of silently overwriting it.
- **Share-safe hardware report** — **Copy** and **Save TXT** preview the exact text first and can
  mask the computer name, user name, profile path, serials, IP and MAC addresses. Nothing is
  uploaded.
- **RAM impact card** — every clean records available memory before, right after and 30 seconds
  later, labelled as a system-wide change rather than memory "freed by MineManager".
- **Clean backup packages** in the Uninstaller deletes MineManager's own `.reg`/task-XML backup
  folders after an explicit confirmation.
- **What is using this file?** after a failed leftover delete, with Restart Manager naming the
  holder.
- **Wider leftover scan** — scheduled tasks, PATH entries, App Paths, ProgID, shell extensions,
  COM, firewall rules, compatibility layers and loose product files. Task XML and parent registry
  keys are backed up before deletion.

### Changed

- **Cleanup is scan-bound:** a file modified after the scan is left alone and counted, so what was
  measured and approved is what gets deleted.
- **Feature installs stay offline:** DISM now uses `/LimitAccess`, and `0x800F081F` explains that
  the payload is not on this machine instead of silently downloading gigabytes.
- **MSI handling:** exit 1618 (another installation) is retried after 15/30/60/60 s without killing
  the other process; exit 1641 stops the queue instead of starting the next uninstaller on a
  half-rebooted machine; MSI codes are only interpreted as MSI when `msiexec` was actually used.
- **Undo is conflict-checked:** a registry value that changed after MineManager wrote it is skipped
  and reported, never overwritten. The snapshot format is v2 and still reads v1.
- **Diagnostics layout** — compact cards instead of six tall empty placeholders. Two columns at
  760 px and wider, one column on narrow windows; only the console of the tool you ran expands.
  All six tools fit at 1100×720 without scrolling.
- **Themed inputs** — diagnostics text boxes and their native scroll bars now follow the light/dark
  palette instead of rendering as white boxes in the dark theme.
- **Honest repair counts** — Windows does not expose a reliable "N files repaired" number for SFC
  or DISM. The report names the repaired step and says so explicitly instead of inventing a count.
- `chkdsk` still runs with `/scan` only: no `/f`, no `/r`, no forced reboot.

### Fixed

- Unrecognised SFC/DISM output was silently treated as **Clean**; it is now **Unclear** and says
  that the result line was not recognised.
- DISM `CheckHealth`/`ScanHealth` reporting a repairable image is now **Issues found**, not
  **Repaired**. Only `RestoreHealth` success is a repair.
- The file-lock result no longer leaves the old "Checking…" line above the report.
- A recovery run started without elevation now recognises the SFC "must be an administrator"
  message instead of reporting an unknown result.
- A recovery run stopped early marks the remaining steps **Stopped** instead of leaving them
  **Waiting** forever.
- Light-theme transitions no longer force the global dark control theme onto native text boxes.
- Cleanup counts only the files it actually deleted; failures stay in the error count.

### Verification

- `build.bat`: 0 errors, 0 warnings.
- Smoke render: 180 layouts (9 pages × 5 widths × 2 languages × 2 themes).
- Recovery parser self-check: clean/repaired/issues/failed/stopped/unknown, English + Turkish,
  SFC UTF-16 and DISM/CHKDSK OEM encodings.

## [0.9.1] — 2026-11-24

First bugfix release, from the first user report. Reported by **Kyotor** — thanks for the
report and the detailed description.

### Fixed

- **Config page** — after a fix or feature job finished, every button on the page stayed
  disabled and only Cancel remained visible (the busy state was restored instead of cleared).
  The page is interactive again as soon as the job ends, and the job guard is now released
  even if a step fails unexpectedly.
- **Closing during a job** — the Windows tools a job started (chkdsk, sfc, DISM, …) are now
  stopped together with the window instead of running invisibly in the background and breaking
  later actions until the next reboot. The "Windows Update - Reset" service restore still
  finishes while closing, so the update services are never left stopped.

## [0.9.0] — 2026-11-22

First public beta. Single portable EXE, no installer, no runtime downloads.

### Added

- **Cleanup** — 13 categories (user/Windows temp, Windows Update cache, Delivery Optimization,
  Prefetch, Recycle Bin, browser caches for 8 browsers, WER reports, crash dumps, Windows logs,
  thumbnail cache, INetCache, setup leftovers), per-category size and file count, in-use files
  scheduled for deletion on next boot.
- **RAM** — live usage readout, Quick Free (`EmptyWorkingSet`) and Deep Clean (standby/modified
  page lists via `NtSetSystemInformation`), top-15 consumers and an activity log.
- **Uninstaller** — registry union (HKLM 64-bit, `WOW6432Node`, HKCU), search, system/update
  hiding, detected installer family (MSI, Inno, NSIS, InstallShield, SdbInst, PowerShell),
  sequential batch removal queue, quiet uninstall behind an explicit confirmation, leftover
  scan, invalid-entry detection with `reg export` backup, CSV export.
- **Tweaks** — 67 tweaks (18 essential, 22 advanced, 25 preferences, 2 performance plans) with
  background state probing, plan preview, pre-write value snapshot, reverse rollback and
  post-write verification.
- **Config** — 9 Windows features, 6 fixes, 14 legacy panels, PowerShell profile and OpenSSH
  remote access; DISM/feature state detection and per-step logging.
- **Hardware** — 8 sections (CPU, motherboard/BIOS, memory modules, GPU, storage, OS, network,
  other) with copy and TXT export.
- **Settings** — English/Turkish, light/dark graphite Aero, applied instantly.
- **Safety** — registry deletions exported first, `requireAdministrator` manifest, single job
  guard, confirmation dialogs for irreversible actions, no telemetry and no updater.
- **Portable packaging** — `MineManager-<version>-portable.zip` in every GitHub release.

### Known limits

- UWP/Microsoft Store apps are not listed.
- Silent uninstall commands are generated only for MSI, Inno Setup and NSIS.
- Browser caches can only be removed while the browsers are closed.
- Windows 7 runs the Aero theme, but only registry-based features are meaningful there.

[0.9.2]: https://github.com/expires0n/minemanager/releases/tag/v0.9.2-beta
[0.9.1]: https://github.com/expires0n/minemanager/releases/tag/v0.9.1
[0.9.0]: https://github.com/expires0n/minemanager/releases/tag/v0.9.0