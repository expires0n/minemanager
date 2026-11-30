# MineManager

[![CI](https://github.com/expires0n/minemanager/actions/workflows/ci.yml/badge.svg)](https://github.com/expires0n/minemanager/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/expires0n/minemanager?include_prereleases)](https://github.com/expires0n/minemanager/releases)
[![Licence: MIT](https://img.shields.io/badge/licence-MIT-blue.svg)](LICENSE)

A portable Windows maintenance tool in **one signed-ready EXE**: cleanup, RAM
working-set trim, an uninstaller with leftover scan, a reviewed tweak catalogue,
config actions, hardware and driver inventory, diagnostics, guided system-file
repair, and settings. No installer, no background service, no telemetry.

> MineManager is an independent project. It is not affiliated with Microsoft,
> WinUtil, or any hardware vendor. It changes machine-wide settings while elevated;
> read [docs/SAFETY.md](docs/SAFETY.md) before using it on a production machine.

**English** · [Türkçe](#türkçe)

## Download

1. Open [Releases](https://github.com/expires0n/minemanager/releases).
2. Download `MineManager-<version>-portable.zip` and `SHA256SUMS.txt`.
3. Verify the zip:

```powershell
Get-FileHash .\MineManager-*-portable.zip -Algorithm SHA256
```

4. Extract anywhere and run `MineManager.exe`; accept the UAC prompt.

Builds are unsigned unless the release notes say otherwise, so SmartScreen may
show "Windows protected your PC". Do not bypass that warning for a file whose
checksum you have not verified.

## Requirements

- Windows 10 22H2 or Windows 11 (x64; ARM64 runs the x64 build under emulation).
- .NET Framework 4.8 (in-box on supported Windows).
- Administrator rights. Some actions (DISM, SFC, services, machine registry) need them.
- An internet connection only for Windows Update/DISM source fallback and optional downloads.

## What it does

| Page | Purpose |
| --- | --- |
| **Cleanup** | Temp files, browser caches, update leftovers, Recycle Bin, WinSxS cleanup, with per-item selection, Safe/Standard/Deep profiles, a dry-run size estimate and a disk space analyzer. |
| **RAM** | Trims working sets after confirmation and reports before/after/30-second available memory without claiming "freed" memory. |
| **Uninstaller** | Installed programs, MSI/Inno/NSIS detection, silent and interactive uninstall, leftover scan, backup-package cleanup, a separate per-user Store/MSIX app list, and a Chrome/Edge extension and policy audit. |
| **Tweaks** | 67 reviewed tweaks with search/filter, dry-run preview, UndoScript, danger and irreversible confirmation, TSV snapshot and automatic restore point for danger batches. |
| **Config** | Windows features, services, OpenSSH install **and removal**, Windows Update cache cleanup, system restore, and guarded repair actions. |
| **Startup** | Run keys and user/common Startup folders, Windows `StartupApproved` state, reversible enable/disable, a service inventory, and a reversible Explorer context-menu handler list with block/unblock and undo. |
| **Hardware** | CPU, board/BIOS, RAM, GPU, disks, OS, signed drivers and network; change tracking; share-safe copy/save with masking. |
| **Diagnostics** | System summary, file locks, error decoder, battery, display paths, routes, update timeline, boot trust (Secure Boot, 2023 CA, BitLocker, OS support), sleep/wake blockers, Chrome/Edge extensions and policies, hosts/proxy/DNS/NRPT overrides, and Defender/certificate trust exceptions. Findings can be fixed per item with an exact undo; machine root CAs are never bulk-removed. |
| **Recovery** | DISM CheckHealth → ScanHealth → RestoreHealth → `sfc /scannow` → `chkdsk /scan`, with offline source, local-only mode, live log and a plain-language report. |
| **Settings** | Language, theme, restore-point preference, log folder, settings export/import. |

## Safety model

- **Preview before apply.** Every tweak shows the exact script and whether an undo exists.
- **Undo is part of the catalogue.** A change without a working undo is marked **Irreversible** and needs a second confirmation.
- **Snapshot failure blocks registry/service/task changes.** No snapshot, no apply.
- **Danger batches create a restore point first** (best effort; the UI says when System Restore is unavailable).
- **No executable planting.** Bare names and executables in the app folder or `PATH` are rejected; trusted Windows roots are used.
- **Protected helper scripts.** Generated PowerShell lives in an Administrators/SYSTEM-only directory with random names and is deleted afterwards.
- **No silent reboot.** Pending file deletes are shown on Recovery and can be cleared.
- **Per-item audit fixes.** Policy values, hosts lines, proxies, DNS, wake arming, Defender exclusions and certificates are backed up before a change and restored from an exact undo record; there is no blanket `netsh winsock reset` or bulk certificate removal.
- **Persistent audit log.** `%LOCALAPPDATA%\MineManager\logs\MineManager.log`, rotated at 4 MB.

Full threat model and limits: [docs/SAFETY.md](docs/SAFETY.md).

## Command line

MineManager is a single elevated executable, so run these from an elevated terminal.

```bat
MineManager.exe --help
MineManager.exe --version
MineManager.exe --list-tweaks
MineManager.exe --list-clean
MineManager.exe --list-startup
MineManager.exe --export hardware.tsv
MineManager.exe --clean safe --dry-run
MineManager.exe --clean standard --yes
```

`--clean` without `--yes` only prints what would be deleted. `--dry-run` measures the selected profile without touching files.

## Build

No Visual Studio project, NuGet feed or SDK is required. The in-box compiler
(C# 5) builds the single EXE:

```bat
build.bat
```

Output: `dist\MineManager.exe` plus `dist\MineManager.exe.config`. The manifest
requests administrator rights, PerMonitorV2 DPI, long paths and UTF-8. CI treats a
non-zero compiler exit as a failure and uploads the screenshots when a render fails.

Run the tests:

```bat
powershell -ExecutionPolicy Bypass -File tools\build-tests.ps1
dist\tests\RecoveryReportTest.exe
dist\tests\PathSafetyTest.exe
dist\tests\StartupTest.exe
dist\tests\DiskAnalyzerTest.exe
dist\tests\ServicesTest.exe
dist\tests\LangOverrideTest.exe
dist\tests\BootTrustTest.exe
dist\tests\SleepWakeTest.exe
dist\tests\ShellExtTest.exe
dist\tests\BrowserAuditTest.exe
dist\tests\NetAuditTest.exe
dist\tests\TrustAuditTest.exe
dist\tests\Smoke.exe dist\shots
```

CI (`.github/workflows/ci.yml`) builds the EXE, runs all 13 test executables and
renders 220 UI screenshots: 10 pages × 5 widths × light/dark × 2 languages, plus
the five audit dialogs × light/dark × 2 languages.

## Data locations

| Data | Path |
| --- | --- |
| Settings | `MineManager.ini` beside the EXE; fallback `%APPDATA%\MineManager\settings.ini` |
| Log | `%LOCALAPPDATA%\MineManager\logs\MineManager.log` |
| Undo snapshot | `%LOCALAPPDATA%\MineManager\MineManager.undo.tsv` |
| Hardware snapshot | `%LOCALAPPDATA%\MineManager\hardware.tsv` (sensitive fields hashed) |
| Registry/task backups | `%LOCALAPPDATA%\MineManager\backups` |
| Translation override | `lang\tr.ini` beside the EXE or `%LOCALAPPDATA%\MineManager\lang\tr.ini` |
| Audit undo records | `sleep-undo.tsv`, `shell-ext-undo.tsv`, `browser-policy-undo.tsv`, `network-undo.tsv`, `trust-undo.tsv` under `%LOCALAPPDATA%\MineManager` |

Nothing is uploaded. Uninstalling means deleting the EXE and, if you want, the
`%LOCALAPPDATA%\MineManager` folder.

## Documentation

- [SAFETY.md](docs/SAFETY.md) — threat model, undo, restore points, what is not covered.
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — process model, C# 5 constraints, data flow.
- [VERIFICATION.md](docs/VERIFICATION.md) — what the tests actually prove.
- [TRANSLATIONS.md](docs/TRANSLATIONS.md) — external overrides and adding a language.
- [CHANGELOG.md](CHANGELOG.md) · [ROADMAP.md](ROADMAP.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md)

## Known limits

- Not a sandbox or a security boundary. It runs elevated and can change the machine.
- System Restore may be disabled by policy; the app reports that instead of promising a rollback.
- DISM `/RestoreHealth` can still need Windows Update when no local source is selected.
- x64 build on ARM64 uses emulation; there is no native ARM64 binary yet.
- Installer detection cannot cover every custom uninstaller; **Open in Settings** remains available.
- The UI is custom-painted WinForms, not a native accessibility tree; keyboard navigation and accessible names are provided, but screen-reader coverage is not complete.

## Licence

MIT — see [LICENSE](LICENSE). Third-party sources and notices: [NOTICE](NOTICE).

---

# Türkçe

**Tek EXE'lik taşınabilir Windows bakım aracı:** temizlik, RAM çalışma kümesi
trim, kaldırıcı ve artık taraması, gözden geçirilmiş tweak kataloğu, yapılandırma
işlemleri, donanım/sürücü envanteri, tanılama, rehberli sistem dosyası onarımı ve
ayarlar. Kurulum, arka plan servisi ve telemetri yok.

> MineManager bağımsız bir projedir; Microsoft, WinUtil veya herhangi bir donanım
> üreticisiyle bağlantılı değildir. Yönetici olarak makine genelinde ayar değiştirir;
> üretim makinesinde kullanmadan önce [docs/SAFETY.md](docs/SAFETY.md) okuyun.

## İndirme

1. [Sürümler](https://github.com/expires0n/minemanager/releases) sayfasını açın.
2. `MineManager-<sürüm>-portable.zip` ve `SHA256SUMS.txt` dosyalarını indirin.
3. ZIP'in SHA-256 özetini doğrulayın:

```powershell
Get-FileHash .\MineManager-*-portable.zip -Algorithm SHA256
```

4. Klasöre çıkarıp `MineManager.exe` dosyasını çalıştırın; UAC istemini onaylayın.

Yayınlar imzasızsa SmartScreen "Windows kişisel bilgisayarınızı korudu" uyarısı
gösterebilir. Özetini doğrulamadığınız bir dosyada bu uyarıyı atlamayın.

## Gereksinimler

- Windows 10 22H2 veya Windows 11 (x64; ARM64'te x64 sürümü öykünmeyle çalışır).
- .NET Framework 4.8 (desteklenen Windows'ta hazır).
- Yönetici hakları.
- İnternet yalnızca Windows Update/DISM kaynağı ve isteğe bağlı indirmeler için gerekir.

## Sayfalar

| Sayfa | İşlev |
| --- | --- |
| **Temizlik** | Geçici dosyalar, tarayıcı önbellekleri, güncelleme artıkları, Geri Dönüşüm Kutusu, WinSxS; seçimli, Güvenli/Standart/Derin profilli, kuru çalıştırma tahminli ve disk alanı analizli. |
| **RAM** | Onaydan sonra çalışma kümelerini trim eder; önce/sonra/30 saniye sonra kullanılabilir belleği "serbest bırakıldı" demeden raporlar. |
| **Kaldırıcı** | Kurulu programlar, MSI/Inno/NSIS algılama, sessiz/etkileşimli kaldırma, artık taraması, yedek temizliği, ayrı kullanıcı bazlı Store/MSIX listesi ve Chrome/Edge uzantı/ilke denetimi. |
| **Tweaks** | 67 incelenmiş tweak; arama/filtre, kuru önizleme, UndoScript, tehlike ve geri alınamaz çift onayı, TSV anlık görüntüsü, tehlike partisinde otomatik geri yükleme noktası. |
| **Yapılandırma** | Windows özellikleri, servisler, OpenSSH kurulumu **ve kaldırılması**, Windows Update önbellek temizliği, sistem geri yükleme, korumalı onarımlar. |
| **Başlangıç** | Run anahtarları ve Başlangıç klasörleri, `StartupApproved` durumu, geri alınabilir açma/kapama; servis envanteri ve geri alınabilir Gezgin bağlam menüsü işleyicileri (engelle/engeli kaldır/geri al). |
| **Donanım** | CPU, anakart/BIOS, RAM, GPU, diskler, işletim sistemi, imzalı sürücüler ve ağ; değişiklik takibi; maskeli paylaşılabilir rapor. |
| **Tanılama** | Sistem özeti, dosya kilitleri, hata çözücü, pil, görüntü yolları, rotalar, güncelleme zaman çizelgesi, önyükleme güveni (Secure Boot, 2023 CA, BitLocker, işletim sistemi desteği), uyku/uyandırma engelleyicileri, Chrome/Edge uzantı ve ilkeleri, hosts/proxy/DNS/NRPT geçersiz kılmaları ve Defender/sertifika güven istisnaları. Her bulgu tam geri alma kaydıyla tek tek düzeltilebilir; makine kök CA'ları topluca kaldırılmaz. |
| **Kurtarma** | DISM CheckHealth → ScanHealth → RestoreHealth → `sfc /scannow` → `chkdsk /scan`; çevrimdışı kaynak, yerel mod, canlı günlük ve sade rapor. |
| **Ayarlar** | Dil, tema, geri yükleme noktası tercihi, günlük klasörü, ayar dışa/içe aktarma. |

## Güvenlik modeli

- **Uygulamadan önce önizleme.** Her tweak betiği ve geri alma durumu gösterilir.
- **Geri alma katalogun parçası.** Çalışmayan geri alma varsa tweak **Geri alınamaz** işaretlenir ve ikinci onay ister.
- **Anlık görüntü başarısızsa kayıt defteri/servis/görev değişikliği uygulanmaz.**
- **Tehlike partisi önce geri yükleme noktası oluşturur** (en iyi çaba; kullanılamıyorsa arayüz söyler).
- **EXE sahtekârlığı engellenir.** Çıplak adlar ve uygulama klasörü/`PATH` içindeki dosyalar reddedilir.
- **Korumalı yardımcı betikler.** PowerShell betikleri yalnızca Administrators/SYSTEM erişimli dizinde, rastgele adla oluşturulur ve silinir.
- **Sessiz yeniden başlatma yok.** Bekleyen dosya silmeleri Kurtarma sayfasında görünür ve temizlenebilir.
- **Öğe bazlı denetim düzeltmeleri.** İlke değerleri, hosts satırları, proxy'ler, DNS, uyandırma hazırlığı, Defender istisnaları ve sertifikalar değişmeden önce yedeklenir ve tam geri alma kaydıyla eski haline getirilir; toplu `netsh winsock reset` veya toplu sertifika silme yoktur.
- **Kalıcı günlük.** `%LOCALAPPDATA%\MineManager\logs\MineManager.log`, 4 MB'ta döner.

Ayrıntılı tehdit modeli: [docs/SAFETY.md](docs/SAFETY.md).

## Komut satırı

MineManager tek ve yönetici olarak çalışan bir EXE'dir; bu komutları yönetici terminalinden çalıştırın.

```bat
MineManager.exe --help
MineManager.exe --version
MineManager.exe --list-tweaks
MineManager.exe --list-clean
MineManager.exe --list-startup
MineManager.exe --export donanim.tsv
MineManager.exe --clean safe --dry-run
MineManager.exe --clean standard --yes
```

`--clean` seçeneği `--yes` olmadan yalnızca silinecekleri listeler. `--dry-run` hiçbir dosyaya dokunmadan profili ölçer.

## Derleme

Visual Studio projesi, NuGet veya SDK gerekmez. Hazır C# 5 derleyicisi tek EXE'yi üretir:

```bat
build.bat
```

Çıktı: `dist\MineManager.exe` ve `dist\MineManager.exe.config`. Manifest yönetici
hakları, PerMonitorV2 DPI, uzun yollar ve UTF-8 ister.

Testler:

```bat
powershell -ExecutionPolicy Bypass -File tools\build-tests.ps1
dist\tests\RecoveryReportTest.exe
dist\tests\PathSafetyTest.exe
dist\tests\StartupTest.exe
dist\tests\DiskAnalyzerTest.exe
dist\tests\ServicesTest.exe
dist\tests\LangOverrideTest.exe
dist\tests\BootTrustTest.exe
dist\tests\SleepWakeTest.exe
dist\tests\ShellExtTest.exe
dist\tests\BrowserAuditTest.exe
dist\tests\NetAuditTest.exe
dist\tests\TrustAuditTest.exe
dist\tests\Smoke.exe dist\shots
```

CI (`.github/workflows/ci.yml`) EXE'yi derler, 13 test çalıştırılabilirini çalıştırır ve
220 arayüz ekran görüntüsü üretir: 10 sayfa × 5 genişlik × açık/koyu × 2 dil, ayrıca
beş denetim penceresi × açık/koyu × 2 dil.

## Veri konumları

| Veri | Yol |
| --- | --- |
| Ayarlar | EXE yanında `MineManager.ini`; yedek `%APPDATA%\MineManager\settings.ini` |
| Günlük | `%LOCALAPPDATA%\MineManager\logs\MineManager.log` |
| Geri alma anlık görüntüsü | `%LOCALAPPDATA%\MineManager\MineManager.undo.tsv` |
| Donanım anlık görüntüsü | `%LOCALAPPDATA%\MineManager\hardware.tsv` (hassas alanlar hash'li) |
| Kayıt defteri/görev yedekleri | `%LOCALAPPDATA%\MineManager\backups` |
| Çeviri geçersiz kılma | EXE yanında `lang\tr.ini` veya `%LOCALAPPDATA%\MineManager\lang\tr.ini` |
| Denetim geri alma kayıtları | `%LOCALAPPDATA%\MineManager` altında `sleep-undo.tsv`, `shell-ext-undo.tsv`, `browser-policy-undo.tsv`, `network-undo.tsv`, `trust-undo.tsv` |

Hiçbir veri yüklenmez. Kaldırmak için EXE'yi ve isterseniz
`%LOCALAPPDATA%\MineManager` klasörünü silin.

## Belgeler

- [SAFETY.md](docs/SAFETY.md) — tehdit modeli, geri alma, geri yükleme noktaları, kapsam dışı.
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — süreç modeli, C# 5 sınırları, veri akışı.
- [VERIFICATION.md](docs/VERIFICATION.md) — testlerin gerçekte ne kanıtladığı.
- [TRANSLATIONS.md](docs/TRANSLATIONS.md) — dış çeviri ve yeni dil ekleme.
- [CHANGELOG.md](CHANGELOG.md) · [ROADMAP.md](ROADMAP.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md)

## Bilinen sınırlar

- Sandbox veya güvenlik sınırı değildir; yönetici olarak makineyi değiştirebilir.
- Sistem Geri Yükleme ilkeyle kapalı olabilir; uygulama geri alma sözü vermek yerine bunu bildirir.
- Yerel kaynak seçilmezse DISM `/RestoreHealth` yine Windows Update'e ihtiyaç duyabilir.
- ARM64'te x64 sürümü öykünmeyle çalışır; henüz yerel ARM64 ikilisi yok.
- Kurulum algılama her özel kaldırıcıyı kapsamaz; **Ayarlar'da aç** seçeneği kalır.
- Arayüz özel çizimli WinForms'tur; klavye gezinmesi ve erişilebilir adlar var, ekran okuyucu kapsamı tam değil.

## Lisans

MIT — [LICENSE](LICENSE). Üçüncü taraf kaynaklar: [NOTICE](NOTICE).
