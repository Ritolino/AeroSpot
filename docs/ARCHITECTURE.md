# AeroSpot Architecture & Engineering Spec

**Product:** AeroSpot (Windows 10 `19041+` / Windows 11 `x64`) | **Current:** `v2.0.0` (`v2.0.1` WIP)  
**Stack:** C# / `.NET 10` (`net10.0-windows10.0.19041.0`), Self-Contained ReadyToRun (R2R) `win-x64` shared runtime under `app\`, zero PyInstaller, zero telemetry.

---

## 1. Vision, Scope & Resource Budgets

Unified native desktop suite combining three tools behind a single ultra-lightweight footprint:
1. **Spotlight Launcher (`Alt + Space`):** Two-phase SQLite WAL local search (`Title > FullPath`), commercial percentage/discount calculator, unit converter, Windows/AeroSpot settings search, category filter pills (`Tab`), quick recycle (`Del`), and High-DPI Drag & Drop with translucent ghost adorner.
2. **QuickLook (`Space`):** Instant preview in File Explorer (Windows 11 multi-tab aware), Desktop, `#32770` Open/Save dialogs, and Spotlight for PDF (in-process Google PDFium `Docnet.Core` + 144px thumbnail sidebar), `.docx`/`.docm`/`.dotx`/`.odt`/`.rtf`/`.xlsx`/`.xlsm`/`.xltx` (native OpenXML/managed parsers + 1-click PDF export), images & Camera RAW (embedded JPEG + WIC), SVG (`SharpVectors`), video (FFmpeg remux for AC-3/DTS/TrueHD + 90° lossless rotation), audio (33 RPM turntable), 3D (`.stl`/`.3mf`), HTML (`FlowDocument`), and code/Markdown.
3. **Media & AI Tools (`AeroSpot.Tools`):** Explorer `Shift + Right-click`, Spotlight, and QuickLook actions for JPG/PNG pixel-level conversions, single/multi-page PDF export, PDF merge (`PDFsharp 6.2.4` MIT), MP4/MP3/WAV conversion, and local AI background removal (ONNX Runtime DirectML GPU D3D12 / CPU).

### Tri-Process Architecture & Memory Budgets
```text
[ Windows Shell / WH_KEYBOARD_LL / Native Dark Tray / Hotkey ]
                         │
                         ▼
┌──────────────────────────────────────────────────────────┐
│ AeroSpot.Host.exe (Pure Native Win32 Resident)           │
│ • Zero WPF / Zero WinForms (unit-test enforced)          │
│ • Idle RAM: ~7–8 MB Private Bytes (~28–35 MB WS)         │
│ • Idle CPU: 0.00% – 0.05%                                │
└────────────────────────┬─────────────────────────────────┘
                         │ Named Pipe (\\.\pipe\AeroSpot_Worker_Pipe)
                         ▼
┌──────────────────────────────────────────────────────────┐
│ AeroSpot.Worker.exe (WPF UI + SQLite Search Engine)      │
│ • On-Demand (30s idle exit) or Keep-Warm                 │
│ • Keep-Warm after EmptyWorkingSet (10s): ~3.8–9.5 MB WS  │
│ • Active RAM (PDFium / Video / Preview): ~150–255 MB     │
└────────────────────────┬─────────────────────────────────┘
                         │ Ephemeral Satellite Process
                         ▼
┌──────────────────────────────────────────────────────────┐
│ AeroSpot.Tools.exe (DirectML AI + Batch Conversions)     │
│ • 0 MB at rest (not loaded)                              │
│ • Explorer multi-file aggregation (FileBatchCollector)   │
│ • Exits immediately upon completion                      │
└──────────────────────────────────────────────────────────┘
```

