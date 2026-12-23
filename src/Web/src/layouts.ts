import {
  Activity, ChartNoAxesCombined, CircleGauge, Clock3, Crosshair, Cpu, Disc3, Flag, Fuel,
  GitBranch, Medal, Radio, Route, SlidersVertical, Timer, Trophy, Zap
} from 'lucide-react'
import type { LucideIcon } from 'lucide-react'

export const labels = {
  speed: '速度', rpm: '转速', gear: '挡位', throttle: '油门', brake: '刹车', clutch: '离合',
  handbrake: '手刹', steer: '转向', current: '当前圈', delta: '实时差值', last: '上一圈',
  personal: '历史最佳', session: '会话最佳', today: '当天最佳', previous: '上一圈差值',
  ideal: '理论最佳', pressure: '胎压', temperature: '胎温', brakes: '刹车温度', fuel: '燃油',
  aids: '辅助系统', elapsed: '时长', laps: '圈数', valid: '有效率', distance: '里程',
  challenge: '挑战进度', best: '最佳分段', engine: '引擎', weather: '环境', version: '来源', progress: '进度'
}
export type Field = keyof typeof labels
type Spec = { title: string; caption: string; icon: LucideIcon; fields: Field[]; broadcast?: boolean }
export const registry = {
  map: { title: '赛道地图', caption: 'Track map', icon: Route, fields: ['progress'], broadcast: true },
  speed: { title: '动力输出', caption: 'Powertrain', icon: CircleGauge, fields: ['speed', 'gear', 'rpm'], broadcast: true },
  pedals: { title: '驾驶输入', caption: 'Inputs', icon: SlidersVertical, fields: ['throttle', 'brake', 'clutch', 'handbrake'], broadcast: true },
  wheel: { title: '转向', caption: 'Steering', icon: Disc3, fields: ['steer'] },
  timer: { title: '当前圈速', caption: 'Current lap', icon: Timer, fields: ['current', 'delta'], broadcast: true },
  best: { title: '圈速对比', caption: 'Lap times', icon: Medal, fields: ['personal', 'session', 'today', 'last', 'previous', 'ideal'], broadcast: true },
  stats: { title: '训练统计', caption: 'Statistics', icon: ChartNoAxesCombined, fields: ['laps', 'elapsed', 'distance', 'valid', 'challenge'] },
  sectors: { title: '分段计时', caption: 'Sectors', icon: GitBranch, fields: ['current', 'best', 'delta'] },
  tyres: { title: '轮胎状态', caption: 'Tyres', icon: Disc3, fields: ['temperature', 'pressure', 'brakes'], broadcast: true },
  fuel: { title: '燃油', caption: 'Fuel', icon: Fuel, fields: ['fuel', 'aids', 'engine', 'weather'] },
  curve: { title: '实时遥测', caption: 'Live telemetry', icon: Activity, fields: ['throttle', 'brake', 'speed', 'steer'] },
  challenge: { title: '千圈挑战', caption: 'GP 1000', icon: Trophy, fields: ['challenge'], broadcast: true },
  duration: { title: '累计驾驶', caption: 'Drive & distance', icon: Clock3, fields: ['elapsed', 'distance'], broadcast: true },
  brand: { title: '赛事标识', caption: 'Identity', icon: Flag, fields: ['version'], broadcast: true },
  gforce: { title: '加速度', caption: 'G force', icon: Crosshair, fields: [] },
  system: { title: '硬件监控', caption: 'Performance', icon: Cpu, fields: [] },
  status: { title: '录制状态', caption: 'Recorder', icon: Radio, fields: [] }
} satisfies Record<string, Spec>
export type Kind = keyof typeof registry
export const spec = (kind: Kind): Spec => registry[kind] ?? { title: '未知', caption: 'Unknown', icon: Zap, fields: [] }
export const kinds = (overlay: boolean) => (Object.keys(registry) as Kind[]).filter(k => !overlay || spec(k).broadcast)
export function channels(k: Kind, overlay: boolean) {
  if (overlay && k === 'best') return ['personal', 'today', 'session', 'last', 'previous'] as Field[]
  if (overlay && k === 'pedals') return ['throttle', 'brake'] as Field[]
  if (overlay && k === 'tyres') return ['temperature', 'pressure'] as Field[]
  return [...spec(k).fields]
}
export type Tile = {
  id: string; kind: Kind; x: number; y: number; w: number; h: number; scale: number
  unit: 'metric' | 'imperial' | 'bar' | 'kpa'; color: string; opacity: number; title: boolean
  seconds: number; fields: Field[]; rotation: number; zoom: number
}
export type Preset = { id: string; name: string; items: Tile[] }
export type Book = { schema: 1; active: string; locked: boolean; presets: Preset[] }
export const selected = (book: Book) => book.presets.find(p => p.id === book.active) ?? book.presets[0]
export const useImperial = (t: Tile) => t.unit === 'imperial'
export const shown = (t: Tile, f: Field) => t.fields.includes(f)
export function tile(kind: Kind, x: number, y: number, w: number, h: number, overlay = false): Tile {
  return { id: kind, kind, x, y, w, h, scale: 1, unit: 'metric', color: '#f1f5f9',
    opacity: overlay ? 0.90 : 1, title: !overlay && kind !== 'brand', seconds: 15,
    fields: channels(kind, overlay), rotation: 0, zoom: 1 }
}

