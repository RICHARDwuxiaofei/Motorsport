# Nagi Motorsport

[中文上车指南](docs/quick-start.zh-CN.md) · [Verification checklist](docs/real-game-verification.md) · [Telemetry support](docs/telemetry-matrix.md)

**Nagi Motorsport** is a local-first sim racing telemetry workstation built for Windows x64. It focuses on **Assetto Corsa EVO (P0)** with additional support for **Assetto Corsa (P1)**, **DiRT Rally / DiRT Rally 2.0 / DiRT 4 (P2)**, and an optional **SimHub Bridge** plugin.

- **Local-only telemetry**: zero cloud upload, zero telemetry phone-home, strict separation between personal runtime data and public source code.
- **Bounded 60 Hz acquisition**: monotonic sampling clock capped at 60 Hz, read-only Windows shared memory (`OpenExisting`), non-blocking capture thread, bounded backpressure queue, and crash-recoverable storage.
- **Three-tier storage (L0 / L1 / L2)**: Brotli-compressed raw snapshots with SHA-256 checksums (`.nagi`), typed columnar Parquet files, and SQLite WAL indexes with integrity verification and re-parsing.
- **Manual 1000-lap GT3 challenge**: isolated from ordinary practice, Demo, and Replay modes. Only manually armed, game-confirmed valid Assetto Corsa EVO Nürburgring GP GT3 laps are credited.
- **Engineering workstation UI & transparent OBS Overlay**: dual-screen dark telemetry dashboard, independent GridStack.js drag-and-resize layout editors for driver and broadcast views, historical lap analysis, and an isolated read-only transparent overlay for OBS / Bilibili Live.

> **v0.1.0 in development.** Real EVO 0.10.2 practice capture, archive readback and GP map reconstruction have been observed. A qualifying in-game GT3 challenge, exact HUD agreement and live broadcast acceptance remain open. See the [verification checklist](docs/real-game-verification.md).

---

## Quick Start (Windows x64)

### Prerequisites

- Windows 10 / 11 x64
- [.NET 10 SDK](global.json) (or project-local SDK under `.tools/dotnet`)
- Node.js 22+ and npm for the React / Vite client
- Windows PowerShell 5.1 or PowerShell 7 for the launch scripts. Install both to run the two-shell regression suite.
- *(Optional)* .NET Framework 4.8 Developer Pack + local SimHub installation, only if building the optional SimHub Bridge

### Desktop Launcher & One-Click Start / Stop

Open **Nagi Motorsport Launcher** for daily use. Choose Demo first to check the dashboard without starting a real recording. Practice waits for a supported game. Replay reads a local raw file or session directory in isolation. The launcher also controls the optional SimHub, DiRT and LAN inputs, opens an app window, and copies the OBS address.

```powershell
# Create a "Nagi Motorsport" shortcut on your Desktop (builds the launcher automatically)
.\Create-DesktopShortcut.ps1

# Or open the desktop launcher directly from PowerShell
.\Start-NagiLauncher.ps1
```

After a source update, stop the service and close the launcher before rebuilding with `.\Build-NagiMotorsport.ps1`. Running processes keep their existing code until restarted. If Windows reports a locked executable, close that copy and rebuild.

You can also start the service directly from the project root. Pick one of the following start commands. The script builds missing files, waits for the new server to report ready, then opens the dashboard.

```powershell
# Start real Practice mode (waits for Assetto Corsa EVO / AC / DiRT / SimHub)
.\Start-NagiMotorsport.ps1

# Open the dashboard in a clean frameless app window (ideal for a second monitor)
.\Start-NagiMotorsport.ps1 -AppWindow

# Start isolated synthetic DEMO mode (never writes to Practice or Challenge data)
.\Start-NagiMotorsport.ps1 -Demo

# Replay a previously recorded L0 .nagi chunk or session folder (isolated Replay mode)
.\Start-NagiMotorsport.ps1 -Replay ".\my recordings\session-or-chunk.nagi"

# Gracefully flush storage and stop the background server
.\Stop-NagiMotorsport.ps1
```

Use `-NoBrowser` to suppress the browser and `-Foreground` to keep the process in the terminal. Stop the current instance before changing ports. The scripts verify identity, process creation time and port. If a stop is refused, check which instance is running. Use `-Force` only after a graceful stop times out. It can discard the final uncommitted samples and cannot override an identity mismatch.

### Before your first challenge

