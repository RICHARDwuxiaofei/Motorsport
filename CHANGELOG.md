# Changelog

## 0.1.0 · Unreleased

### Core & Telemetry Acquisition
- Initialized the local-first public repository with `.gitignore`, Git hooks, `scripts/public_check.py`, and Gitleaks history scanning.
- Implemented read-only Windows shared-memory readers for Assetto Corsa EVO (`Local\acevo_pmf_*`) and Assetto Corsa (`Local\acpmf_*`) with per-page freshness checks and torn-frame rejection.
- Added monotonic 60 Hz sampling ceiling (`SamplingClock`), optional SimHub `.NET Framework 4.8` Named Pipe bridge (`src/SimHubBridge`), DiRT UDP `extradata=3` decoder, isolated synthetic Demo circuit, and offline L0 recording playback.
- Added correlated finish detection, pre-crossing invalidation, route reconstruction and the manually armed Nürburgring GP GT3 challenge. Reject unconfirmed circuit lengths and show live qualification on the driver page and launcher.
- Kept official progress and best times strictly game-valid. The training view also shows fully timed invalid laps. Selecting a view changes the labeled dashboard, viewer and history projection without rewriting stored verdicts. Existing clients using `state.count` receive the official total in both views. Use `completedCount` and `completedBestMs` for training.
- Read real Assetto Corsa EVO 0.10.2 practice archives back locally and checked continuity and derived file integrity. Added paused gear, speed and RPM fallbacks, TC/ABS activity decoding and a 1 MiB page cap. Live GT3 challenge acceptance remains open.

### Storage & Local Service
- Implemented three-tier storage: L0 Brotli-compressed raw chunks with SHA-256 digests, L1 typed Parquet & CSV exports, and L2 SQLite WAL history with crash recovery, integrity verification, L1 re-parsing, and automatic schema migration for challenge counting rules.
- Built the decoupled ASP.NET Core local service (`src/Server`) with bounded 120-frame backpressure channel, multi-rate WebSocket streams (`/ws/driver`, redacted `/ws/overlay`), strict loopback vs optional private-LAN viewer isolation, server-side layout storage, and 1 Hz hardware monitoring.

### Workstation UI, Editors & Tooling
- Updated the challenge table on counter or settings changes without repeated full downloads on unchanged ticks. Added browser checks for disqualified vehicles, changed layouts, stale data and viewer labels.
- Added the Chinese driving guide, isolated GT3 rehearsal instructions and reviewed synthetic screenshots.
- Protected Windows shutdown against recycled PIDs, stale ports and replacement instances. Added launch and stop checks for PowerShell 5.1 and 7, including paths with spaces.
- Serialized background launches and fixed restarts after a stale service record. If saving the new record fails, the launcher stops its own child and keeps the prior record.
- Blocked silent recovery from damaged or externally changed settings. The launcher now keeps a validated backup, preserves displaced originals on recovery and can render a preview without reading user settings.
- Built the dark engineering workstation UI: live driver `/dashboard` (fullscreen, 17 registered widgets, live track map, uPlot monotone-spline telemetry curve, disconnect freeze preserving last telemetry), transparent `/overlay` for OBS/Bilibili Browser Source, and `/debug` diagnostics.
- Built independent GridStack.js 24×24 layout editors (`/editor` and `/overlay/editor`) with drag/resize, widget inspector & library, presets, undo/redo, lock, JSON import/export, and cross-window save conflict checks.
- Built `/history`, `/history/session/:id`, `/history/lap/:id`, `/challenge`, and `/settings` pages with filtering, lap telemetry & trajectory visualization, export/verify/reparse actions, and OBS setup guidance.
- Added native Windows WPF desktop launcher (`src/Launcher`, `Start-NagiLauncher.ps1`, `Create-DesktopShortcut.ps1`) with mode switching (Practice / Demo / Replay), SimHub / DiRT UDP / LAN overlay toggles, live status polling, OBS URL copy, local rebuild, and Desktop shortcut generation.
- Updated broadcast `/overlay` defaults to show **Today's Best (`当天最佳`)** instead of session best and display **Total Distance (`总里程`)** alongside cumulative drive time in the bottom-left card, and aligned the native WPF driving dashboard.
- Added a zero-browser native WPF secondary-screen driving dashboard inside `NagiLauncher.exe` (`NativeDashboardWindow`, direct WebSocket 30/60 FPS vector track map and 15s telemetry curve, disconnect freeze, F11 fullscreen) plus a one-click Windows Graphics settings helper so the dashboard can be pinned to an iGPU with zero dedicated GPU VRAM usage.
- Upgraded lap analysis and native dashboard ergonomics: added distance-aligned lap-vs-reference comparison (`Δt` green/red band curve, solid-vs-dashed telemetry overlay, distance-thirds delta summary), switchable Input/Speed/Plain track-map heatmaps with live curve-to-map cursor sync, interactive lap-time progression charts with running PB step envelope (`/history` and `/history/session/:id`, backed by `GET /api/history/progression` and `peers` in `GET /api/laps/:id`), and native WPF secondary-monitor geometry/fullscreen/FPS/KM/H-MPH persistence with unplugged-display safe fallback and direct launcher quick entries (`原生驾驶屏`, `历史与对比`).
- Added one-click PowerShell scripts (`Build-NagiMotorsport.ps1`, `Start-NagiMotorsport.ps1`, `Stop-NagiMotorsport.ps1`, `Install-SimHubBridge.ps1`), architecture & telemetry matrix documentation, GitHub templates, and CI workflow.
