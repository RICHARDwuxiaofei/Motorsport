# Telemetry Field Support Matrix

Every missing or unavailable field is stored as `null` and rendered as `N/A`. Nagi Motorsport never fabricates zero values for unsupported channels and never displays simulated data during real driving sessions.

## Legend

- **Direct**: Read directly from game shared memory or loopback UDP (`src/GameAdapters/Kunos.cs`, `Dirt.cs`).
- **Bridge**: Supplied via optional SimHub Named Pipe plugin (`src/GameAdapters/SimHub.cs`, `src/SimHubBridge/BridgePlugin.cs`).
- **Supplement**: Filled from SimHub Bridge when running alongside a matching direct source without overwriting direct values.
- **Derived**: Calculated by `LapTracker`, `RouteBuilder`, or `Journal` from valid recorded frames.
- **N/A**: Not exposed by the source; remains `null`.

> **Evidence for EVO 0.10.2.** A local review of real practice archives confirmed readable inputs, position, lap timing, both validity states and GP route reconstruction. These observations do not certify every offset against the HUD or prove an eligible GT3 challenge. The [checklist](real-game-verification.md) separates recorded evidence from synthetic coverage and pending checks.

---

## 1. Driving Inputs

| Field (`Sample`) | Unit | AC EVO (Direct) | AC (Direct) | DiRT 4 / DR / DR2 (UDP/3) | SimHub Bridge |
| --- | --- | --- | --- | --- | --- |
| `Throttle` | `0..1` | Direct | Direct | Direct | Bridge |
| `Brake` | `0..1` | Direct | Direct | Direct | Bridge |
| `Clutch` | `0..1` | Direct | Direct | Direct | Bridge |
| `Handbrake` | `0..1` | Direct | N/A | N/A | Bridge |
| `Steer` | `deg` | Direct (`steer_degrees` at 156 -> physics fallback) | Direct | N/A | Bridge |
| `SteeringInput` | `-1..1` | Direct (`steering_percent` -> physics fallback) | N/A | Direct | Bridge |
| `Gear` | `-1=R, 0=N, 1+` | Direct with graphics fallback when paused or physics gear is zero | Direct | Direct | Bridge |

## 2. Vehicle Dynamics

| Field (`Sample`) | Unit | AC EVO (Direct) | AC (Direct) | DiRT 4 / DR / DR2 (UDP/3) | SimHub Bridge |
| --- | --- | --- | --- | --- | --- |
| `Speed` | `km/h` | Direct | Direct | Direct | Bridge |
| `Rpm` | `rpm` | Direct with paused graphics fallback. Out-of-range live RPM stays unavailable | Direct | Direct | Bridge |
| `MaxRpm` | `rpm` | Direct / Supplement | Direct / Supplement | Direct | Bridge |
| `Location` (`X, Y, Z`) | `m` | Direct (Player ID match -> 4-wheel contacts fallback) / Supplement | Direct / Supplement | Direct | Bridge |
| `Progress` | `0..1` | Direct | Direct | Direct (`distance / length`) | Bridge |
| `Velocity` `[3]` | `m/s` | Direct | Direct | Direct | N/A |
| `LocalVelocity` `[3]` | `m/s` | Direct | Direct | N/A | N/A |
| `AccelerationG` `[3]` | `g` | Direct | Direct | Direct (`Lat`, `N/A`, `Lon`) | N/A |
| `AngularVelocity` `[3]` | `rad/s` | Direct | Direct | N/A | N/A |
| `AttitudeRad` `[3]` | `rad` | Direct | Direct | N/A | N/A |
| `WheelSpeed` `[4]` | `rad/s` | Direct | Direct | N/A | N/A |
| `WheelLoad` `[4]` | `N` | Direct | Direct | N/A | N/A |
| `WheelSlip` `[4]` | ratio | Direct | Direct | N/A | N/A |
| `SlipRatio` `[4]` | ratio | Direct | N/A | N/A | N/A |
| `SlipAngleRad` `[4]` | `rad` | Direct | N/A | N/A | N/A |
| `Suspension` `[4]` | `m` | Direct | Direct | Direct (mm -> m) | N/A |
| `CamberRad` `[4]` | `rad` | Direct | Direct | N/A | N/A |
| `RideHeight` `[2]` | `m` | Direct | Direct | N/A | N/A |
| `Drs` | `0..1` | Direct | Direct | N/A | N/A |
| `ForceFeedback` | ratio/Nm | Direct | Direct | N/A | N/A |

## 3. Tyres, Brakes & Vehicle State

