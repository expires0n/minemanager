# Verification

This page describes what the repository actually checks. It is not a claim that
every Windows build or every third-party uninstaller was tested.

## Automated in CI

`.github/workflows/ci.yml` runs on `windows-latest` for pushes to `main`, pull
requests and manual dispatches:

1. `build.bat` compiles `dist\MineManager.exe` with the in-box C# 5 compiler.
2. `tools\build-tests.ps1` builds the smoke, parser, path, startup, disk-analyzer, service and language test executables.
3. `RecoveryReportTest.exe` checks DISM/SFC/CHKDSK verdict parsing, Turkish
   variants, cancellation/timeout handling and output encodings (SFC UTF-16LE,
   DISM/CHKDSK OEM code page).
4. `PathSafetyTest.exe` checks trusted-root resolution, rejection of an EXE in the
   app folder, and (only when elevated) PowerShell native/error exit codes.
5. `StartupTest.exe` round-trips a real HKCU Run entry through `StartupApproved`.
6. `DiskAnalyzerTest.exe` checks aggregation, ordering and cancellation.
7. `ServicesTest.exe` reads the service database and proves the protected-service guard.
8. `LangOverrideTest.exe` proves UTF-8 `lang\tr.ini` overrides and English fallback.
9. `Smoke.exe` renders all 10 pages in English and Turkish, light/dark themes and
   five widths (1600/1100/940/620/320 px) — 200 PNGs.
10. Screenshots are uploaded even when the render fails.

## Manual checks performed for 0.9.3

- Build exit 0, `MineManager.exe` under 1 MB, `.config` present.
- Recovery parser suite: all checks passed on a Turkish Windows host
  (OEM 437 in the test culture, UTF-8 console 65001 deliberately overridden).
- UI smoke: 200 files, no missing page, no clipped command bar after the
  Recovery docking fix.
- Settings export/import round-trip with unknown keys ignored.
- `PathSafetyTest` passes: a bare `cmd.exe` resolves under System32 and an EXE
  copied beside the test binary is rejected.
- The PowerShell exit checks are skipped on a non-elevated developer shell; CI runs
  them as administrator.

## Not covered

- Real DISM/SFC/CHKDSK runs (they need elevation, time and can change the OS).
- Real uninstallers for every vendor; silent switches are best-effort.
- High-contrast themes, Narrator/NVDA walkthroughs and every DPI scale.
- ARM64 native execution (x64 emulation only).
- SmartScreen reputation; unsigned builds will warn.

## Reproduce locally

```bat
build.bat
powershell -ExecutionPolicy Bypass -File tools\build-tests.ps1
dist\tests\RecoveryReportTest.exe
dist\tests\PathSafetyTest.exe
dist\tests\StartupTest.exe
dist\tests\DiskAnalyzerTest.exe
dist\tests\ServicesTest.exe
dist\tests\LangOverrideTest.exe
dist\tests\Smoke.exe dist\shots
```

Inspect `dist\shots` for the generated matrix. A blank page, missing button or
clipped label is a regression even when the process exits 0.