export function defaults(overlay: boolean): Book {
  const v = (k: Kind, x: number, y: number, w: number, h: number) => tile(k, x, y, w, h, true)
  if (overlay) return { schema: 1, active: 'broadcast', locked: false, presets: [
    { id: 'broadcast', name: '直播 · Broadcast', items: [
      v('brand', 0, 0, 6, 2), v('challenge', 0, 2, 6, 2), v('timer', 19, 0, 5, 4),
      { ...v('best', 19, 4, 5, 3), fields: ['personal', 'today', 'last', 'previous'] },
      { ...v('map', 0, 16, 6, 6), opacity: 0, fields: [] },
      v('duration', 0, 22, 6, 2), v('speed', 19, 18, 5, 4), v('pedals', 19, 22, 5, 2)
    ] }
  ] }
  return { schema: 1, active: 'gt3', locked: false, presets: [
    { id: 'gt3', name: 'GT3 · 驾驶仪表盘', items: [
      tile('map', 0, 0, 9, 12), tile('speed', 9, 0, 8, 6), tile('timer', 17, 0, 7, 6),
      tile('pedals', 9, 6, 5, 6), tile('wheel', 14, 6, 3, 6), tile('best', 17, 6, 7, 6),
      tile('sectors', 0, 12, 9, 6), tile('tyres', 9, 12, 5, 6), tile('fuel', 14, 12, 3, 6),
      tile('stats', 17, 12, 7, 6), tile('curve', 0, 18, 24, 6)
    ] },
    { id: 'timing', name: '简洁计时 · Timing', items: [
      tile('timer', 0, 0, 14, 11), tile('best', 14, 0, 10, 11),
      tile('sectors', 0, 11, 14, 8), tile('stats', 14, 11, 10, 8),
      tile('speed', 0, 19, 9, 5), tile('pedals', 9, 19, 8, 5), tile('challenge', 17, 19, 7, 5)
    ] },
    { id: 'rally', name: '拉力 · Rally', items: [
      tile('map', 0, 0, 10, 16), tile('timer', 10, 0, 7, 7), tile('speed', 17, 0, 7, 7),
      tile('pedals', 10, 7, 6, 9), tile('wheel', 16, 7, 4, 9), tile('gforce', 20, 7, 4, 9),
      tile('curve', 0, 16, 17, 8), tile('stats', 17, 16, 7, 8)
    ] }
  ] }
}

export function validBook(value: unknown, overlay: boolean): value is Book {
  const b = value as Book
  if (!b || b.schema !== 1 || !Array.isArray(b.presets) || !b.presets.length || b.presets.length > 16 ||
    typeof b.locked !== 'boolean' || new Set(b.presets.map(p => p?.id)).size !== b.presets.length ||
    !b.presets.some(p => p?.id === b.active)) return false
  const safeId = (v: string) => typeof v === 'string' && /^[a-zA-Z0-9_-]{1,48}$/.test(v)
  const between = (n: number, lo: number, hi: number) => Number.isFinite(n) && n >= lo && n <= hi
  return b.presets.every(p => {
    if (!p || !safeId(p.id) || typeof p.name !== 'string' || !p.name.trim() || p.name.length > 44 ||
        !Array.isArray(p.items) || !p.items.length || p.items.length > 32 ||
        new Set(p.items.map(t => t?.id)).size !== p.items.length) return false
    const cells = new Set<number>()
    for (const t of p.items) {
      if (!t || !safeId(t.id) || !kinds(overlay).includes(t.kind) || ![t.x,t.y,t.w,t.h,t.seconds].every(Number.isInteger)
        || t.x < 0 || t.y < 0 || t.w < 2 || t.h < 2 || t.x+t.w > 24 || t.y+t.h > 24 ||
        !between(t.scale,.6,2) || !between(t.opacity,0,1) || !between(t.seconds,5,120) || !between(t.rotation,-360,360) ||
        !between(t.zoom,.5,4) || typeof t.title !== 'boolean' || !/^#[0-9a-f]{6}$/i.test(t.color) ||
        !['metric','imperial','kpa','bar'].includes(t.unit) || !Array.isArray(t.fields) ||
        t.fields.some(f => !channels(t.kind, overlay).includes(f))) return false
      for (let i = t.x; i < t.x+t.w; i++) for (let j = t.y; j < t.y+t.h; j++) {
        if (cells.has(i + j * 24)) return false
        cells.add(i + j * 24)
      }
    }
    return true
  })
}
