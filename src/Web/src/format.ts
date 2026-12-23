import type { Phase, Value, Mode, Session, ChallengeEntry } from './types'

export const entryLabels: Record<ChallengeEntry, string> = {
  Isolated: '隔离模式', Waiting: '挑战待命', NoSignal: '等待录制确认',
  WrongSource: '需要 EVO 直连', WrongLayout: '赛道不符', WrongCar: '车型不符',
  Practice: '普通练习', Active: '正式计圈中'
}

export const na = 'N/A'
export type Qty = Value | undefined
export const present = (n: Qty): n is number => typeof n === 'number' && Number.isFinite(n)
export const num = (n: Qty, decimals = 0, suffix = '') => present(n) ? n.toFixed(decimals) + suffix : na
export const pad = (x: number) => String(x).padStart(2, '0')
export const clamp = (n: number, lo = 0, hi = 1) => Math.min(hi, Math.max(lo, n))
export const pct = (n: Qty) => present(n) ? num(n * 100, 0, '%') : na
export const yes = (b: boolean | null | undefined) => b == null ? na : b ? '是' : '否'
export function time(n: Qty) {
  if (!present(n) || n < 0) return na
  const t = Math.floor(n)
  return Math.floor(t / 60000) + ':' + pad(Math.floor(t / 1000) % 60) + '.' + String(t % 1000).padStart(3, '0')
}
export function duration(n: Qty) {
  if (!present(n)) return na
  const t = Math.floor(n / 1000)
  return pad(Math.floor(t / 3600)) + ':' + pad(Math.floor(t / 60) % 60) + ':' + pad(t % 60)
}
export const split = (ms: Qty) => !present(ms) ? na : ms >= 60000 ? time(ms) : num(ms / 1000, 3)
export const delta = (ms: Qty) => !present(ms) ? na : (ms < 0 ? '−' : '+') + num(Math.abs(ms) / 1000, 3)
export const tone = (ms: Qty) => !present(ms) || ms === 0 ? '' : ms < 0 ? 'green' : 'red'
export const gear = (g: Qty) => g === -1 ? 'R' : g === 0 ? 'N' : num(g)
export const game = (s?: Session | null) => s?.game === 'ACEVO' ? 'Assetto Corsa EVO' : s?.game === 'AC' ? 'Assetto Corsa' : s?.game || na
export const track = (s?: Session | null) => [s?.track, s?.layout].filter(Boolean).join(' · ') || na
export const displayMode = (m?: Mode) => m === 'Demo' ? 'DEMO' : m === 'Replay' ? 'REPLAY' : '练习'
export const phaseName: Record<Phase, string> = {
  Waiting: '等待游戏', Live: '实时', Paused: '已暂停', Replay: '游戏回放', Stale: '数据过期',
  Disconnected: '数据源断开', Unsupported: '协议待适配', Error: '采集中断'
}
export const verdict = { Valid: '有效', Invalid: '无效', Pending: '待确认', Incomplete: '未完成' }
export const reason: Record<string, string> = {
  GameInvalid: '游戏判无效', NotPlayer: '非玩家驾驶', Pit: '出入维修区', JoinedMidLap: '中途接入',
  Discontinuity: '数据不连续', Coverage: '整圈证据不足', UnconfirmedFinish: '过线信号不完整',
  UnknownValidity: '有效性未知', GameConfirmed: '游戏确认', SessionEnd: '会话结束',
  TrackLimits: '超出赛道', Damage: '损伤增加', Gap: '数据间断', Line: '通过计时线',
  PitIn: '进入维修区', PitOut: '离开维修区', Shutdown: '正常关停', Recovered: '崩溃恢复',
  Changed: '会话切换', GameReplay: '切换到回放', PlaybackEnd: '回放结束', Demo: '模拟结束',
  IntegrityError: '完整性异常', WriteFailed: '存储写入失败', InvalidRecording: '回放数据异常',
  JournalUnavailable: '存储不可用', CaptureStopped: '采集服务中断', MappingAccessDenied: '共享内存访问被拒绝',
  UnsupportedPage: '共享内存结构待适配', ...phaseName
}
export const stamp = (t: number, date = true) => {
  const d = new Date(t)
  return (date ? d.getFullYear() + '-' + pad(d.getMonth()+1) + '-' + pad(d.getDate()) + ' ' : '') +
    pad(d.getHours()) + ':' + pad(d.getMinutes()) + ':' + pad(d.getSeconds())
}
