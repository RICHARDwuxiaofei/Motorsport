# Real-Game Verification Guide & Known Boundaries

Nagi Motorsport v0.1.0 has passed unit, Windows shared-memory/pipe synthetic tests, service integration tests, crash-recovery tests, and Playwright browser verification across `2560×1440`, `1920×1080`, and `1366×768`. **Synthetic tests never replace live driving verification.**

## Verification Status Summary

| Area | Status | Evidence |
| --- | --- | --- |
| Windows read-only MMF, tear rejection, 60 Hz monotonic clock | Automated PASS | `tests/Checks` using synthetic Windows named mappings |
| L0 Brotli/SHA-256 chunks, L1 Parquet/CSV, L2 SQLite WAL, crash recovery, verify/reparse | Automated PASS | `tests/Checks` + `tests/service.mjs` (including hard-kill recovery) |
| SimHub Bridge compilation (`.NET Framework 4.8`) & current-user named pipe | Automated PASS | `Install-SimHubBridge.ps1 -BuildOnly` + `tests/Checks` |
| Driver Dashboard, GridStack Editors, Transparent OBS Overlay, History/Lap/Challenge/Settings | Automated PASS | Playwright E2E (`src/Web/e2e/browsers.mjs`) + manual screenshot review |
| LAN viewer isolation & redaction | Automated PASS | `ServerChecks` + `tests/service.mjs` |
| **Assetto Corsa EVO `0.10.2` live in-car driving** | **Pending real drive** | Requires launching EVO and completing live laps |
| **Assetto Corsa (AC1) & DiRT 4 live driving** | **Pending real drive** | Requires launching each game |
| **OBS Studio / Bilibili Live real capture & Dual-PC LAN** | **Pending user setup** | Verified in headless Chromium; test inside live OBS scene |
| **SimHub live plugin loading** | **Pending user setup** | SimHub installation not present during development |

---

## Known Limitations & Items to Check During First EVO Drive

1. **EVO `0.10.2` shared-memory struct offsets**: `Kunos.cs` maps the known EVO prefix layout (`Local\acevo_pmf_physics`, `Local\acevo_pmf_graphics`, `Local\acevo_pmf_static`). Kunos updates during Early Access may shift offsets or page sizes. Raw L0 `.nagi` chunks preserve full page bytes so decoders can be adjusted later without losing recorded sessions.
2. **EVO direct sector timing**: Direct EVO shared memory sector splits are not yet confirmed on `0.10.2` and display `N/A` unless supplemented by SimHub. Nagi Motorsport never fabricates equal-distance fake sectors.
3. **EVO lap validity timing (`3121` / `2849`)**: Confirm in-car that track-limit cuts invalidate `LapValid` immediately and that `LapTracker` marks the crossed lap `Invalid` rather than `Valid`. If the game does not populate a validity bit on a given build, laps remain `Pending` and are never credited to the 1000-lap challenge.
4. **EVO GT3 car ID whitelist**: `ChallengeRules.IsGt3` uses an explicit normalized ID whitelist to prevent road cars or cup variants from polluting the 1000-lap GT3 challenge. Check the exact `车辆` string reported on `/debug` for your chosen EVO GT3 car on Nürburgring GP and add its exact identifier to `src/Core/ChallengeRules.cs` if EVO uses a new naming variant.
5. **DiRT UDP**: DiRT 4 / Rally UDP `extradata=3` does not transmit track names or tyre pressures; those fields remain `N/A` by design.

---

## Step-by-Step First Live Assetto Corsa EVO Test

This procedure runs strictly in **normal Practice mode** and will **not** affect the formal 1000-lap challenge.

1. **Start Nagi Motorsport in Practice mode**:
   ```powershell
   .\Start-NagiMotorsport.ps1 -AppWindow
   ```
   Open `/debug` on your second monitor first. Confirm the top badge shows `练习` (not `DEMO`) and status is `等待游戏`.

2. **Launch Assetto Corsa EVO** and enter a solo practice session (e.g. Nürburgring GP in a GT3 car).

3. **Verify `/debug` live signals**:
   - Confirm `来源` is `ACEVO` and check reported `物理 / 计时 / 静态 (B)` page sizes.
   - Check `轮询频率` (`<= 60 Hz`), `唯一帧频率`, `物理页变化`, and `计时页变化`.
   - Record the exact `车辆` and `赛道` strings shown in `数据源 · SESSION`.
   - Verify `油门 / 刹车 / 离合` reach `0%`–`100%`, `挡位` matches HUD (`R / N / 1..6`), and steering angle sign matches left/right turn.
   - Verify `坐标来源` (`Player` or `Contacts`) and world coordinates update smoothly as you drive.

4. **Drive at least two full laps**:
   - Complete **1 clean valid lap** from start/finish to start/finish (not out-lap from pits).
   - Deliberately trigger a **track-limits invalidation** on a second lap and cross the finish line.
   - Switch to `/dashboard` on the second screen and verify the track map builds automatically after the first full lap, live delta updates, and the lap flag reflects valid/invalid.

5. **Exit the session & restart Nagi Motorsport**:
   - Return to EVO menu / exit EVO, verify `/debug` ends the session cleanly (`STANDBY`).
   - Run `.\Stop-NagiMotorsport.ps1`, then `.\Start-NagiMotorsport.ps1`.
   - Open `/history`, verify the session persisted with both the valid lap (`有效`) and invalid lap (`无效`), inspect `/history/lap/:id` telemetry curves, and click `校验完整性`.
   - Open `/challenge` and verify official challenge progress remains `0 / 1000` (proving practice runs never pollute the formal challenge).

> Do not attach raw `.nagi` files, private `config/config.json`, or unredacted game logs to public GitHub issues.