| Field (`Sample`) | Unit | AC EVO (Direct) | AC (Direct) | DiRT 4 / DR / DR2 (UDP/3) | SimHub Bridge |
| --- | --- | --- | --- | --- | --- |
| `Pressure` `[4]` | `psi` | Direct (physics -> `SMEvoTyreState` fallback) / Supplement | Direct / Supplement | N/A | Bridge (converted to psi) |
| `TyreCore` `[4]` | `°C` | Direct (physics -> `SMEvoTyreState` fallback) / Supplement | Direct / Supplement | N/A | Bridge (converted to °C) |
| `TyreSurface` `[4]` | `°C` | Direct | N/A | N/A | N/A |
| `TyreInside/Middle/Outside` `[4]` | `°C` | Direct (physics -> `SMEvoTyreState` fallback) | Direct | N/A | N/A |
| `Wear` `[4]` | game unit | Direct / Supplement (all-zero -> `null`) | Direct / Supplement | N/A | Bridge |
| `BrakeTemp` `[4]` | `°C` | Direct (physics -> `SMEvoTyreState` fallback) / Supplement | Direct / Supplement | Direct | Bridge |
| `BrakeTorque` / `PadLife` / `DiscLife` `[4]` | `Nm` / `0..1` | Direct | N/A | N/A | N/A |
| `Fuel` / `FuelCapacity` | `L` | Direct / Supplement | Direct / Supplement | N/A | Bridge (litres only) |
| `FuelPerLap` / `FuelLaps` | `L` / laps | Direct | N/A | N/A | N/A |
| `FuelPressure` / `BatteryVoltage` | `bar` / `V` | Direct | N/A | N/A | Bridge (`BatteryVoltage`) |
| `Coolant` / `TurboBar` | `°C` / `bar` | Direct | Direct (`TurboBar`) | N/A | Bridge |
| `Tc` / `Abs` (level) | int | Direct / Supplement | N/A / Supplement | N/A | Bridge |
| `TcActive` / `AbsActive` | bool | Direct from activity flags, intervention values and HUD bits | Direct | N/A | Bridge |
| `BrakeBias` / `EngineMap` / `EngineBrake` | ratio / int | Direct | Direct (`BrakeBias`, `EngineBrake`) | N/A | Bridge |
| `Damage` `[5]` / `SuspensionDamage` `[4]` | `0..1` | Direct | Direct (`Damage`) | N/A | N/A |

## 4. Timing, Laps & Challenge Eligibility

| Field / Metric | AC EVO (Direct) | AC (Direct) | DiRT 4 / DR / DR2 (UDP/3) | SimHub Bridge |
| --- | --- | --- | --- | --- |
| `CurrentMs` / `LastMs` | Direct | Direct | Direct | Bridge |
| `BestMs` (session) | Direct + Derived | Direct + Derived | Derived | Bridge + Derived |
| `DeltaMs` (live delta) | Direct | N/A | N/A | Bridge |
| `PredictedMs` / `IdealMs` | Direct | N/A | N/A | N/A |
| `Completed` (lap counter) | Direct | Direct | N/A | Bridge |
| `Sector` / `SplitsMs` `[3]` | Supplement (not yet confirmed on direct EVO 0.10.2) | Direct (`Sector`) / Supplement | N/A | Bridge |
| `LapValid` | Direct graphics flags `3121` / `2849`. Both states observed, exact HUD transition timing pending | N/A (laps marked `Pending`) | N/A (open stage) | Bridge (never overwrites direct) |
| `InPit` / `InPitBox` / `PitLimiter` | Direct | Direct | N/A | Bridge |
| `TyresOut` / `Flag` | Direct | Direct | N/A | N/A |
| `PlayerControlled` | Direct (player handle + AI flag) | Direct (AI flag) | N/A | Bridge (`!Spectating`) |
| **Today / personal / session best and last delta** | Derived by game, car, track and layout | Derived | Derived | Derived |
| **Official 1000-lap GP GT3 count and best** | Armed direct EVO session, confirmed closed GP layout of 5000–5300 m, recognized GT3 race car and game-confirmed valid lap | Excluded | Excluded | Excluded |
| **Training complete count and best** | Same session criteria. Adds complete game-invalid laps with confirmed timing. No inferred cause of invalidation | Excluded | Excluded | Excluded |

The driver can choose which series appears in the dashboard and spectator widget. Neither series accepts ordinary practice, Demo, Replay, unconfirmed finishes, gaps, pit laps or AI driving. See the [storage codes and API contract](architecture.md#3-lap-validation--1000-lap-challenge-isolation).

## 5. Session, Environment & Hardware

| Field / Metric | AC EVO (Direct) | AC (Direct) | DiRT 4 / DR / DR2 (UDP/3) | SimHub Bridge |
| --- | --- | --- | --- | --- |
| `Game` / `Track` / `Layout` / `Car` | Direct | Direct | `Game` from config; track/car N/A | Bridge |
| `Version` / `Protocol` / `TrackLengthM` | Direct | Direct | `TrackLengthM` direct | `TrackLengthM` bridge |
| `OpenRoute` (non-closed track map) | Auto for `freeroam` | `false` | `true` (rally stages) | `true` for DiRT |
| `Air` / `Road` temperature | Direct | Direct | N/A | Bridge |
| `Weather` / `Wetness` | N/A | N/A | N/A | N/A |
| `Fps` (game FPS) | Direct (graphics `3012`; verify on `0.10.2`) | N/A | N/A | N/A |
| **System CPU / RAM / Process CPU & Memory** | Host OS (1 Hz Windows API) | Host OS | Host OS | Host OS |
| **GPU Load & VRAM** | Host OS (1 Hz system `nvml.dll`, `N/A` if unavailable) | Host OS | Host OS | Host OS |
