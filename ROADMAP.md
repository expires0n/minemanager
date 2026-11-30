# Roadmap

MineManager is a **beta** project: the current build is usable, but the tool will keep growing in
breadth and depth. This file is the public plan — items move, and nothing here is a promise of a
date. Issues and pull requests that match the list are welcome.

Status legend: **Next** → planned for the upcoming beta · **Later** → after 1.0 · **Idea** →
under evaluation.

## Next

| Item | Notes |
|---|---|
| **More locales** | German, Spanish and Dutch UI packs on top of English/Turkish, with a translator-friendly key file. |
| **Better leftover matching** | Widen heuristic coverage (Windows Installer cache, `ProgramData` rules) while keeping the manual review step. |
| **Signed builds** | Sign the portable EXE and the zip so SmartScreen warnings can be reduced. |
| **Scheduled cleanup** | Explicit opt-in Task Scheduler job that calls the existing `--clean` mode; no background agent. |

## Later

| Item | Notes |
|---|---|
| **Treemap view** | Visualise the existing disk-analyzer data; jump to a folder and select files safely. |
| **Windows Update cleanup tools** | Component store analysis (`DISM /AnalyzeComponentStore`) and guided cleanup. |
| **Driver update lookup** | Installed inventory already ships; online update matching needs a trusted source. |
| **ARM64 build** | Separate binary for Windows on ARM. |
| **Automated UI regression suite** | Grow `tests/Smoke.cs` into a repeatable render-diff check in CI. |
| **Per-tweak documentation** | Short help pages linked from the info dialog. |

## Idea / evaluating

- Optional, manual update check (no background updater, no telemetry).
- Move from `sc.exe` to native service APIs for richer failure details.
- Store/MSIX dependency checks before package removal.

## Not planned

- Telemetry, analytics or crash reporting.
- Installers, services or background agents.
- Runtime downloads of third-party binaries (Sysinternals, O&O ShutUp10++, etc.).
- Silent, unattended removal of programs without an explicit confirmation dialog.

---

# Yol haritası (Türkçe özet)

MineManager bir **beta** projedir: bugünkü sürüm kullanılabilir, ancak araç genişlemeye devam
edecek. Bu dosya herkese açık plandır; maddeler değişebilir ve hiçbiri tarih taahhüdü değildir.

**Sıradaki:** yeni diller (Almanca, İspanyolca, Hollandaca), kalıntı eşleştirmesinin genişletilmesi,
imzalı derlemeler ve açık rıza ile zamanlanmış temizlik.

**Sonrası:** disk analizinde treemap, Windows Update bileşen deposu temizliği, çevrimiçi sürücü
güncellemesi, ARM64 derlemesi, otomatik UI regresyon testleri ve tweak başına belge.

**Planlanmayan:** telemetri, arka plan ajanı/güncelleyici, çalışma anında üçüncü taraf ikili indirme
ve onay istemeden sessiz program kaldırma.
