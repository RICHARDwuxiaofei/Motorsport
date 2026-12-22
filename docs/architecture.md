# Nagi Motorsport Architecture

## System Overview

Nagi Motorsport runs as a single local Windows process (`src/Server`, ASP.NET Core on .NET 10) hosting the compiled React / TypeScript / Vite static client (`wwwroot/`). Acquisition, persistence, real-time state fan-out, driver UI, and spectator broadcast output are strictly decoupled so a closed or crashed browser never interrupts telemetry recording.

```mermaid
flowchart LR
  subgraph Sources["Telemetry Sources"]
    EVO["AC EVO Shared Memory (Read-Only)"]
    AC["AC Shared Memory (Read-Only)"]
    DIRT["DiRT UDP Loopback (264B)"]
    HUB["SimHub Bridge (Current-User Pipe)"]
    DEMO["Isolated Demo / L0 Replay"]
  end

  subgraph Acquisition["Producer Thread (<= 60 Hz)"]
    CLK["SamplingClock (Monotonic)"]
    ARB["LiveInput Arbitration"]
    DEC["Decoder -> Sample"]
  end

  subgraph Pipeline["Bounded Backpressure"]
    CH["Bounded Channel (120 frames)"]
    REC["Recorder + LapTracker + RouteBuilder"]
  end

  subgraph Storage["Three-Tier Persistence (Mode-Isolated)"]
    L0["L0 Raw Chunks (.nagi, Brotli + SHA-256)"]
    L1["L1 Normalized Columns (.parquet)"]
    L2["L2 Index & Totals (SQLite WAL)"]
  end

  subgraph Serving["Isolated HTTP / WebSocket Listeners"]
    DRV["Loopback 127.0.0.1:5279 (/dashboard, /editor, /history, /challenge, /debug, /ws/driver)"]
    OBS["Optional Viewer Port 5280 (/overlay, /api/viewer/layout, /ws/overlay)"]
  end

  EVO --> ARB
  AC --> ARB
  DIRT --> ARB
  HUB --> ARB
  DEMO --> DEC
  CLK --> ARB --> DEC
  DEC --> CH --> REC
  REC --> L0
  REC --> L1
  REC --> L2
  DEC --> DRV
  REC --> DRV
  DEC --> OBS
  REC --> OBS
```

---

## Project Layout

| Directory | Responsibility |
| --- | --- |
| `src/Core` | Normalized `Sample` contract, `LapTracker`, `ChallengeRules`, `RouteBuilder`, `Run`/`Lap`/`Statistics` records |
| `src/GameAdapters` | Read-only Windows shared memory (`SharedPages`), Kunos (`Kunos`), DiRT UDP (`Dirt`), SimHub pipe (`SimHub`), `SamplingClock`, `Decoder`, synthetic `Demo` |
| `src/Storage` | L0 chunk files (`ChunkFile`), L1 Parquet/CSV projection (`Columns`), SQLite WAL index (`Journal`, `History`), chunk batching (`Recorder`), verify & reparse (`Integrity`) |
| `src/Server` | ASP.NET Core host (`Program`), CLI/JSON options (`Options`), access & CSP enforcement (`Access`), REST routes (`Api`), capture orchestration (`CaptureService`, `LiveInput`, `Live`), multi-rate WebSocket (`Streaming`), layout persistence (`LayoutStore`), archive export (`Archive`), L0 playback (`Playback`), 1 Hz hardware monitor (`Hardware`) |
| `src/SimHubBridge` | Optional `.NET Framework 4.8` SimHub plugin (`BridgePlugin`) sending bounded whitelisted JSON over a current-user named pipe |
| `src/Web` | React 19 + TypeScript + Vite frontend (Dashboard, GridStack Editors, Transparent Overlay, History/Lap analysis with uPlot, Challenge, Settings, Diagnostics) |
| `tests/Checks` | C# unit & Windows integration checks (real synthetic shared memory, named pipes, Parquet/WAL/recovery, access control) |
| `tests/` | Node service integration (`service.mjs`) and long-running soak/heap verification (`soak.mjs`) |

---

## Core Engineering Invariants

### 1. Non-Intrusive Acquisition & 60 Hz Ceiling

- Shared memory mappings (`Local\acevo_pmf_*` and `Local\acpmf_*`) are opened strictly read-only via `MemoryMappedFile.OpenExisting` and released between polls. Nagi Motorsport never creates game mappings, modifies game files, or injects into game processes.
- Dynamic pages verify their header `PacketId` before and after copying; torn reads are discarded and counted in diagnostics.
- `SamplingClock` paces polling with a monotonic `Stopwatch` at `1..60 Hz` without catch-up bursts. Identical payloads are deduplicated and never duplicated to fabricate a higher sample rate.
- `LiveInput` arbitrates priority: **EVO Direct > AC Direct > DiRT UDP > SimHub standalone**. When SimHub runs alongside a direct source, `SimHub.Matches` requires identical game, car, track, layout, completed lap count, and a `<= 350 ms` current-lap window before filling only missing fields (`Supplement = "SimHub"`). Auxiliary bridge data **never** overrides direct lap validity.

