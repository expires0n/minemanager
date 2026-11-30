# Safety model

MineManager is an elevated maintenance tool, not a security boundary. This page
states what it protects, how undo works, and what can still go wrong.

## Trust boundaries

| Boundary | Control |
| --- | --- |
| Child executables | `Paths.Resolve` accepts rooted paths under Windows/System32/Sysnative, or a rooted path from the machine `PATH`. Bare names, the app folder and user-writable directories are rejected. |
| PowerShell helpers | Generated `.ps1` files live in `%ProgramData%\MineManager\run`, whose ACL is replaced with Administrators + SYSTEM full control. Names use a random UUID, the file is deleted in `finally`. |
| Command execution | `$ErrorActionPreference='Stop'`, `try/catch` exits 1, and `$LASTEXITCODE` is checked after the script. Native failures do not become success. |
| Downloads | No silent download or execution. Installer links open the vendor page or use a documented URL. |
| Output decoding | SFC is UTF-16LE; DISM and CHKDSK use `GetOEMCP()`, not the UTF-8 console code page. |
| Long operations | Every job has a Stop flag. DISM/SFC/CHKDSK have no fixed deadline; `taskkill /T /F` stops the tree on Stop or window close. |

## Undo and snapshots

Registry, service and scheduled-task changes write a TSV snapshot before the first
change. If the snapshot cannot be written, the batch stops; it does not continue
without a recovery path. The snapshot contains the previous value, type, service
start mode or task XML path.

- Primary snapshot: `%LOCALAPPDATA%\MineManager\MineManager.undo.tsv`.
- Restore reads the snapshot and writes the previous state back.
- A tweak without a working undo must set `Irreversible = true`; the UI shows a
  second confirmation and the log records it.
- Cleanup deletions are not registry snapshots. Files are deleted only under the
  documented cleanup roots; a failed delete is queued only for IO errors 32/33.

## Audit tools

The boot-trust, sleep/wake, shell-extension, browser-policy, network-override and
trust-exception dialogs read broadly but write only when one row is selected and
the confirmation names that exact target. Each write has its own TSV undo record
under `%LOCALAPPDATA%\MineManager` (`boot` checks are read-only):

- **Sleep/wake** — `powercfg /requestsoverride` and wake arming; the previous
  per-request/per-device state is restored, not a comma-separated approximation.
- **Shell extensions** — writes only the standard per-user/machine
  `Shell Extensions\Blocked` list, then optionally restarts Explorer. The original
  block value and hive are recorded.
- **Browser policy** — removes one value or one `ExtensionSettings` key after a
  `.reg` export; it does not delete the whole policy key. Domain-joined/MDM
  machines are marked because a domain policy can restore the value.
- **Network** — hosts lines, per-user WinINET, WinHTTP, per-adapter static DNS and
  NRPT are changed per item. There is no blanket `netsh winsock reset`.
- **Trust exceptions** — Defender exclusions and user Root/Disallowed
  certificates can be removed individually with a JSON/certificate backup. Machine
  root CAs are counted only and are never bulk-removed.

If the undo record cannot be appended, the change is rolled back where the
operation allows it; otherwise the error is shown and the change is not reported
as successful.

## Restore points

A batch containing at least one `Danger` tweak asks System Restore for a checkpoint
(`SRSetRestorePointW`, `MODIFY_SETTINGS`). Settings can disable this. If System
Restore is disabled by policy or the call fails, the batch continues only after the
UI and log say that no checkpoint exists. A restore point is not a backup: it does
not protect personal files, and Windows may discard it under disk pressure.

## Reboot queue

Deletes that need a reboot are written to
`HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\PendingFileRenameOperations`.
Recovery lists every entry and can clear the queue. MineManager never reboots
silently; a restart is always a user action.

## Logging and privacy

`%LOCALAPPDATA%\MineManager\logs\MineManager.log` records runs, exit codes, tweak
ids and errors, and rotates to `.log.1` at 4 MB. It is local only.

Hardware snapshots and reports mask computer/user names, profile paths, serials, IP
and MAC addresses when the share-safe option is on. The stored hardware snapshot
hashes sensitive fields with a machine/user-derived salt; diffs do not reveal the raw value.

## Over-the-shoulder sessions

Terminal Services is queried for other interactive sessions. If another user is
signed in, a warning is shown and logged. This is a warning, not a lock: a remote
user can still change settings while an elevated batch runs.

## What is not protected

- A compromised administrator account or a malicious DLL already loaded into the
  process.
- Kernel/driver bugs, firmware updates and vendor installers started by the user.
- Data loss from a third-party uninstaller or from choosing an irreversible tweak.
- System Restore being disabled, out of space or purged by Windows.
- Screen readers: custom WinForms controls expose names/roles, but coverage is not
  equivalent to native Win32/UIA controls.

## Reporting

See [SECURITY.md](../SECURITY.md). Remove personal data from logs before sharing.
