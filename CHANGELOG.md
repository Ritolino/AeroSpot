# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [2.2.0] — 2027-01-01 (Native PowerPoint Viewer, Zero-PII Build Hardening & QuickLook Navigation Fixes)

### Added
- **Zero-PII Build Hardening, Metadata Cleanup & History Rewrite (`Directory.Build.props`, `assets/identita_grafica.jpeg`, `CHANGELOG.md`, Git history):**
  - Added `<Deterministic>true</Deterministic>`, `<PathMap>$(MSBuildThisFileDirectory)=/src/</PathMap>`, `<ContinuousIntegrationBuild>`, and `<DebugType>none</DebugType>` in `Directory.Build.props`.
  - Losslessly stripped the `APP11` (`C2PA`/`JUMBF`, `14.258` bytes) metadata segment from `assets/identita_grafica.jpeg` and replaced the last hardcoded local path reference in `CHANGELOG.md` with neutral wording.
  - Rewrote and force-pushed Git history (`main`, `v1.0.0`–`v2.1.0`) to remove legacy local user path references (zero remaining hits verified).
  - Built clean Zero-PII release binaries for `v2.2.0` under the hardened deterministic build settings; legacy binary assets from prior releases (`v1.7.0`, `v2.0.0`, `v2.1.0`) are retired in favor of `v2.2.0`.
- **Native Paginated PowerPoint QuickLook Viewer (`PptxRichDocument.cs`, `PptxRichParser.cs`, `Ole2CompoundFile.cs`, `PptBinaryParser.cs`, `PptxPaginatedSession.cs`, `PreviewLoader.cs`):**
  - Added native zero-Office slide rendering for both modern OpenXML (`.pptx`, `.ppsx`, `.potx`) and legacy OLE2 binary PowerPoint presentations (`.ppt`, `.pps`, `.pot`) reusing `IPaginatedDocumentSession` and `PdfView`, preserving slide aspect ratio (16:9 / 4:3), backgrounds, theme color schemes/fonts, positioned shapes, bullets, embedded images (`Pictures` / BLIP JPEG/PNG/DIB), tables, thumbnail sidebar, zoom/pan, `R` reset, and LRU slide caching.

### Fixed
- **QuickLook Arrow-Key Folder Navigation on Markdown/HTML/Spreadsheet (`PreviewWindow.xaml.cs`):**
  - Removed automatic `ScrollViewer` scrolling and `activeFlowViewer.Focus()` capture on unfocused `MarkdownView`/`HtmlDocumentViewer` previews, and gated `SpreadsheetView` arrow-key capture on `IsKeyboardFocusWithin`, so arrow keys keep stepping through Explorer files until the user explicitly clicks inside the QuickLook viewer. Added `ShouldNavigateExplorerOnArrowKey` unit tests.
- **Landscape QuickLook Window Sizing (`PreviewWindow.xaml.cs`):**
  - Aligned default landscape window dimensions in `ResizeWindowForContent` for slides (`.pptx`, `.ppt`) and horizontal PDFs directly to `pageDisplayWidth` (`560..920 DIP`) + thumbnail sidebar/chrome, removing ~500 px of empty horizontal black space around wide presentations.

---

## [2.1.0] — 2026-12-11 (Paginated Word Viewer, Per-Monitor DPI v2 & Interactive Updates)

### Added
- **Native Paginated `.docx` QuickLook Viewer (`DocxRichDocument.cs`, `DocxRichParser.cs`, `IPaginatedDocumentSession.cs`, `DocxFlowDocumentBuilder.cs`, `DocxPaginatedSession.cs`, `PreviewLoader.cs`, `PreviewWindow.xaml.cs`):**
  - Replaced plain-text Markdown approximation for `.docx`/`.docm`/`.dotx` with a native OpenXML→WPF `DocumentPaginator` pipeline rendering distinct white sheets with shadows (matching macOS QuickLook and PDF viewing), preserving theme/style fonts, sizes, bold/italic/underline/strikethrough, text/highlight colors, alignments, spacing, bulleted/numbered lists, merged/shaded tables, embedded images, explicit page breaks, A4/Letter/landscape geometry, header/footer margin notes, 144px thumbnail sidebar, zoom/pan, `R` view reset, and LRU 16-page caching — zero Office processes and zero external libraries.
- **Interactive Update Check with GitHub Summary & Skip Version (`SettingsWindow`, `AppConfig.cs`, `UpdateService.cs`, `HostWindow.cs`, `LocalizationService.cs`):**
  - Clicking *Check for Updates* now checks version availability first without auto-downloading; when an update exists, an interactive card shows the version, package size, and a cleaned GitHub release micro-description with 3 choices: **Update now**, **Remind me later**, or **Skip this version** (`AppConfig.SkippedUpdateVersion`, also respected by automatic startup checks).

### Fixed
- **Per-Monitor DPI v2 Crispness, 4K Previews & Multi-Resolution/Ultrawide Layout (`app.manifest`, `Win32.cs`, `Program.cs`, `MonitorDpiHelper.cs`, `MainWindow`, `PreviewWindow`, `SettingsWindow`, `FloatingNotificationWindow`, `DragGhostWindow`, `IconService.cs`, `PreviewLoader.cs`):**
  - Added `PerMonitorV2` DPI awareness manifests (`app.manifest`) across `AeroSpot.Host`, `AeroSpot.Worker`, and `AeroSpot.Tools`, plus `Win32.TryEnablePerMonitorDpiV2()` at `Host` startup, eliminating DWM bitmap blurring on 4K displays and mixed-DPI multi-monitor setups.
  - Introduced `MonitorDpiHelper` for physical-pixel `SetWindowPos` positioning on mixed-DPI virtual desktops, `OnDpiChanged` handling, responsive `SettingsWindow` sizing on scaled 1080p (`150%`) displays (preventing footer clipping), and `EffectiveContentWidthDip` clamping on 21:9/32:9 Ultrawide screens while keeping Spotlight (`MainWindow`) at a crisp fixed `680 DIP` width.
  - Enabled `TextOptions.TextFormattingMode="Ideal"`, `ClearTypeHint="Enabled"`, `UseLayoutRounding="True"`, `SnapsToDevicePixels="True"`, and integer border thicknesses across all WPF windows.
  - Converted all 5 built-in icons in `IconService` to frozen resolution-independent `DrawingImage` vectors and upgraded Shell icon extraction to `64×64` (`IShellItemImageFactory`) / `32×32` (`SHGFI_LARGEICON`) instead of `16×16`.
  - Scaled `PreviewLoader` image decode cap dynamically (`2560 px` on 1080p/1440p up to `3840–4096 px` on 4K+) and PDFium render scale (`2.0x`–`3.0x`) to match the active monitor DPI.
- **Worker Idle RAM Trim After Background Scans & Settings Close (`SqliteIndexDatabase.cs`, `LauncherViewModel.cs`, `App.xaml.cs`):**
  - Added `SqliteIndexDatabase.ShrinkMemory()` (`PRAGMA shrink_memory` + `SqliteConnection.ClearAllPools()`), avoided repopulating Spotlight search results/icons when hidden after background crawls, and scheduled the 10-second `_ramGraceTimer` cleanup (`ShrinkMemory` + `IconService.TrimCache` + `GC.Collect` + `EmptyWorkingSet`) after `FileCrawler` scans, `RealtimeFolderWatcher` batches, `SettingsWindow` close, and `KeepWorkerWarm` boot.
- **Settings Header Mini Logo Geometry (`SettingsWindow.xaml`):** Replaced the `36×36` `<Canvas>` path coordinates (whose bottom-right inner hypotenuse overlapped the outer edge and left an incomplete `L`-shaped bracket) with a `<Viewbox Width="36" Height="36">` containing a `320×320` `<Canvas>` scaled from `assets/app_icon.svg` using `EvenOdd` (`F0`) fill rules for uniform stroke thickness on both hollow triangles.

---

## [2.0.0] — 2026-11-30 (Classic Zero-UAC Installer & Clean Uninstall)