### 2. Decoupled Bounded Storage & Crash Recovery

- The producer thread never touches SQLite, disk I/O, compression, or WebSockets. It writes `Reading(Snapshot, Sample)` into a 120-frame bounded channel (2 seconds at 60 Hz). If the channel fills, the frame is counted as dropped and `Recorder.Interrupt()` marks a discontinuity so incomplete segments cannot be certified as valid laps.
- **L0 (`.nagi`)**: Full raw shared-memory/UDP/bridge snapshots with monotonic microseconds and UTC milliseconds, Brotli-compressed per chunk with SHA-256 checksums. Stored under `data/<mode>/runs/<sessionId>/`.
- **L1 (`.parquet`)**: Typed columnar projection written alongside each L0 chunk and indexed by SHA-256 digest in SQLite `sidecars`. Can be rebuilt deterministically from L0 via `POST /api/sessions/{id}/reparse` without altering saved lap verdicts or challenge ledger records.
- **L2 (`nagi.sqlite`, WAL + `synchronous=FULL`)**: Stores games, vehicles, tracks, sessions, laps, events, daily activity, cached routes, challenge metadata, and reserved `video_links` schema for future replay synchronization.
- On startup, `Journal.RecoverAsync` holds an exclusive `writer.lock`, scans unfinished sessions, re-indexes any durable `.nagi` chunks written before an unexpected crash, marks the session `Recovered` (or `IntegrityError` if corrupted), and rejects tampered digests.

### 3. Lap Validation & 1000-Lap Challenge Isolation

- `LapTracker` handles frame-skewed finish crossings (`completed` counter, `currentMs` reset, `progress` wrap) across a 450 ms correlation window with a 2 s cooldown, latching any pre-crossing invalidation so a fresh valid flag on the next lap never hides a cut.
- Every lap receives an explicit `Verdict`: `Valid`, `Invalid`, `Pending`, or `Incomplete`, alongside a structured `Reason`. Invalid and incomplete laps retain full L0/L1 telemetry.
- Official 1000-lap challenge credits require **all** of:
  1. `CaptureMode.Practice` (isolated `data/practice/` directory)
  2. Manually created and explicitly armed challenge state (auto-disarms on server restart)
  3. Direct `ACEVO` shared memory source (`Wire.Evo`)
  4. Exact Nürburgring GP layout (`5000–5300 m`, excluding Nordschleife and freeroam)
  5. Explicit GT3 race car whitelist in `ChallengeRules.IsGt3`
  6. `Verdict.Valid` (`GameConfirmed`: full coverage, no pit entry, player-controlled, zero discontinuities, coherent official lap time)

### 4. Multi-Rate Real-Time Streaming & Viewer Isolation

- `Streaming` pushes independent per-client latest-value messages over WebSocket:
  - High-rate drive frames (`drive`, up to 60 Hz on new observations)
  - Medium-rate vehicle state (`vehicle`, ~10 Hz)
  - Low-rate statistics & diagnostics (`stats`, `diagnostics`, 1 Hz)
  - Event-driven `session`, `map`, `event`, and `layout` invalidation signals
- `Access.Filter` enforces strict security boundaries:
  - Loopback management port (`127.0.0.1:5279`) checks loopback local/remote IPs, Host header, `Origin` / `Sec-Fetch-Site`, CSP (`default-src 'none'`, self-hosted fonts only), and `X-Nagi-Request: local` on all non-GET mutations.
  - Optional LAN viewer port (`5280`) is disabled by default and, when enabled, permits **only** read-only access to the 4 `ViewerEndpoint` routes from the single configured private IPv4 `viewerAddress`.
  - `/ws/overlay` and `/api/viewer/layout` project dedicated redacted DTOs — never emitting driver diagnostics, hardware stats, local file paths, preset names, private car identifiers, or full `Sample`/`Snapshot` objects.

### 5. Reserved Extension Points (Not Yet Active in v0.1.0)

- `video_links` SQLite table reserves `session_id`, `file_ref`, `platform`, `stream_url`, `replay_url`, `start_utc_ms`, `end_utc_ms`, and `offset_ms`.
- All frames record both monotonic `MonoUs` and wall-clock `UtcMs` for future video synchronization, distance-aligned corner analysis, DuckDB/Polars batch analytics, and optional public web sync.