### Non-Negotiable Invariants
- **Zero UAC:** Writes strictly to user profile (`HKCU`, `%LOCALAPPDATA%\AeroSpot\`, or local `Data\`).
- **Zero External Zombie Subprocesses:** No `msedgewebview2.exe` (replaced by PDFium), no `WINWORD.EXE` / `aihost.exe` (Office COM PreviewHandlers blocked; native readers only), no ActiveX Trident (`WebBrowser`).
- **Zero Background Network / Zero Telemetry:** HTTPS calls only to `api.github.com` / `github.com` on user-configured update schedule or on-demand ONNX model download (`RMBG-1.4` ~176 MB / `u2netp` ~4.7 MB fallback).
- **UI & Localization:** *Spotlight Graphite* pure-WPF `ResourceDictionary` (`#141414`/`#1E1E1E`/`#181818`/`#242426`/`#1C1C1E`, accents `#0284C7`/`#38BDF8`), native Win32 dark tray menu (`uxtheme.dll` `#135`/`#136`), 100% IT/EN parity (`LocalizationService`, `AppConfig` `SchemaVersion = 5`).

---

## 2. Repository Topology

```text
AeroSpot/
├── .github/workflows/windows-release.yml  # CI: dotnet test + R2R publish + Inno Setup + GitHub Release
├── assets/                                # app.ico, app_icon.png, SVGs
├── Docs/                                  # ARCHITECTURE.md, DECISIONS_AND_BUGS.md, BUILDING*.md,
│                                          # INSTRUCTIONS.md, ISTRUZIONI.md, instructions.*.html, RELEASE_AV_CHECKLIST.md
├── installer/AeroSpot.iss                 # Inno Setup 6 Zero-UAC installer script
├── scripts/                               # build-release.ps1, deploy-local.ps1, make-instructions-html.ps1,
│                                          # compile-launcher.ps1, compile-uninstaller.ps1, benchmark-r2r.ps1, diagnostics/
├── src/
│   ├── AeroSpot.Core/                     # IPC, Config/AppDataPath, SQLite Search, Native Win32, UpdateService
│   ├── AeroSpot.Host/                     # HostWindow, KeyboardHookManager, TrayManager, WorkerManager
│   ├── AeroSpot.Worker/                   # Spotlight/QuickLook/Settings/Notification UI, Readers, Media
│   ├── AeroSpot.Tools/                    # OnnxBackgroundRemover, FileBatchCollector, CLI conversions
│   ├── AeroSpot.Launcher/                 # Lightweight native C# root launcher (AeroSpot.exe ~22 KB)
│   └── AeroSpot.Uninstaller/              # Legacy portable uninstaller (Uninstall.exe ~28 KB)
└── tests/AeroSpot.Tests/                  # MSTest suite (all tests must pass 100% in Release)
```

---

## 3. Core Flows & IPC

- **IPC (`IpcMessage` v1):** Full-duplex Named Pipe `\\.\pipe\AeroSpot_Worker_Pipe`. Binary packet: `0x4F524541` (`AERO` LE uint32) + version `1` (byte) + `IpcMessageType` (`ushort` codes `0..31`: `Ping`/`Pong`, `ShowLauncher`/`HideLauncher`, `ShowPreview`/`HidePreview`/`PreviewOpened`/`PreviewClosed`, `ShowSettings`, `ConfigReloaded`, `CloseAll`, `CloseWorker`, `ShutdownHost`, `ShowUpdateNotification`, `WorkerReady`/`WorkerState`) + payload length (`int32`, max 10 MB) + UTF-8 payload. Worker dispatches incoming messages via `Dispatcher.InvokeAsync`.
- **Foreground & Anti-Flicker:** Host calls `AllowSetForegroundWindow(ASFW_ANY)` + Worker PID before signaling; Worker enforces `SetWindowCloak(hwnd, true)` prior to `Show()`, resets UI synchronously, waits 2 `CompositionTarget.Rendering` frames + `DwmFlush()`, then uncloaks and calls `ForceForegroundWindow`.
- **Explorer & Dialog Selection (Zero DLL Injection):** `ExplorerFocusResolver` (COM `IShellWindows`/`IFolderView` with visible `ShellTabWindowClass` check) and `FileDialogResolver` (UI Automation for `#32770`) run on dedicated STA threads. Arrow keys in QuickLook navigate Explorer selection via `IFolderView.SelectItem` (`StrCmpLogicalW` fallback).
- **SQLite Two-Phase Search (`SqliteIndexDatabase` + `SearchRanker`):** Phase 1 queries `Title` ordered by `Exact > Prefix > IsApp > LastModifiedUtcTicks` (`LIMIT 250`); Phase 2 queries `FullPath` (`LIMIT 100`) only if title matches `< 15`. Title matches receive `+100,000` base score; user category hierarchy (`5,000`/tier) outranks fuzzy text score (`<= 2,000`); optional `PrioritizeExactNameMatches` adds `+500,000` only for 100% exact title matches.
- **Batch Aggregation:** `FileBatchCollector` aggregates multi-file Explorer invocations via `NamedMutex` + `NamedPipe` (350ms debounce, `StrCmpLogicalW` natural sort).

---

## 4. Storage Modes (`AppDataPath`)

Resolution order in `AeroSpot.Core.Config.AppDataPath`:
1. **Test override:** `AEROSPOT_TEST_DATA_DIR` environment variable.
2. **Portable silent override:** `portable.txt` in base dir or `app\` redirects `settings.json`, `index.db`, `logs\`, and `models\` to local `Data\` (`Data\models\`).
3. **Standard (default):** `%LOCALAPPDATA%\AeroSpot\` (falls back safely if write-protected).

---

## 5. Windows Distribution & Anti-AV

- **Single Distribution Channel — GitHub Releases Only:**
  - Primary artifact: `AeroSpot-Setup-v{Version}-win-x64.exe` (Inno Setup 6, `PrivilegesRequired=lowest`, LZMA2, free folder/drive selection, IT/EN UI, legacy `v1.x` `Data\` -> `%LOCALAPPDATA%\AeroSpot\` migration, 100% clean `[UninstallDelete]` on `%LOCALAPPDATA%\AeroSpot\` + `{app}` + `HKCU` keys).
  - Secondary optional artifact: `AeroSpot-v{Version}-win-x64-portable.zip` (`-CreateZip` in `build-release.ps1`) + UTF-8 (no BOM) `SHA256SUMS.txt`.
  - **1-Click `/SILENT` Auto-Update (`UpdateService`):** Prefers `AeroSpot-Setup-*.exe` (falls back to `.zip` when `IsPortable`), verifies SHA-256 against `SHA256SUMS.txt`, blocks dev directories (`AeroSpot.sln`), sends `ShutdownHost` (`21`), and launches `/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /DIR="..." /AUTOUPDATE`.
  - **No Microsoft Store / MSIX / `msstore-cli` for now:** Deferred to preserve 100% Zero-PII anonymity.
- **PE & Anti-AV:** All 5 proprietary executables + `Setup.exe` carry `Ritolino` Zero-PII `VersionInfo`; post-release verification follows `Docs/RELEASE_AV_CHECKLIST.md` (VirusTotal, Kaspersky OpenTIP, Microsoft WDSI).

---

## 6. Active Work (`v2.1.0` WIP) & Backlog

### In Progress (`v2.1.0` WIP)
- **Native Paginated `.docx` QuickLook Viewer (`DocxRichParser` + `DocxPaginatedSession`):** Renders `.docx`/`.docm`/`.dotx` as paginated white sheets (`72 DPI` normalized scale matching PDF) with OpenXML themes, styles, lists, tables, images, page breaks, 144px thumbnail sidebar, zoom/pan, and LRU cache without Microsoft Office.
- **Interactive Update Check (No Auto-Download):** Clicking *Check for updates* in `SettingsWindow` runs `UpdateService.CheckForUpdatesAsync` only; if a release exists, displays version, asset size, and GitHub `ReleaseNotes` excerpt with 3 actions: **Update now** (SHA-256 + `/SILENT` update), **Remind me later**, or **Skip this version** (`AppConfig.SkippedUpdateVersion`, respected by startup auto-check until a newer tag ships).
- **Settings Mini Logo Geometry:** Fixed `<Viewbox>`/`EvenOdd` (`F0`) scaling in `SettingsWindow.xaml` matching `assets/app_icon.svg`.

### Unscheduled Backlog
- **QuickLook:** Extended 3D (`.obj`, `.gltf`, `.glb` with wireframe/lighting); GFM tables & Mermaid in Markdown; archive tree preview (`.zip`, `.7z`, `.tar.gz`).
- **Spotlight:** Advanced filter operators (`ext:pdf,docx`, `size:>100MB`, `modified:today`); idle SQLite `VACUUM`.
- **Tools & Distribution:** Local image OCR to clipboard (`Windows.Media.Ocr`), DirectML NPU acceleration on Copilot+ PCs, `winget` community manifest.
