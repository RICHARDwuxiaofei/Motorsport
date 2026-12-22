# Changelog

## 0.1.0 · Unreleased

### Core & Telemetry Acquisition
- Initialized the local-first public repository with `.gitignore`, Git hooks, `scripts/public_check.py`, and Gitleaks history scanning.
- Implemented read-only Windows shared-memory readers for Assetto Corsa EVO (`Local\acevo_pmf_*`) and Assetto Corsa (`Local\acpmf_*`) with per-page freshness checks and torn-frame rejection.
- Added monotonic 60 Hz sampling ceiling (`SamplingClock`), optional SimHub `.NET Framework 4.8` Named Pipe bridge (`src/SimHubBridge`), DiRT UDP `extradata=3` decoder, isolated synthetic Demo circuit, and offline L0 recording playback.
- Implemented `LapTracker` with crossing correlation, pre-crossing invalidation latching, discontinuity handling, `RouteBuilder` world-coordinate track maps, and manual Nürburgring GP GT3 1000-lap challenge rules.

### Storage & Local Service
- Implemented three-tier storage: L0 Brotli-compressed raw chunks with SHA-256 digests, L1 typed Parquet & CSV exports, and L2 SQLite WAL history with crash recovery, integrity verification, and L1 re-parsing.
- Built the decoupled ASP.NET Core local service (`src/Server`) with bounded 120-frame backpressure channel, multi-rate WebSocket streams (`/ws/driver`, redacted `/ws/overlay`), strict loopback vs optional private-LAN viewer isolation, server-side layout storage, and 1 Hz hardware monitoring.

### Workstation UI, Editors & Tooling
- Built the dark engineering workstation UI: live driver `/dashboard` (fullscreen, 17 registered widgets, live track map, uPlot telemetry curve), transparent `/overlay` for OBS Browser Source, and `/debug` diagnostics.
- Built independent GridStack.js 24×24 layout editors (`/editor` and `/overlay/editor`) with drag/resize, widget inspector & library, presets, undo/redo, lock, JSON import/export, and cross-window save conflict checks.
- Built `/history`, `/history/session/:id`, `/history/lap/:id`, `/challenge`, and `/settings` pages with filtering, lap telemetry & trajectory visualization, export/verify/reparse actions, and OBS setup guidance.
- Added one-click PowerShell scripts (`Build-NagiMotorsport.ps1`, `Start-NagiMotorsport.ps1`, `Stop-NagiMotorsport.ps1`, `Install-SimHubBridge.ps1`), architecture & telemetry matrix documentation, GitHub templates, and CI workflow.
