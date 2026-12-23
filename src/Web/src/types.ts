export type Mode = 'Demo' | 'Practice' | 'Replay'
export type Phase = 'Waiting' | 'Live' | 'Paused' | 'Replay' | 'Stale' | 'Disconnected' | 'Unsupported' | 'Error'
export type Value = number | null
export type Session = {
  game: string; track: string | null; layout: string | null; car: string | null
  version: string | null; protocol: string | null; trackLengthM: Value; sessionType: string | null
  carClass: string | null; openRoute: boolean
}
export type Run = {
  id: string; info: Session; source: string; mode: Mode; startMs: number; endMs: Value
  driveMs: number; distanceM: number; frames: number; laps: number; valid: number
  bestMs: Value; challenge: boolean; endReason: string | null
}
export type ChallengeRule = 'ValidOnly' | 'Completed'
export type ChallengeEntry = 'Isolated' | 'Waiting' | 'NoSignal' | 'WrongSource' | 'WrongLayout' | 'WrongCar' | 'Practice' | 'Active'
export type Lap = {
  id: string; runId: string; number: number; startMs: number; endMs: number; timeMs: Value
  verdict: 'Valid' | 'Invalid' | 'Pending' | 'Incomplete'; reason: string; credited: boolean
  deltaMs: Value; sectors: Value[]; fromFrame: number; toFrame: number; fullLap?: boolean
}
export type LapPeer = {
  id: string; runId: string; number: number; endMs: number; timeMs: number
  verdict: Lap['verdict']; sameSession: boolean; isBest: boolean
}
export type ProgressionPoint = {
  id: string; runId: string; number: number; endMs: number; timeMs: number
  verdict: Lap['verdict']; game: string; car: string | null; track: string | null; layout: string | null
}
export type Event = { kind: string; utcMs: number; lap: number; detail: string | null }
export type Challenge = {
  created: boolean; armed: boolean; count: number; target: number; bestMs: Value
  rule: ChallengeRule; validCount: number; completedCount: number; completedBestMs: Value
}
export type Count = { laps: number; valid: number; distanceM: number; driveMs: number }
export type Stats = {
  today: Count; total: Count; todayBest: Value; personalBest: Value; sessionBest: Value
  last: Value; lastDelta: Value; sectorBest: Value[]; lastSectors: Value[]; theoretical: Value; challenge: Challenge
}
export type Drive = {
  speed: Value; gear: Value; rpm: Value; maxRpm: Value; throttle: Value; brake: Value
  clutch: Value; handbrake: Value; steer: Value; steeringInput: Value; tcActive: boolean | null; absActive: boolean | null
  location: { x: number; y?: number; z: number; origin?: string } | null; progress: Value
  accelerationG: Value[] | null; currentMs: Value; lastMs: Value; bestMs: Value; deltaMs: Value
  idealMs: Value; predictedMs: Value; sector: Value; splitsMs: Value[] | null; completed: Value
  lapValid: boolean | null; inPit: boolean | null; pitLimiter: boolean | null; playerControlled: boolean | null
}
export type DriveFrame = {
  type: 'drive'; data: Drive | null; mode: Mode; phase: Phase; source?: string; sessionId?: string
  sequence?: number; time?: number; recording?: boolean; lap: number; splits?: Value[]
}
export type Vehicle = {
  pressure: Value[] | null; tyreCore: Value[] | null; tyreSurface: Value[] | null; brakeTemp: Value[] | null
  wear: Value[] | null; fuel: Value; fuelCapacity: Value; fuelPerLap: Value; fuelLaps: Value
  tc: Value; abs: Value; brakeBias: Value; engineMap: Value; air: Value; road: Value; coolant: Value
  batteryVoltage: Value; fuelPressure: Value; weather: string | null; fps: Value; supplement: string | null
}
export type Hardware = {
  cpu: Value; gpu: Value; memoryGiB: Value; memoryTotalGiB: Value; vramGiB: Value; vramTotalGiB: Value
  processCpu: Value; processMiB: number; managedMiB: number
}
export type Diagnostic = {
  pollHz: Value; uniqueHz: Value; physicsHz: Value; graphicsHz: Value; ageMs: Value
  duplicates: number; dropped: number; torn: number; rejected: number; bridgeDropped: number
  queueDepth: number; capacity: number; physicsBytes: number; graphicsBytes: number; staticBytes: number
  writeMs: Value; freeBytes: Value; hardware: Hardware; bridge: string | null; udp: string | null
  frames: number; physicsAgeMs: Value; graphicsAgeMs: Value; storageDelayMs: Value
  recovery: { runs: number; reindexed: number; failed: number } | null
}
export type Config = {
  mode: Mode; port: number; sampleHz: number; simHub: boolean; dirtGame: string | null; dirtPort: number
  lanEnabled: boolean; viewerPort: number; version: string
}
export type RoutePoint = { x: number; z: number; progress: Value; sector: Value }
export type Route = { points: RoutePoint[]; complete: boolean; open: boolean }
export type TraceRow = [number, Value, Value, Value, Value, Value?, Value?, Value?, Value?, Value?]
export type Trace = { points: TraceRow[]; stride: number; frames: number }
export type Message =
  | DriveFrame
  | { type: 'hello'; mode: Mode; generation: string }
  | { type: 'session'; data: Session | null }
  | { type: 'vehicle'; data: Vehicle | null }
  | { type: 'stats'; data: Stats | null; entry?: ChallengeEntry; run?: Run | null; buffered?: number; writtenMs?: number }
  | { type: 'map'; data: Route | null }
  | { type: 'diagnostics'; data: Diagnostic | null; error: string | null; ready: boolean
      ended: boolean; paused: boolean; offline: boolean; recording: boolean }
  | { type: 'event'; data: Event }
  | { type: 'layout'; version: number }