### Added
- **Classic Zero-UAC Installer (`installer/AeroSpot.iss` — Inno Setup 6):**
  - Introduced `AeroSpot-Setup-v{Version}-win-x64.exe` as the primary GitHub Releases distribution package with complete PE `VersionInfo` metadata (`CompanyName: Ritolino`, Zero-PII), LZMA2 compression, bilingual IT/EN UI, free installation folder/drive selection (`PrivilegesRequired=lowest`, `DisableDirPage=no`, `UsePreviousAppDir=yes`), optional startup/desktop tasks, and 100% clean uninstallation (`[UninstallDelete]` removing `%LOCALAPPDATA%\AeroSpot\` + all `HKCU` keys).
  - Added automatic, non-destructive migration (`MigrateLegacyPortableData`) when installing over legacy v1.x portable folders: removes old `portable.txt`/`Uninstall.exe` and migrates `Data\settings.json`, `index.db`, and `models\` into `%LOCALAPPDATA%\AeroSpot\`.
- **1-Click `/SILENT` Installer Auto-Updates (`UpdateService.cs`, `App.xaml.cs`):**
  - Added `UpdateService.BuildInstallerArguments` passing `/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /DIR="..." /AUTOUPDATE` and enforced `IsDevelopmentDirectory` protection on `.exe` installer updates.

### Changed
- **Automated CI & Build Scripts (`.github/workflows/windows-release.yml`, `scripts/build-release.ps1`, `scripts/deploy-local.ps1`):**
  - Updated `build-release.ps1` and `windows-release.yml` to publish neutral `.NET 10` ReadyToRun binaries (no `portable.txt` embedded) and compile `AeroSpot-Setup-v{Version}-win-x64.exe` + `SHA256SUMS.txt` via Inno Setup 6 (`-NoInstaller` / `-CreateZip` optional flags).
  - Updated `deploy-local.ps1` to preserve `unins*.exe`, `unins*.dat`, `Data\`, and `portable.txt` during rapid local deployments.

---

## [1.7.0] — 2026-11-30 (Spotlight Graphite UI Redesign)

### Added
- **Shared *Spotlight Graphite* Design System (`src/AeroSpot.Worker/Themes/AeroSpotTheme.xaml`, `App.xaml`, `App.xaml.cs`, `Converters.cs`, `AeroSpot.Tools.csproj`):**
  - Introduced a pure-WPF `ResourceDictionary` with zero third-party UI libraries defining the neutral graphite palette (`#141414`/`#1E1E1E`/`#181818`/`#242426`/`#1C1C1E`), bright blue accents (`#0284C7`/`#38BDF8`), `SlimDarkScrollBar`, animated `ToggleSwitchStyle`, vector `DarkCheckBoxStyle`, `DarkComboBoxStyle` with rotating chevron and active accent bar, unified button styles (`PrimaryButtonStyle`, `SecondaryButtonStyle`, `GhostButtonStyle`, `DangerButtonStyle`, `SuccessButtonStyle`, `InfoCircleButtonStyle`), keyed `DarkTextBoxStyle`, `DarkProgressBarStyle`, and implicit `ContextMenu`/`Separator`/`MenuItem` (supporting `Tag="Danger"`), plus standalone resource loading for `AeroSpot.Tools` and `StaTestRunner`.
- **Native Win32 Dark Tray Menu (`src/AeroSpot.Core/Native/Win32.cs`, `src/AeroSpot.Host/Program.cs`):**
  - Added `Win32.EnableNativeDarkMenus()` (`uxtheme.dll` ordinals `#135` `SetPreferredAppMode(AllowDark)` and `#136` `FlushMenuThemes()` wrapped in safe exception handling) invoked at `AeroSpot.Host` startup to render the native Win32 tray context menu in Windows 11 Dark Mode with zero WPF/WinForms dependencies and zero memory overhead.
- **GitHub Actions Portable Release Workflow & Anti-AV Release Checklist (`.github/workflows/windows-release.yml`, `Docs/RELEASE_AV_CHECKLIST.md`):**
  - Added `.github/workflows/windows-release.yml` to build, test, and package `AeroSpot-v<Version>-win-x64-portable.zip` plus UTF-8 (no BOM) `SHA256SUMS.txt` on `windows-latest`, attaching both artifacts to GitHub Releases on `v*` tags.
  - Added `Docs/RELEASE_AV_CHECKLIST.md` with free post-release VirusTotal, Kaspersky OpenTIP, and Microsoft WDSI submission steps.

### Changed
- **SettingsWindow Animated 3-Tab Header & Card Redesign (`SettingsWindow.xaml`, `SettingsWindow(1).xaml.cs`):**
  - Redesigned the Settings navigation header with 3 top tabs (`General | QuickLook | Spot`) inside a `#141414` track, animated sliding blue pill indicator (`TabActiveIndicator`), directional cross-slide and fade transitions, and Windows 11 / *Spotlight Graphite* section cards with `ToggleSwitchStyle` toggles, 2x3 `DarkCheckBoxStyle` grid, info callouts, and `#242426` category hierarchy cards while preserving all `AppConfig` keys and 100% IT/EN localization parity.
- **Spotlight, QuickLook & Floating Notification UI Alignment (`MainWindow.xaml`, `MainWindow.xaml.cs`, `PreviewWindow.xaml`, `FloatingNotificationWindow.xaml`):**
  - Aligned window chrome (`#1E1E1E`/`#1C1C1E` surfaces, `#3D3D42` borders), inherited unified context menus (`Tag="Danger"` on file deletion), `#262629`/`#0284C7`/`#38BDF8` Spotlight filter pills, `#38BDF8` QuickLook `AppleVideoSlider` active track with thumb hover, and `DarkProgressBarStyle` / unified buttons in `FloatingNotificationWindow`.
- **Internal Version Bump (`1.7.0` / `29.11.2026`) & Documentation Alignment (`Directory.Build.props`, `Launcher`, `Uninstaller`, `UpdateService.cs`, `build-release.ps1`, `Docs/`):**
  - Updated internal version metadata and fallbacks to `1.7.0` (UI build date `29.11.2026`), aligned `Docs/ISTRUZIONI.md`, `Docs/INSTRUCTIONS.md`, and offline HTML guides to *Spotlight Graphite* and dark-mode Win32 tray menus, and sanitized test fixture paths for Zero-PII compliance.
- **Privacy & Publisher Metadata Alignment (`LICENSE`, `README*.md`, `Directory.Build.props`, `AssemblyCompany` / `AssemblyCopyright`):** Aligned all copyright, assembly metadata, and documentation references to `Ritolino` (`@Ritolino`).

### Fixed
- **Automatic Indexing of Custom System-Drive Root Folders (`PathFilter.cs`):** Extended `PathFilter.GetWhitelistedScanRoots()` to automatically include non-hidden, non-system user-created directories at the root of the system drive (e.g., `C:\MyApps`, `C:\Projects`) while skipping OS/vendor folders (`Windows`, `Users`, `ProgramData`, `Recovery`, `PerfLogs`, GPU driver folders, hidden/system/reparse points).
- **Portable Mode AI Model Storage & PE Metadata/Icon Completeness (`AppDataPath.cs`, `OnnxBackgroundRemover.cs`, `AeroSpot.Core.csproj`, `AeroSpot.Tools.csproj`, `PublicDistributionConfigTests.cs`):**
  - Added `AppDataPath.GetModelsDirectory()` and routed `OnnxBackgroundRemover` through it so downloaded ONNX models (`rmbg-1.4.onnx`) stay inside `Data\models\` when `portable.txt` is present instead of writing to `%LOCALAPPDATA%\AeroSpot\models`.
  - Added explicit `AssemblyTitle`/`Description` to `AeroSpot.Core.csproj` and embedded `assets\app.ico` (`ApplicationIcon`) into `AeroSpot.Tools.csproj` for uniform PE `VersionInfo` and icon resources across all 5 AeroSpot binaries.

### Post-Release Action (GitHub)
- After publishing the clean `v1.7.0` Windows `.zip` binaries built with `Ritolino` metadata, delete the legacy GitHub Releases / `.zip` assets (`v1.0.0`–`v1.6.2`) whose prebuilt `.exe` files still embed legacy `CompanyName` / `LegalCopyright` metadata.

---

## [1.6.2] — 2026-11-25 (Fullscreen Zoom, Explorer Arrow Navigation & Docs Alignment)

### Added
- **Documentation & Packaging Alignment (`README*.md`, `Docs/*.md`, `scripts/*.ps1`):**
  - Updated `scripts\make-instructions-html.ps1` with full support for ordered lists (`<ol>`), fenced code blocks (`<pre><code>`), inline links (`<a>`), localized IT/EN footers, and repository-first `Docs\` source resolution.
  - Added optional `-Version` forwarding from `scripts\build-release.ps1` to `compile-launcher.ps1` and `compile-uninstaller.ps1`, dynamic NuGet `NUGET_PACKAGES` lookup for `FFMpegInstaller.Windows.x64`, and UTF-8 without BOM output for `SHA256SUMS.txt`.

### Fixed
- **Cursor-Anchored Image Zoom in Fullscreen / Letterboxed Photos & Auto-Reset on Fullscreen Toggle (`PreviewWindow.xaml`, `PreviewWindow.xaml.cs`):** Moved `ImageScaleTransform` and `ImageTranslateTransform` from centered `PreviewImage` onto a full-bleed `ImageZoomContainer` (`Grid` stretched to `ImageView`) so `e.GetPosition(ImageView)` shares the exact `(0, 0)` transform origin even when portrait or aspect-mismatched photos are centered in fullscreen; `ToggleFullscreen()` now calls `ResetZoom()` in both directions so switching between windowed and fullscreen never leaves stale zoom/pan offsets.
- **QuickLook Arrow-Key Folder Navigation & Non-Focus-Stealing Dynamic Updates (`ExplorerFocusResolver.cs`, `PreviewWindow.xaml.cs`):** Added COM `IFolderView` selection stepping (`ExplorerFocusResolver.TryNavigateSelection` with `StrCmpLogicalW` directory fallback `TryGetAdjacentItemInDirectory`) so pressing `Left`/`Right`/`Up`/`Down` while QuickLook has focus — including right after opening with Spacebar or after zooming/panning a photo — moves the selection in File Explorer/Desktop in its exact current sort order and updates QuickLook instantly without losing focus. Also prevented `ShowPreviewForFileAsync` from stealing foreground focus back from Explorer on dynamic updates when QuickLook is already visible.
- **Wave 1–3 Hardening, Code Quality & Docs Accuracy (`Core`, `Host`, `Worker`, `Tools`, `Docs`):**
  - Aligned `README.md`/`README.it.md`, `Docs/INSTRUCTIONS.md`/`Docs/ISTRUZIONI.md`, `Docs/BUILDING*.md`, `00_MAIN_BRIEF.md`, `THIRD_PARTY_NOTICES.md`, and `.github/ISSUE_TEMPLATE/bug_report.md` with strict 1:1 IT/EN parity, accurate `%LOCALAPPDATA%\AeroSpot\` paths, Tri-Process architecture, PDFium/HTML/3MF/`R`-reset details, AI model sizes (`RMBG-1.4` ~176 MB / `u2netp` ~4.7 MB fallback), and real Settings/Tray controls.
  - Updated `scripts\deploy-local.ps1` (`robocopy /MIR /XD "Data"`, stopping `AeroSpot.Tools` and `AeroSpot` alongside Host/Worker, direct `Start-Process` launch) and `scripts\benchmark-r2r.ps1` (`app\AeroSpot.Worker.exe` path and exact 10-sample median).
  - Hardened logging, IPC/UI lifecycle, media/preview readers, search indexing, and test isolation across Wave 1–3.

### Changed
- **Repository & Documentation Alignment (`/ideazione` + `/github-publishing`):**
  - Consolidated `design\` into canonical `assets\`, removed duplicate `Docs\screenshots\` and stale `RELEASE_PROCEDURE.md` build copies, updated icon paths in `scripts\compile-launcher.ps1` and `scripts\compile-uninstaller.ps1`, and added `installer/Output/` ignores in `.gitignore`.
  - Streamlined `AGENTS.md` and aligned `README.md` / `README.it.md` to `/github-publishing` AEO/GEO standards (centered `assets/app_icon.png` header, coordinated Shields.io badges, Privacy & Footprint top-2 hierarchy, comparative benchmark table, conversational FAQ, and transparent disclaimer).

---

## [1.6.1] — 2026-11-20 (1-Click Auto-Update, Native RTF/ODT & Search/Drag-Drop Fixes)

### Added
- **1-Click Automatic Update System (Portable `.zip` & Setup `.exe`) + Startup Floating Pill (`UpdateService.cs`, `IpcMessage.cs`, `WorkerManager.cs`, `HostWindow.cs`, `FloatingNotificationWindow.xaml.cs`, `App.xaml.cs`, `SettingsWindow.xaml.cs`):**
  - Added smart asset selection in `UpdateService.CheckForUpdatesAsync` (`isPortable` prioritizes `.zip`, non-portable prioritizes `.exe` with `.zip` fallback) and automatic `SHA256SUMS.txt` download and SHA-256 integrity verification (`VerifyIntegrityAsync`).
  - Implemented `PrepareAndApplyUpdateAsync` & `StageZipUpdate` for 1-click self-updating of portable `.zip` packages: validates archive contents (`AeroSpot.exe`, `app\AeroSpot.Host.exe`), enforces a dev-directory safety guard (`AeroSpot.sln`), runs an isolated hidden `apply_update.ps1` script that cleanly waits for all processes to exit via new IPC `IpcMessageType.ShutdownHost` (21), replaces binaries while strictly excluding `Data\` and preserving `portable.txt`, relaunches AeroSpot, and cleans up staging files.
  - Enhanced `HostWindow.ScheduleAutomaticUpdateCheck` with resilient startup retries (`10s` → `45s` → `120s`), post-update detection via `LastKnownVersion` showing a 5-second green confirmation pill (`"✓ AeroSpot aggiornato alla vX.Y.Z!"`), and new IPC `IpcMessageType.ShowUpdateNotification` (22) displaying an interactive dark `FloatingNotificationWindow` pill with a direct `"🚀 Aggiorna ora"` action button and live 0%→100% download progress.
- **Spotlight Drag & Drop Behavior Selector (`AppConfig.cs`, `SettingsWindow.xaml`, `SettingsWindow.xaml.cs`, `MainWindow.xaml.cs`):**
  - Added `SpotlightDragDropMode` (`WindowsDefault`, `AlwaysCopy`, `AlwaysMove`) configurable in **Settings → Spot**. `AlwaysMove` sets `Preferred DropEffect = DROPEFFECT_MOVE (2)` on `DataObject` for cross-volume Explorer moves while retaining `Copy` fallback for external apps (WhatsApp, browsers). Applications and system directories remain strictly protected in `Copy | Link` across all modes.
- **3D Viewer "↺ Reset vista" Button & Universal `R` Shortcut (`PreviewWindow.xaml`, `PreviewWindow.xaml.cs`, `LocalizationService.cs`):**
  - Added clickable **"↺ Reset vista"** button in the `PreviewWindow` header bar (`BtnReset3DView`) and localized the bottom-right `StlView` hint text (`Preview_Stl_Hint`).
  - Added `ResetStlCameraView()` integrated into `ResetZoom()` and bound the universal **`R`** keyboard shortcut (when no modifiers are pressed and focus is not in a text box) to reset view/zoom across 3D models (`.stl`/`.3mf`), images, PDFs, and PreviewHandlers.
- **Native In-Process `.rtf` & `.odt` Readers + 1-Click PDF Export (`RtfReader.cs`, `DocxReader.cs`, `PreviewLoader.cs`, `MediaConversionService.cs`):**
  - Implemented `RtfReader` (100% managed C# in-process RTF parser with ANSI codepage `1252`, Unicode `\uN` escapes, bold/italic/strike Markdown formatting, and ignored metadata destinations) and `DocxReader.ReadOdt` (native OpenDocument ZIP/XML reader for `.odt` headings, paragraphs, lists, and tables).
  - Integrated `.rtf` and `.odt` into `PreviewLoader` (native Dark Fluent `MarkdownView`, zero disk locks) and `MediaConversionService.ConvertDocumentToPdfAsync` (1-click PDF export).

### Fixed
- **Total Block of `WINWORD.EXE -Embedding` & Office COM Zombie Processes (`PreviewHandlerResolver.cs`, `PreviewLoader.cs`):**
  - Added `BlockedHandlerClsids` in `PreviewHandlerResolver` to permanently block Microsoft Word (`{84F66100-FF7C-4fb4-B0C0-02CD7FB668FE}`), Excel (`{00020827-0000-0000-C000-000000000046}`), and PowerPoint (`{65235197-874B-4A07-BDC5-E65EA825B718}`) COM Preview Handlers across all extensions.
  - Closed fallback leaks in `PreviewLoader` for corrupted/password-protected `.docx`/`.docm`/`.dotx`/`.xlsx`/`.xlsm`/`.xltx`/`.rtf`/`.odt` files and explicitly intercepted `.doc`/`.dot`/`.xls`/`.ppt`/`.pptx` with safe `PreviewType.Generic` metadata cards so `WINWORD.EXE -Embedding` can never be spawned.
- **PDF QuickLook ScrollBar Drag Hijack, Real Min-Thumb Size & Pan-at-100% Bug (`PreviewWindow.xaml`, `PreviewWindow.xaml.cs`):** Added `IsDescendantOfScrollBar` hit-test check in `PdfScrollViewer_PreviewMouseDown` so clicking or dragging the vertical/horizontal `ScrollBar` thumb is never hijacked by document panning or double-click fullscreen, restricted hand-panning (`_isPanningPdf`, `Cursors.SizeAll`) exclusively to zoomed-in documents (`_pdfScale > 1.01`), and added `MinThumbViewportConverter` (`MinThumbLength="44"`) on `SlimDarkScrollBar`'s `PART_Track.ViewportSize` to enforce a true 44 px minimum thumb size (working around WPF `Track` ignoring `Thumb.MinHeight`/`MinWidth` and clipping thumbs to ~8 px on long or heavily zoomed PDFs).
- **Windows 11 Multi-Tab Explorer Active-Tab Resolution (`ExplorerFocusResolver.cs`, `Win32.cs`):** Replaced single `FindWindowEx(..., "ShellTabWindowClass", null)` lookup with `FindActiveVisibleTabHwnd` checking `Win32.IsWindowVisible`, removed early `HWND + Title` loop return so an inactive background tab sharing the same folder name (e.g., two `AeroSpot` tabs) can never preempt `isExactTabMatch`, and stopped fallback to background tabs when the active visible tab has no selection.
- **Shortcut Files (`.lnk` / `.url`) Excluded from Spotlight Search (`PathFilter.cs`, `SqliteIndexDatabase.cs`):** Excluded `.lnk` and `.url` shortcut files from indexing in `PathFilter.IsPathAllowed` and purged existing `.lnk`/`.url` records on database initialization (`Initialize()` and `PurgeSystemJunkFiles()`), while preserving installed apps via `shell:AppsFolder` and `Program Files` executables.
- **Spotlight Drag & Drop Default Windows Shell Behavior, App Protection & Post-Move Index Cleanup (`MainWindow.xaml.cs`, `LauncherViewModel.cs`):** Enabled `DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link` for user files and folders so Windows Explorer applies its native default drop action (Move on same volume, Copy across volumes, plus `Ctrl`/`Shift`/`Alt` modifiers) while keeping applications and system directories (`Program Files`, `Start Menu`, `Windows`) protected with `Copy | Link`. Added `NotifyItemMovedOrDeleted` to immediately purge moved items from `index.db` and `FilteredResults`.
- **3D Viewer (`.stl` / `.3mf`) Full-Background Mouse Hit-Testing & Anti-Disappear Zoom Clamp (`PreviewWindow.xaml`, `PreviewWindow.xaml.cs`):** Moved mouse rotation and wheel handlers from `StlViewport` (which only hit-tests rendered mesh triangles) to the parent `StlView` container (`Background="#0A0F1D"`), and clamped camera zoom distance proportionally to `_stlDefaultDistance` (`[0.18x, 4.5x]`) with scaled near/far clipping planes so 3D parts never vanish.
- **Spotlight Two-Phase SQLite Search (`Title > FullPath`), Dominant Category Hierarchy & Program Files `\bin\` Exemption (`SqliteIndexDatabase.cs`, `SearchRanker.cs`, `PathFilter.cs`, `AppsFolderScanner.cs`, `AppConfig.cs`):**
  - Replaced the single un-ordered `LIMIT 150` SQL query with a two-phase search (Phase 1: ordered `Title` matches `LIMIT 250`; Phase 2: fallback `FullPath` matches `LIMIT 100`), preventing hundreds of internal folder files from truncating apps like `OBS Studio.lnk` or `esempio.exe`.
  - Separated `SearchRanker` into a strict Title tier (`>= 100,000` pts) above Path-only matches (`< 10,000` pts), with user Category Hierarchy always commanding order among Title matches (`5,000` pts/step) and `PrioritizeExactNameMatches` (default `false` in `SchemaVersion = 5`) boosting exclusively 100% exact title matches (`+500,000` pts).
  - Exempted `Program Files` and `Program Files (x86)` from `\bin\` and `\obj\` developer directory exclusions so installed executables like `C:\Program Files\obs-studio\bin\64bit\obs64.exe` are indexed, and replaced hardcoded drive checks in `AppsFolderScanner` with `PathFilter.GetAllowedDriveLetters()`.

### Changed
- **Automated Test Suite Cleanup & Alignment (`AeroSpot.Tests`):**
  - Removed obsolete COM `IPreviewHandler` tests (`PreviewHandler_CanInstantiateAndInitialize_WithSamplePdf`, `WithSampleRtf`, `WithDocx`) that spawned zombie `WINWORD.EXE -Embedding` processes during test runs, along with obsolete/duplicate test files (`MediaSeekingDiagnosticTests.cs`, `NovemberBugfixTests.cs`) after migrating unique coverage to `KeyboardHookManagerTests.cs`, `LauncherViewModelTests.cs`, and `LocalizationParityTests.cs`.
  - Replaced all hardcoded local paths with deterministic self-contained fixtures in `%TEMP%` (synthetic 5-page PDFium PDF, landscape PDF, OpenXML `.xlsx`, embedded-JPEG `.arw`, `FFmpeg` AC-3 media clip) and added v1.6.1 UI regression coverage for 3D view reset/zoom clamp and PDF ScrollBar protection (`179/179` tests passing, `0` skipped, `0` `WINWORD.EXE` processes).

---

## [1.6.0] — 2026-11-17 (Native PDFium, Explorer Batch Tools & Foreground Fix)

### Fixed
- **QuickLook Foreground Activation Block on Cold Startup (`AllowSetForegroundWindow` + `ForceForegroundWindow`):** Fixed an issue where pressing Spacebar in File Explorer before opening Spotlight at least once (`Alt + Space`) caused QuickLook to open behind Explorer or fail to steal focus due to Windows foreground lock restrictions on pre-warmed background `AeroSpot.Worker` processes and WPF's cached `Topmost` state. Added `Win32.AllowSetForegroundWindow(ASFW_ANY)` across low-level keyboard hook (`KeyboardHookManager`), `HostWindow`, and PID-targeted calls in `WorkerManager`, paired with `Win32.ForceForegroundWindow` (`AttachThreadInput` + `SetWindowPos(HWND_TOPMOST)` + `BringWindowToTop`) and explicit `Topmost` resets in `PreviewWindow.HidePreview()` / `ShowPreviewForFileAsync()` and `MainWindow.ShowOnActiveMonitor()`.
- **QuickLook Hidden Behind Explorer Toggle Loop & `StopDynamicTracking` Race Condition:** When QuickLook loses focus (`QuickLookAlwaysOnTop = false`) and slips behind File Explorer, pressing Spacebar on the same item now brings QuickLook back to the foreground instead of silently toggling it off. Fixed a race condition in `HostWindow.OnQuickLookCloseRequested` / `StartDynamicTracking` where resetting `_lastActivePreviewPath = null` while the polling thread was resolving a path caused QuickLook to silently reopen 2 ms after closing.
- **First-Open Positioning in `PositionWindowRelative` (`PreviewWindow`):** Removed redundant startup `Show()`/`Hide()` from `App.OnStartup` and ensured `ApplyModelToUI`/`PositionAndSizeWindow` run before `Show()`, preventing `PositionWindowRelative` from misclassifying first-time previews as already-visible and preserving accurate active-monitor centering and Spotlight side-by-side placement.
- **Deploy Script Recovery (`scripts\deploy-local.ps1`):** Restored `deploy-local.ps1` using direct launcher execution (`Start-Process -FilePath $launcher -WorkingDirectory $TargetDir`) to prevent third-party antivirus heuristic false positives and reboots.

---

## [1.5.6] - 11.11.2026

### Added
- **Windows Explorer Cascading Context Menu & Multi-File Aggregate Conversions:** Completely rebuilt `ShellContextMenuIntegration.cs` with automatic startup registration/repair in `AeroSpot.Host` and `MultiSelectModel="Player"` support across Images, Videos, Audio, Documents (`.docx`, `.txt`, `.md`), and PDF files (`Shift + Right-click` classic shell menu). Introduced `FileBatchCollector` (NamedMutex + NamedPipe batch aggregator with 350ms debounce and Explorer-parity `StrCmpLogicalW` sorting) enabling seamless multi-file execution from Explorer:
  - **Merge Multiple PDFs (`--merge-pdf`):** Combines 2 or more selected PDF files into a unified ordered document using MIT-licensed `PDFsharp` (`6.2.4`), preserving original vector fidelity and text.
  - **Images to Multi-Page PDF (`--images-to-pdf`):** Combines multiple selected photos into a single ordered multi-page PDF document (`BuildMultiImagePdf`).
  - **Smart Format-Aware Batch Image Conversions (`--convert-jpg`, `--convert-png`):** Uses AQS `AppliesTo` filters so selecting uniform files displays the cross-format conversion option (e.g. multiple PNGs show "Converti in JPG", multiple JPGs show "Converti in PNG") and processes the entire selection in a single coordinated batch.
  - **MP4 Video Conversion (`--convert-mp4`):** Converts non-MP4 videos (MKV, AVI, MOV, WMV, WEBM) into compatible `.mp4` (`H.264` stream copy when compatible or `libx264` + `AAC 192k` + `faststart`), available in Explorer context menu, Spotlight, and QuickLook.
  - **Standalone Floating Progress Toast in `AeroSpot.Tools`:** Operations launched directly from File Explorer display the same Dark Acrylic floating progress notification pill (`FloatingNotificationWindow`) with live percentage tracking and "Show in folder" action.
- **Local SSD Deployment & Rapid Deploy Automation:** Moved local standalone runtime folder from mechanical HDD to primary SSD at `C:\Programmi_miei\AeroSpot`, achieving sub-750ms cold-start and immune to secondary HDD spin-up delays on Windows boot. Added `scripts\deploy-local.ps1` to automate stopping processes, deploying published binaries while strictly preserving user `Data\`, and restarting AeroSpot.
- **Native High-Performance Word (.docx, .docm, .dotx) Viewer (Zero Office / WINWORD.EXE / aihost.exe Background Processes):** Integrated a blazing-fast native OpenXML document preview engine for Word files, eliminating the heavy Microsoft Word COM PreviewHandler (`{84F66100-FF7C-4fb4-B0C0-02CD7FB668FE}`). Completely terminates the problem of zombie background processes (`WINWORD.EXE` ~72 MB and multiple `aihost.exe` ~20 MB each) spawned by Office 365. Documents are parsed natively in ~5-15ms into modern Fluent typography with headers (`#`), bold (`**`), italics (`*`), strikethrough, lists, and tables via `MarkdownView` (`FlowDocumentScrollViewer`), with word/paragraph count in the header, zero file locks, and one-click PDF export support. Build 0 errors/0 warnings, 163 unit tests passed.
- **QuickLook in File Open / Save / Attach Dialogs (#32770 in External Apps like WhatsApp, Chrome, Notepad):** Integrated native Microsoft UI Automation resolver (FileDialogResolver) allowing instant spacebar preview inside standard Windows Open/Save/Attach picker dialogs hosted by third-party applications (e.g. WhatsApp, Chrome, Edge, Notepad, Word, Discord). Extracts folder path from address breadcrumbs (with multi-language and localized library folder mapping) and focused item name without any invasive DLL injection or cross-process thread hijacking, preserving 100% antivirus safety (zero false positives) and Windows Store sandbox compliance.
- **Contextual Layering & Always-on-Top User Toggle (Settings > QuickLook):** Replaced hardcoded static Topmost="True" with natural contextual window layering. QuickLook pops up in the foreground upon opening (ShowPreviewForFileAsync) and re-acquires Topmost = true on OnActivated, releasing Topmost = false on OnDeactivated so external windows can sit on top. Added an explicit user setting toggle in the QuickLook tab ("Mantieni la finestra sempre in primo piano" / "Keep preview window always on top") allowing users to permanently lock the preview window in the foreground if desired. Loaded, saved, and applied in real time without restarting.
- **QuickLook Manual Rotation Button (Photos & Videos) with Dynamic Aspect-Ratio Window Resizing:** New ⟳ button in the QuickLook header rotates the view by 90° clockwise per click (0°→90°→180°→270°→0°). The window geometry and aspect ratio automatically adapt (AdaptWindowToAspectRatio) to match rotated media dimensions, completely eliminating black bars and letterboxing. View-only: original file is never modified or rewritten on disk. Applied on top of automatic EXIF/container metadata orientation, resets on new files, and is hidden for unsupported media types. Localized IT/EN (Preview_Btn_Rotate_Tooltip).
- **Settings Panel Reorganization into 3 Dedicated Sections (General, QuickLook, Spot):** Clean UI refactoring organizing settings into three clear tabs:
  1. *Generali:* Interface language, hotkey configuration, Windows startup, Keep-Warm background engine, Explorer context menu, update channels, and data directory management.
  2. *QuickLook:* Interactive preview guide, keyboard shortcuts reference, window size behavior per file category with 📌 pin management, and size reset button.
  3. *Spot:* Spotlight search configuration, home view mode (recent files, frequent files, queries, privacy blank), indexed drive selection with real-time performance card, folder exclusions, update interval, query history purge, and fluid drag-and-drop category hierarchy reordering.
  Fully backwards-compatible: preserves all existing settings.json keys and SchemaVersion: 4 with zero migrations needed. Deeply integrated with SettingsSearchCatalog for direct deep-linking from Spotlight search (`aerospot:settings:general, `aerospot:settings:quicklook, `aerospot:settings:spot`). 164 unit tests passing.

### Changed
- **Repository & Workspace Pruning:** Purged redundant intermediate release archives from `GitHub/release/` (`v1.0.0`, `v1.5.0`, `v1.5.2`), retaining strictly the latest stable distribution package (`AeroSpot-v1.5.4-win-x64-portable.zip` with `SHA256SUMS.txt`). Cleaned transient `.NET` compiler build artifacts (`bin/` and `obj/` across all projects) and purged leftover temporary debris folders, restoring full repository hygiene and reclaiming over 6 GB of disk space.

### Fixed
- **JPG & PDF High-DPI Image Conversion Cropping Bug (P0):** Replaced `DrawingVisual` + `RenderTargetBitmap` alpha compositing in `MediaConversionService.cs` with pixel-level `CompositeOverWhite(BitmapSource)` operating directly on `PixelFormats.Pbgra32` premultiplied pixels (`c_out = c_pre + (255 - a)`). Eliminates the DPI mismatch (`DIPs` vs physical pixels) that cropped 67% of high-DPI transparent PNGs (e.g., 288 DPI assets) when exporting to `.jpg` or `.pdf`, preserving 100% of pixel dimensions and original DPI.
- **AI Background Removal Progress Bar Jump & 15s Post-Task Hang (P1):** Eliminated the misleading instant-100% progress jump and the 15-second idle sleep (`Task.Delay`) after `DONE:` in `AeroSpot.Tools.exe`. `OnnxBackgroundRemover` now emits accurate telemetry (`STAGE: DOWNLOADING` vs `STAGE: INFERENCE`) with smooth progress milestones (15% → 30% → 45% → 65% → 85% → 95% → 100%) when using cached models, and `FileActionService` immediately turns the progress toast green (`SetSuccess`) upon `DONE:` without blocking on process teardown.
- **Dual-Monitor Floating Notification Overflow (`FloatingNotificationWindow`) (P1):** Replaced primary-display `SystemParameters.WorkArea` clamping with cursor-locked monitor targeting (`Win32.GetCursorPos` + `MonitorFromPoint` + `GetMonitorInfo` + `GetDpiForMonitor`). Hooks `SizeChanged` and invokes `UpdateLayout()` + `SetWindowPos` in `UpdateProgress`/`SetSuccess`/`SetError` so expanding buttons ("Mostra nella cartella") and long filenames never push the toast across adjacent right-side displays.
- **Unified Escape Key (Esc) Closing QuickLook & Spotlight Simultaneously:** Fixed an issue where pressing Escape while an item was previewed from Spotlight only closed the QuickLook preview window while leaving Spotlight open underneath. Restored unified behavior by introducing IPC message `CloseAll` (19) and coordinating the Host low-level keyboard hook callback `OnCloseAllRequested`, ensuring that pressing Escape simultaneously closes both the QuickLook preview and the Spotlight launcher.
- **Worker Memory Trimming Grace Timer on Spotlight Hide:** Fixed an issue where closing Spotlight without having opened a preview (or after the preview grace timer fired while Spotlight was still visible) did not trigger the 10-second memory reclamation timer, leaving the Worker working set at ~160 MB. Now `HideMainWindow` triggers `_ramGraceTimer` whenever all windows are hidden, trimming WorkingSet down to ~5-15 MB reliably.
- **System Tray Icon Addition Resilience & Explorer Crash Recovery:** Added a background retry loop and `TaskbarCreated` window message registration in `HostWindow.cs` to guarantee that the tray icon is registered reliably even if Explorer is busy or restarting.
- **Office Zombie Process Prevention Safeguard:** Added explicit filtering in `PreviewLoader.cs` blocking Microsoft Word COM preview handler (`{84F66100-FF7C-4fb4-B0C0-02CD7FB668FE}`) and legacy `.doc`/`.dot` files from invoking Word COM, guaranteeing zero `WINWORD.EXE` or `aihost.exe` processes can ever be spawned by AeroSpot.
- **Calculator Percentage Commercial Discount Subtitle & Disambiguation (`ExpressionEvaluator`):** Added explicit contextual subtitles (`Subtitle`) to in-line percentage operations in Spotlight search. For example, `600 - 60%` displays result `240` with subtitle `"Sconto 60% (-360)"` (in English `"Discount 60% (-360)"`), `1190 + 22%` displays result `1451,8` with `"+22% (+261,8)"`, and `600 * 60%` displays `360` with `"60% di 600"`. Completely disambiguates commercial discount/markup calculations from strict algebraic division hierarchy while preserving essential instant price/tax calculations.
- **QuickLook PDF Reopening Blank Viewport & Layout Invalidation (P0):** Fixed a critical bug where reopening a PDF file after closing the preview resulted in a blank document pane with only the left thumbnail sidebar visible. Resolved by explicitly invalidating WPF layout measurements (`InvalidateMeasure()`, `InvalidateArrange()`, `ScrollToHome()`, `UpdateLayout()`) on `PdfPagesContainer`, `PdfPagesStack`, and `PdfScrollViewer`, preventing WPF's `LayoutTransform` (`ScaleTransform`) inside the `ScrollViewer` from collapsing `ActualWidth`/`ActualHeight` to 0x0 and `ExtentHeight` to the container margins (36px). In addition, introduced process-wide thread synchronization (`_pdfiumGlobalLock`) in `PdfService.cs` around PDFium native C++ calls (`DocLib.Instance.GetDocReader`, `pageReader.GetImage()`, `pageReader.GetText()`) to protect concurrent page/thumbnail rendering tasks, and ensured proper disposal of unmanaged COM Win32 HWNDs in `PreviewHandlerHostControl` during cleanup to prevent ghost airspace occlusions.

---

## [1.5.4] - 04.11.2026

### Added
- **High-Performance Native Google PDFium Engine (Continuous Vertical Scroll, Left Sidebar Thumbnails & Pure White Paper):** Integrated `Docnet.Core` (Google PDFium x64) as the permanent native PDF preview engine for instant sub-50ms opening (QuickLook Store parity). Renders pages onto authentic pure white paper via high-speed 5ms alpha blending over `0xFFFFFFFF` with subtle Apple-style drop shadows. Features seamless **continuous vertical scrolling** with all pages stacked vertically, async lazy-loading with LRU cache (max 16 pages in RAM to effortlessly handle large multi-hundred-page documents), an interactive **left sidebar thumbnail gallery** (`PdfSidebar`, 144px) with instant 1-2ms lazy-rendered page cards, click-to-page jump, and synchronized active page border highlighting (`card.BringIntoView()`). Includes an acrylic floating page capsule repositioned at the bottom-left under thumbnails with vertical chevrons (`▲ Page X of Y ▼`), click-and-drag hand tool panning (`Cursors.SizeAll`), buttery-smooth `Ctrl + MouseWheel` zoom anchored at the cursor with `1:1` reset button, and keyboard navigation (`PageUp`/`PageDown`/`Home`/`End`).
- **On-Demand FFmpeg Audio Remux Pipeline (VLC-Parity Playback):** Integrated a high-speed, zero-transcoding remux pipeline (`FFMpegCore` / `ffmpeg.exe` out-of-process) for QuickLook. When a video containing unsupported bitstream audio (Dolby Digital AC-3, E-AC-3, DTS, TrueHD) is previewed, the video stream is copied 1:1 (`-c:v copy`) while the audio is downmixed to stereo AAC at 192 kbps (`-c:a aac -ac 2`) at ~60x real-time speed. Features seamless in-place track activation without interrupting video playback, deterministic SHA-256 disk caching in `%LOCALAPPDATA%\AeroSpot\MediaCache\`, concurrency protection, and instant 0ms playback on cache hits.
- **Smart Phone Video Auto-Rotation & Aspect Ratio Adaptation:** Automatic extraction of video orientation metadata (90°, 180°, 270°) and automatic aspect ratio resizing without black bars or letterboxing distortion for vertical recordings.
- **Safety Audio Protection:** Proactive detection of compressed multichannel bitstream tracks missing PCM decoders on Windows Desktop. Safely mutes audio initially during background remuxing, eliminating the deafening metallic digital screeching noise bursts.
- **Spotlight Result Drag & Drop with Ghost Adorner:** Drag search results directly out of the Spotlight search window onto the Windows Desktop, File Explorer folders, or third-party applications (WhatsApp, Telegram, Discord, browser upload zones). Features a sleek, semi-transparent ghost thumbnail card tracking the mouse cursor during dragging.
- **Spotlight Filter Tab Cycling (`Tab` / `Shift+Tab`):** Pressing `Tab` or `Shift+Tab` smoothly cycles across the category filter pills (`All`, `Apps`, `Photos`, `Docs`, `Video`, `Audio`, `Folders`, `Settings`) without losing focus from the search input box. Automatically resets to `All` when reopening Spotlight.
- **Spotlight Quick Item Deletion (`Del`):** Pressing the `Del` / `Canc` key directly in Spotlight prompts Windows confirmation to send the selected file to the Recycle Bin and instantly purges it from the search index.
- **Copy File Path Action:** Added "Copy file path" to the search result right-click context menu in Spotlight.
- **One-Click PDF Export for Documents:** Added direct PDF conversion button in the QuickLook toolbar for Markdown (`.md`), plain text (`.txt`), and Word documents (`.docx`), saving the resulting PDF into user's `Downloads` folder.
- **Hardware-Accelerated HTML Flow Preview:** High-performance, isolated DirectX HTML rendering engine for QuickLook without legacy ActiveX/Trident airspace glitches or memory locks.

### Fixed
- **Spotlight Search Residual Flash on Reopen & Double-Toggle Startup Race (P0):** Fixed a race condition where reopening Spotlight after pressing `Alt + Space` or `Escape` briefly displayed previous query text and results for a fraction of a second. Implemented `ResetSearchImmediate()` in `LauncherViewModel.cs` backed by an in-memory `_cachedHomeItems` list and `Win32.SetWindowCloak(hWnd, true)` around `Show()` in `MainWindow.xaml.cs` (uncloaking on `DispatcherPriority.ContextIdle`), plus a 180ms startup deduplication guard in `WorkerManager.cs` and `App.xaml.cs` to prevent double `ToggleLauncher` dispatches during cold start.
- **Spotlight UI Thread Lockup & Database Contention (P0):** Decoupled empty-query search in `LauncherViewModel.cs` to execute asynchronously on background worker threads (`ExecuteSearchAsync`) when async debouncing is active, completely eliminating UI thread freezing against SQLite write transactions from background indexing. Protected Shell COM calls in `IconService.cs` with STA threads and 1200ms join timeouts.
- **QuickLook Spacebar Close Reliability in All Scenarios (P1):** Coordinated global low-level keyboard hook (`WH_KEYBOARD_LL`) in `AeroSpot.Host` with active QuickLook state. Pressing Space immediately after opening (Scenario A) or after interacting with foreign embedded PreviewHandlers/PDFs (Scenario B) intercepts and suppresses the keystroke, sending an immediate `HidePreview` IPC command to close the window without delay.
- **Word Document (.docx) Transparent Fallback (P1):** Enhanced `PreviewHandlerHostControl` with `STGM_SHARE_DENY_NONE` to share read access with Word; clearly labels fallback text views (`Word Document • Anteprima solo testo (Fallback)`) when Microsoft Office is not installed or when the COM previewer is unavailable.
- **QuickLook Scrollbar Hit-Testing & Resize Grip Collision (P2):** Expanded scrollbar hit-test width to 14px with centered 7px visual thumb and trimmed window resize thumbs to 4px, eliminating grip occlusion and making scrollbar dragging effortless.
- **Spotlight Drag & Drop Ghost High-DPI Displacement (P2):** Normalized cursor screen coordinates with monitor DPI scaling factors (`DpiScaleX`/`DpiScaleY`), ensuring the translucent drag thumbnail perfectly tracks directly under the mouse pointer on scaled displays (125%, 150%, 175%, 200%).
- **Chronological Search Ranking for Equivalent Matches (P2):** Swapped secondary ordering in `SearchRanker.cs` to prioritize `LastModifiedUtcTicks` before `Title.Length`, ensuring recently modified files (e.g. `Capitolo 12` vs `Capitolo 01`) rank first among prefix matches without compromising exact match priority.
- **Calculator Expression Exclusion from Search History (P2):** Excluded arithmetic queries (`2 + 2`, `100 * 5`) and unit conversions from being recorded in `SearchHistory`, and automatically cleaned up previous calculation entries from SQLite on startup.
- **Named Pipe Client Reconnect Resilience:** Enhanced `NamedPipeHostServer.SendMessageAsync` with connection retry delay, preventing transient connection race conditions during client reconnect cycles.

### Removed
- **Microsoft Edge WebView2 Dependency:** Completely removed the `Microsoft.Web.WebView2` NuGet package and all associated browser subprocess management from AeroSpot. Superseded by the lightweight, in-process Google PDFium engine (`Docnet.Core`), which eliminates external `msedgewebview2.exe` processes (saving over 250 MB of RAM), eliminates `webview2loader.dll`, and enables direct mouse panning, instant opening, continuous vertical scrolling, and left sidebar thumbnail navigation.

### Performance & Memory Benchmarks (Live Monitor Profiling)
- **Active Working Set Trimming:** Verified via continuous CSV diagnostics (`Avvia_Monitor_Prestazioni.bat`). Following a 10-second grace timer after closing previews, `Win32.EmptyWorkingSet` actively compresses the Worker's memory from peak allocations (180–257 MB) down to **3.82 – 9.55 MB**.
- **Negligible CPU Footprint:** Steady-state idle CPU usage measured at **0.00% – 0.05%** across Host and Worker. Peak CPU usage during high-speed 60x FFmpeg audio remuxing is capped at **0.4% – 1.6%**.
- **Cold Boot & Zero-Zombie Autoshutdown:** Cold start launches in ~320–560 ms with steady-state warm launches in < 1 ms. Worker and satellite tools terminate cleanly to **0 MB** on idle timeout with zero zombie processes.

---

## [1.5.2] - 2026-10-29

### Added
- **Real-time User Folders Watcher (`RealtimeFolderWatcher`):** Background IOCP-based Windows file system monitoring across active user directories (*Downloads*, *Desktop*, *Documents*, *Pictures*, *Videos*, *Music*) with 0.00% idle CPU and ~1MB RAM overhead. Automatically catches newly downloaded, created, moved, or deleted files with a 250ms micro-batching debouncer and browser temporary files filter (`.crdownload`, `.part`, `.tmp`), ensuring newly downloaded files are instantly searchable in Spotlight without requiring manual or periodic reindexing.
- **Spotlight Home Display Modes (`C1`):** Configurable 4-mode dropdown in Settings (*Recently opened items*, *Most frequently opened items*, *Most frequent searches*, *Show nothing / blank*). Frequent searches are displayed with a dedicated lens icon; clicking or pressing Enter on a query populates the search bar and runs the search without closing Spotlight. Includes persistent `SearchHistory` table in SQLite and secondary "Clear History" button.
- **Settings in Category Priority Hierarchy (`C2`):** Added "Impostazioni" / "Settings" to the draggable category hierarchy in Settings, positioned at #1 by default, with dynamic ranking respect across all search queries.
- **Instant Camera RAW JPEG Extraction (`C3`):** Inverted decoding priority to extract embedded full-size JPEG (`TryExtractEmbeddedRawJpeg`) before falling back to full WIC Bayer demosaicing, reducing RAW loading time from 1.5–2.5s down to 20–30ms (~50x speedup).
- **Automatic Index Update Frequency & Settings Layout Harmonization:** Added configurable auto-index frequency dropdown in "Data Directory and Storage" settings tab (*At every startup [default]*, *Every hour*, *Every 30 minutes*, *Every 15 minutes*, *Every minute*, *Manual only*), dynamically managing background crawler timers in `LauncherViewModel`. Standardized layout, dropdowns and button alignments across all Settings cards with unified 34px controls, consistent `(predefinito)` / `(default)` indicators, and added a manual "Aggiorna indice ora" button directly within the storage settings card.
- **Windows Settings & AeroSpot Tabs Search:** Search Windows system settings (`ms-settings:`) directly from Spotlight (keyboard, display, sound, wifi, bluetooth, windows update, printers, battery, date/time, mouse, privacy, notifications, personalization, storage, accessibility, accounts, gaming) and AeroSpot configuration tabs. Includes dedicated "Impostazioni" / "Settings" category filter and QuickLook info card.
- **High-Fidelity Vector SVG Previews:** Hardware-accelerated WPF vector preview for `.svg` graphics via `SharpVectors.Wpf` (~1.2 MB pure managed library, BSD license) with safe scripts suppression (`IncludeRuntime = false`) and XML source code fallback.
- **In-line Calculator Percentage Support (`A4`):** Recursive descent percentage arithmetic supporting expressions like `1190-22%`, `1190+22%`, `1190*22%`, `1190/22%`, standalone `22%`, chained percentages (`200+10%+10%`), and parenthesis with culture-aware decimal comma/dot support.
- **GitHub Auto-Update Service (`UpdateService`):** Background check for new official releases via GitHub Releases API with semantic version comparison (`Version.TryParse`), SHA-256 integrity pre-verification against `SHA256SUMS.txt`, and configurable frequencies in Settings (`Startup`, `Daily`, `Weekly`, `Monthly`, `Manual`).
- **HTML File Previews:** Safe, isolated dark-theme preview for `.html` and `.htm` files in QuickLook bypassing WPF airspace issues.
- **Log Retention Policy:** Automated cleanup of `%LOCALAPPDATA%\AeroSpot\logs\` retaining only diagnostics from the last 24 hours across Host, Worker, and Tools processes.

### Fixed
- **QuickLook Centered Scaling During File Navigation:** Symmetrically scales the QuickLook preview window outward/inward from its current center point when navigating between files of differing aspect ratios (e.g. portrait <-> landscape photos, documents, PDFs), eliminating awkward window jumps and leftward expansion.
- **AeroSpot Settings Vector Icon Theming:** Generated dedicated sky-blue vector icon for AeroSpot settings entries matching its brand badge `#0C4A6E` / `#38BDF8`, distinct from Windows settings violet gear.
- **Neutral Grey "Aggiorna Indice" Border:** Replaced slate border (`#334155`) with neutral dark grey (`#3E3E42`) to eliminate bluish tint and match the discreet ⚙ button.
- **Settings Window Instant Opening & Concurrency Safety:** Eliminated 2–3s opening lag by removing DWM cloaking/render pump stalls and offloading `DriveInfo.GetDrives()` and SQLite database disk size calculations to asynchronous background tasks with safe UI Dispatcher marshaling (<20ms opening).
- **Home Spotlight ComboBox Styling & Usability:** Fixed white/unreadable ComboBox styling by applying `DarkComboBoxStyle`; reordered options to 1) Most frequent searches (Default), 2) Most frequently opened items, 3) Recently opened items, 4) Alphabetical order, 5) None (blank); added interactive `ⓘ` info toggle explaining home view behaviors and local privacy.
- **Camera RAW EXIF Auto-Rotation:** Integrated automatic orientation parsing from TIFF IFD0 tag `0x0112` and embedded JPEG APP1 markers, automatically rotating portrait RAW photos (Sony ARW, Canon CR2/CR3, Nikon NEF, DNG) right side up and swapping preview dimension labels.
- **Spotlight Settings Color Differentiation:** Differentiated AeroSpot settings results (signature sky-blue badge `#0C4A6E` / `#38BDF8`) from Windows system settings (violet badge `#2D3748` / `#A78BFA`).
- **Discreet "Aggiorna Indice" Button Tone:** Changed foreground to `#888888` matching the adjacent `⚙` settings button to prevent distracting from the search input.
- **Settings Saved Status Persistence & Reopening Flash (`A1`):** Synchronous status reset and DWM Cloaking pass preventing stale frame flashes from lingering across re-openings.
- **QuickLook Cold-Start Audio Playback (`A2`):** Synchronized audio playback exclusively on `MediaOpened` event, eliminating 250ms DirectShow graph resets on cold start.
- **Adobe Illustrator `.ai` Black Screen Elimination (`C4`):** Bypassed broken third-party Adobe COM PreviewHandler for `.ai` files, displaying a clean metadata card.
- **Search Clear "✕" Button & "Aggiorna Indice" Styling (`B1`, `B2`):** Mathematically centered circular vector with zero border, zero focus rectangle, smooth hover tone transition, and subtle `#334155` border for "Aggiorna Indice".
- **Spotlight Cold-Start High-DPI Displacement:** Switched from unready WPF PresentationSource to Win32 `GetDpiForMonitor` P/Invoke to calculate precise monitor DPI and coordinates before window layout, eliminating horizontal displacement on high-DPI displays.
- **Spotlight Results Scroll Position Reset:** Automatically reset scroll viewer vertical offset to top (0) and selection to index -1 upon opening Spotlight, closing, or changing the search query.
- **JPG Preview Latency Optimization:** Pre-probing image dimensions via `BitmapCreateOptions.DelayCreation` and applying DCT downsampling to 2560px, achieving a 2.3x speedup (325ms -> 139ms) and saving ~56 MB RAM per large camera image.
- **QuickLook Spacebar Responsiveness:** Introduced strict 4-state lifecycle machine (`Hidden`, `Loading`, `Visible`, `Closing`) and low-level keyboard hook auto-repeat key suppression, guaranteeing 100% responsive spacebar toggling without dropped keystrokes.
- **Simultaneous Dismissal on Enter:** Pressing Enter or double-clicking in Spotlight or QuickLook now dismisses both windows simultaneously while launching the target application or file.
- **Spotlight Window Drop Shadow Hardness:** Refined drop shadow parameters (`BlurRadius="30"`, `ShadowDepth="3"`, `Opacity="0.42"`) providing a balanced, soft Fluent drop shadow without GPU rendering overhead.
- **Spotlight Search Input Lag:** Decoupled keyboard input from SQLite FTS5 database queries with a 50ms asynchronous Dispatcher debounce timer, eliminating keypress lag and maintaining a fluid 60/144 fps typing experience.
- **Worker 30s Shutdown with Keep-Warm Enabled:** Resolved CLI flag conflict where `--timeout 30` overridden `KeepWorkerWarm = false`; introduced `--keep-warm` and `--no-keep-warm` arguments ensuring the Worker remains warm when configured.
- **Category Hierarchy Drag & Drop Styling:** Restored drop-target slot highlight (`#1E3A5F` background, `#38BDF8` border) by moving properties to style `<Setter>` definitions; reduced ghost drag visual to 50% width to prevent covering adjacent UI elements.
- **Settings & Spotlight Layout Alignment:** Centered Spotlight filter tab bar and Settings "Add" button; styled "Standard" badges as clean flat text to avoid visual confusion with clickable buttons.
- **Conversion Menu Text Simplification:** Unified conversion action labels to concise format across Spotlight and QuickLook ("Convert to PNG", "Convert to JPG", "Convert to PDF", "Convert to MP3").

---

## [1.5.0] - 2026-10-25

### Added
- **QuickLook Context Menu:** Right-clicking anywhere within the QuickLook preview window opens a dark Fluent context menu providing instant access to all conversion tools (**Convert to JPG**, **Convert to PDF**, **Remove Background AI**, **Extract MP3**), file management (**Open file location**, **Open with default**, **Copy full path**), and window actions (**Fullscreen F11**, **Lock/Remember window size**, **Close preview**) completely independent of Spotlight.
- **Spotlight Context Menu & Open File Location:** Right-clicking any search result in Spotlight opens a fluid dark context menu featuring **Open file location** (reveals and highlights the item in File Explorer), Open, Preview, and Copy path.
- **Automatic Folder Opening on Conversion:** Automatically opens File Explorer and selects the newly generated file upon completion of any media conversion, configurable in Settings (`OpenFolderAfterConversion = true` by default).
- **Windows Shell Context Menu Integration:** Optional cascading quick actions integrated directly into Windows File Explorer context menus under `HKCU\Software\Classes\SystemFileAssociations` (accessible via "Show more options" / `Shift + Right Click` on Windows 11 with zero administrator rights required), fully manageable via Settings and cleaned up with `--cleanup`.
- **Smart Image Format Conversions:** Convert PNG, BMP, or WebP images to high-quality JPEG (quality 95 with automatic white-background compositing for transparent layers) or standard ISO 1.4-compliant single-page PDF with zero external libraries.
- **Hardware-Accelerated Audio Extraction:** Direct extraction of audio tracks from video files (MP4, MKV, MOV, AVI) into MP3 using native Windows Media Foundation transcoding (`Windows.Media.Transcoding.MediaTranscoder`).
- **AI Background Removal (DirectML / CPU Fallback):** Ephemeral satellite AI process (`AeroSpot.Tools.exe`) running compact U^2-Netp/BiRefNet neural models via DirectML for DirectX 12 GPU acceleration, with seamless fallback to multithreaded CPU. The AI model (~44 MB) is downloaded on-demand only upon first use to `%LOCALAPPDATA%\AeroSpot\models\`, keeping the initial portable zip lean.
- **Floating Progress Notification:** Dark Acrylic toast notification in the bottom-right corner of the primary display with real-time percentage progress bar and a "Show file" action button upon completion.
- **Instant Purge of Deselected Drives & Excluded Folders:** Immediate SQL purging of records and WAL truncation (`PRAGMA wal_checkpoint(TRUNCATE)`) when unchecking a drive letter or adding an exclusion folder in Settings, keeping the SQLite index strictly clean.
- **Enabled-by-Default Autostart:** "Start with Windows" is now enabled by default on first launch with automatic repair of registry paths, while honoring manual user disablement in Settings or Task Manager.

### Fixed
- **QuickLook Image Ghosting Glitch:** Fixed nanosecond flash of previous preview content when closing and opening another file by cloaking the preview window via DWM, flushing 2 composition frames, and strictly clearing the image source before uncloaking.
- **First-Launch Audio Playback:** Fixed DirectShow graph attachment race condition where audio would not automatically play on the first launch without re-opening or switching files, pre-warming the media element presentation source and adding an active playback watchdog.

### Changed
- **Zero-Idle-Overhead AI Isolation:** Satellite process `AeroSpot.Tools.exe` operates with an automatic 15-second inactivity timeout, keeping Host idle memory strictly at < 10 MB and Worker idle memory at 0 MB (shut down) or 70-90 MB (warm).
- **Directory.Build.props & Assemblies:** Version bumped to 1.5.0 across all assemblies and release artifacts.

---

## [1.0.0] - 2026-10-25

### Added
- **Spotlight Search Launcher (`Alt + Space`):** Fluid, dark acrylic search bar summoned instantly anywhere in Windows 11.
- **SQLite High-Speed Index:** Persistent multi-threaded search index (`index.db`) with sub-millisecond query execution, asynchronous crawler, and smart ranking.
- **QuickLook File Previewer (`Space`):** Instant preview on File Explorer, Desktop, or directly from search results.
- **Native Vector PDF Viewer:** Multi-page rendering powered by `Windows.Data.Pdf`, dynamic page aspect ratio adaptation, mouse wheel scrolling, `Ctrl + Wheel` smooth zoom (0.4x - 4.0x), reset 1:1, and left mouse button pan.
- **Native Video Player:** Smooth playback for MP4, MKV, AVI, MOV, WMV, WEBM, H.264, H.265, FLV, and TS. Supports video durations over 1 hour (`hh:mm:ss`), click-to-seek timeline scrubber, and frameless vector transport controls.
- **Native Audio Player:** Playback for MP3, WAV, M4A, AAC, FLAC, WMA, OGG, and MIDI with a vintage 33 RPM spinning vinyl record, center spindle hole, tonearm tracking elapsed track time and retracting to side on stop/pause without resetting rotation angle.
- **Interactive 3D STL Viewer:** 60 FPS native rendering engine for ASCII and binary STL models with orbital mouse rotation, wheel zoom, and triangle count metadata.
- **Native Excel Spreadsheet Viewer:** OpenXML reader for `.xlsx`, `.xlsm`, and `.xltx` files with sheet tab navigation, column/row headers, and dark fluid scrollbars.
- **Source Code & Text Viewer:** Fast preview for 20+ extensions (.txt, .md, .py, .json, .csv, .cs, .xml, .yaml, .sql, etc.) with monospace typography, automatic encoding detection, and line count.
- **Shell Preview Handler Integration:** Native COM hosting for Word (.docx), PowerPoint (.pptx), and Rich Text (.rtf) documents.
- **Folder Metadata Card:** Instant path display, modification date, and asynchronous total disk size, file count, and folder count calculation.
- **In-Line Calculator & Unit Converter:** Real-time evaluation of math expressions (`sqrt`, trigonometric, arithmetic) and instant conversion of volume (liters, milliliters, gallons), weight/mass (grams, kilograms, ounces, pounds), length, temperature, and currency.
- **Dual-Process Resident Architecture:** Ultra-lightweight Win32 Host (< 10 MB Private Bytes at rest) and on-demand WPF Worker with configurable idle auto-shutdown (30s default) and 10-second grace period.
- **Unified Escape Key (Esc):** Universal unchangeable key that closes both Spotlight and QuickLook simultaneously; `Alt + Space` toggles Spotlight; `Space` toggles QuickLook.
- **Pre-Spawn on Startup:** If both "Start with Windows" and "Keep worker warm" are enabled, Worker is automatically pre-spawned in background for immediate 0 ms response.
- **Bilingual Interface (English & Italian):** Instant runtime language switching with zero restart required.
- **Portable Mode & Autostart Management:** Fully self-contained portable mode via `portable.txt` in `<AppDir>\Data\` and clean Windows autostart with `--cleanup` CLI argument.