1. Start Practice. Open `/challenge` between sessions, create the challenge once and arm it. The service starts disarmed after every restart.
2. In Assetto Corsa EVO select a [supported GT3 race car](src/Core/ChallengeRules.cs) and Nürburgring GP. Watch the header for **正式计圈中**. **挑战待命** means the service is waiting for a qualifying session. Check any car, layout or data source warning before driving.
3. Complete a flying lap. A confirmed game-valid lap advances the official counter. The challenge page updates as results are committed.

| View | Includes | Effect on the official 1000 |
| --- | --- | --- |
| **严格有效圈** · ValidOnly | Confirmed valid laps from qualifying sessions | Advances official progress and can set an official best |
| **训练完整圈** · Completed | The same valid laps plus fully timed game-invalid laps | Shows the training total and best separately. An invalid result earns no official credit |

The selected view changes the labeled dashboard and broadcast widget and the filtered list. The top of `/challenge` always shows the official total. Switching views does not reclassify stored evidence. For a private test without altering real standings, follow the [isolated rehearsal](docs/real-game-verification.md#2-rehearse-the-challenge-away-from-real-standings).

### Reproducible Local Build & Automated Verification

The [manual Windows workflow](.github/workflows/ci.yml) checks the SHA-256 checkout, public history, docs, WPF build, core checks, both PowerShell versions, service integration and headless Chromium. For local verification, start with a fresh checkout or close all running copies before rebuilding.

```powershell
# Build the web client, server and launcher, then run the core checks
.\Build-NagiMotorsport.ps1

# Run full service integration suite (WebSocket isolation, exports, verify/reparse, crash recovery)
node tests/service.mjs

# Exercise startup, paths with spaces and shutdown guards in both PowerShell versions
node tests/launcher.mjs

# Download the browser once if Chromium and Chrome are unavailable
.\src\Web\node_modules\.bin\playwright.cmd install chromium --only-shell

# Run Playwright browser E2E suite (dashboard, editors, history, challenge, overlay, reconnect)
npm.cmd --prefix src/Web run test:e2e

# Verify local links, reviewed screenshots and image metadata
python tests/docs.py

# Optional 15-minute synthetic stability test with driver and viewer connected
node tests/soak.mjs 900
```

---

## Pages & Routes

| Route | Purpose |
| --- | --- |
| `/dashboard` | Live driver telemetry workstation (fullscreen supported, 2560×1440 / 1920×1080 / 1366×768) |
| `/editor` | Driver layout editor (GridStack 24×24 drag/resize, presets, undo/redo, lock, JSON import/export) |
| `/overlay` | Standalone transparent OBS Browser Source (`1920×1080`, redacted spectator fields only) |
| `/overlay/editor` | Independent broadcast overlay layout editor (does not affect driver layouts) |
| `/history` | Session archive with date, game, car, and track filters |
| `/history/session/:id` | Session overview curve, valid/invalid/pending laps, events, CSV/Parquet/L0 export, integrity verify & reparse |
| `/history/lap/:id` | Single-lap telemetry curve, channel/unit toggles, and driven world-coordinate path |
| `/challenge` | Nürburgring GP GT3 1000-lap official challenge progress, rules, and manual arm/pause controls |
| `/settings` | Read-only runtime parameters, OBS setup helper, privacy boundaries, and third-party notices |
| `/debug` | Live acquisition diagnostics (poll/unique/physics/graphics Hz, page sizes, queue depth, hardware, Demo/Replay controls) |

---

## Configuration & Optional LAN Broadcast

The launcher reads `config/config.json`. On a fresh install, use its defaults or copy [config/config.example.json](config/config.example.json). Command-line options take priority over the [environment overrides](.env.example), followed by the configuration file. The application reads process environment variables directly.

**Recovering settings.** When a changed configuration is saved, its previous validated version goes to `.local/config.previous.json`. A missing file allows first-run defaults. A malformed or externally changed file blocks automatic saves and service starts.

1. Repair the JSON and click **重新载入** to reload it. Preserve the original data directory to keep seeing the same history.
2. Alternatively, choose **恢复备份** if available. Confirming restores a validated backup and keeps the displaced file in `.local/config.replaced-*.json`.
3. Restart a running service for changed settings to take effect. Keep all of these files private.

A minimal local configuration follows.

```json
{
  "dataDirectory": "data",
  "port": 5279,
  "sampleHz": 60,
  "simHub": true,
  "dirtGame": null,
  "dirtPort": 20777,
  "lan": {
    "enabled": false,
    "bindAddress": null,
    "viewerAddress": null,
    "port": 5280
  }
}
```

### OBS / Bilibili Live Browser Source Setup

1. Add a **Browser Source** in OBS Studio or Bilibili Live.
2. Set **URL** to `http://127.0.0.1:5279/overlay` (for single-PC streaming).
3. Set **Width** `1920`, **Height** `1080`, and **FPS** `60` (or `30`).
4. No custom CSS is needed — `/overlay` enforces a transparent background (`rgba(0, 0, 0, 0)`), no scrollbars, and zero editor controls.
5. Changes saved in `/overlay/editor` sync automatically to open Browser Sources over WebSocket.

### Dual-PC LAN Streaming (Opt-In)

LAN access is **disabled by default**. To display `/overlay` on a dedicated streaming laptop over your private LAN:

1. In local `config/config.json`, set `"lan": { "enabled": true, "bindAddress": "<HOST_LAN_IP>", "viewerAddress": "<VIEWER_LAN_IP>", "port": 5280 }`.
2. Both addresses must be distinct private RFC 1918 IPv4 addresses, and the viewer port must differ from the local management port.
3. The viewer listener strictly admits **only** read-only `GET /overlay`, `/assets/*`, `/api/viewer/layout`, and `/ws/overlay` from the exact configured `viewerAddress`. Management APIs, history, diagnostics, driver settings, and raw telemetry remain bound exclusively to `127.0.0.1:5279`.

---

## Optional SimHub Bridge

Direct shared memory is the primary source for Assetto Corsa EVO and Assetto Corsa. SimHub is completely optional and acts as a secondary field supplement (e.g. sector splits when absent from direct pages) or fallback bridge for supported titles:

```powershell
# Verify compilation against a local SimHub installation without modifying it
.\Install-SimHubBridge.ps1 -BuildOnly -SimHubDir "<PATH_TO_SIMHUB>"

# Build and install Nagi.Motorsport.Plugin.dll into SimHub (close SimHub first)
.\Install-SimHubBridge.ps1 -SimHubDir "<PATH_TO_SIMHUB>"

# Remove the bridge plugin (backs up removed DLL into .local/bridge-backups)
.\Install-SimHubBridge.ps1 -Uninstall -SimHubDir "<PATH_TO_SIMHUB>"
```

---

## UI preview

The Windows launcher preview uses built-in defaults and an offline status. The browser captures use the synthetic Demo circuit. Hardware counters, local paths and personal records are excluded.

![Windows launcher with default settings](docs/screenshots/launcher-preview.png)

| Driver Dashboard (`/dashboard`) | Transparent OBS Overlay (`/overlay`) |
| --- | --- |
| ![Driver Dashboard](docs/screenshots/dashboard-demo.png) | ![OBS Overlay](docs/screenshots/overlay-demo.png) |

| GridStack Layout Editor (`/editor`) | Lap Telemetry & Path (`/history/lap/:id`) |
| --- | --- |
| ![Layout Editor](docs/screenshots/editor-demo.png) | ![Lap Telemetry](docs/screenshots/lap-telemetry-demo.png) |

![1000-Lap Challenge](docs/screenshots/challenge-demo.png)

---

## Documentation

- [Architecture & Data Flow](docs/architecture.md)
- [Per-Game Telemetry Field Support Matrix](docs/telemetry-matrix.md)
- [Real-Game Verification Guide & Known Boundaries](docs/real-game-verification.md)
- [Telemetry Source Research & Open-Source Assessment](docs/research/telemetry-sources.md)
- [Third-Party Dependencies & License Inventory](docs/dependencies.md)
- [Contributing & Public Repository Security Checks](CONTRIBUTING.md)
- [Changelog](CHANGELOG.md)

---

## Privacy, Security & License

- **Privacy**: Local configs (`config/config.json`, `.env`), raw telemetry (`data/`), databases, recordings, logs, and local tools are excluded by `.gitignore` and enforced by `.githooks` + `scripts/public_check.py` + Gitleaks.
- **License**: Released under the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE) (`LicenseRef-MITNC-1.0`, custom source-available terms granting MIT-style rights to everyone except Anthropic, PBC and its affiliates). Third-party runtime notices are tracked in [docs/dependencies.md](docs/dependencies.md) and served locally at `/notices`.
