import { useCallback, useEffect, useState, useSyncExternalStore } from 'react'
import type { DriveFrame, Event, Message, Mode, Phase, Route, Session, TraceRow, Vehicle } from './types'

type Listener = () => void
function channel<T>(initial: T) {
  let value = initial
  const listeners = new Set<Listener>()
  const subscribe = (fn: Listener) => {
    listeners.add(fn)
    return () => { listeners.delete(fn) }
  }
  const get = () => value
  const set = (next: T) => {
    if (Object.is(next, value)) return
    value = next
    for (const listener of listeners) listener()
  }
  return { set, get, subscribe, use: () => useSyncExternalStore(subscribe, get) }
}

export const viewer = location.pathname.replace(/\/$/, '') === '/overlay'
type Link = { connected: boolean; phase: Phase; mode?: Mode; source?: string; recording: boolean; generation: string }
export const link = channel<Link>({ connected: false, phase: 'Waiting', recording: false, generation: '' })
export const drive = channel<DriveFrame | null>(null)
export const position = channel<DriveFrame | null>(null)
export const vehicle = channel<Vehicle | null>(null)
export const session = channel<Session | null>(null)
export const stats = channel<Extract<Message, { type: 'stats' }> | null>(null)
export const diag = channel<Extract<Message, { type: 'diagnostics' }> | null>(null)
export const route = channel<Route | null>(null)
export const changes = channel('')
export const events = channel<Event[]>([])
export const trace: TraceRow[] = []

let pending: DriveFrame | null = null, painting = false, lastMap = 0, lastSessionId: string | undefined
function paint(now: number) {
  painting = false
  if (!pending) return
  drive.set(pending)
  if (!pending.data || now - lastMap >= 38 || pending.phase !== 'Live') {
    position.set(pending)
    lastMap = now
  }
}
function resetAll() {
  pending = null
  lastSessionId = undefined
  drive.set(null)
  position.set(null)
  vehicle.set(null)
  session.set(null)
  stats.set(null)
  route.set(null)
  diag.set(null)
  events.set([])
  trace.length = 0
}
function update(message: Message) {
  const current = link.get()
  switch (message.type) {
    case 'hello':
      // Only clear frozen visuals if switching capture modes (e.g. Demo <-> Practice).
      if (current.mode && current.mode !== message.mode) resetAll()
      link.set({ connected: true, mode: message.mode, phase: 'Waiting', recording: false, generation: message.generation })
      break
    case 'session':
      if (message.data) {
        const prev = session.get()
        session.set(message.data)
        if (prev && (prev.game !== message.data.game || prev.track !== message.data.track || prev.layout !== message.data.layout)) {
          route.set(null)
          trace.length = 0
        }
        events.set([])
      }
      break
    case 'vehicle': if (message.data) vehicle.set(message.data); break
    case 'stats': if (message.data) stats.set(message); break
    case 'diagnostics': diag.set(message); break
    case 'event': events.set([message.data, ...events.get()].slice(0, 12)); break
    case 'map': if (message.data) route.set(message.data); break
    case 'layout': changes.set(current.generation + '-' + message.version); break
    case 'drive': {
      const { phase, source, recording = false, data: d, time } = message
      if (current.phase !== phase || current.source !== source || current.recording !== recording)
        link.set({ ...current, phase, source, recording })
      if (!d) break
      if (message.sessionId && message.sessionId !== lastSessionId) {
        if (lastSessionId !== undefined) trace.length = 0
        lastSessionId = message.sessionId
      }
      if (!viewer && phase === 'Live' && time != null && message.sequence !== pending?.sequence) {
        const sec = time / 1000
        const prev = trace.length ? trace[trace.length - 1][0] : -Infinity
        if (sec < prev - 0.5) trace.length = 0
        if (sec > prev) {
          trace.push([sec, d.speed, d.throttle, d.brake, d.steer])
          if (trace.length > 7500) trace.splice(0, 300)
        }
      }
      pending = message
      if (!painting) { painting = true; requestAnimationFrame(paint) }
      break
    }
  }
}

export function connect() {
  let ws: WebSocket, retry = 300, activity = 0, lastDrive = 0, active = true, timer = 0
  function disconnected() {
    if (!active) return
    // Keep last frame, map, tyres and curve frozen on screen while clearly signalling disconnect.
    link.set({ ...link.get(), connected: false, recording: false, phase: 'Disconnected' })
    window.clearTimeout(timer)
    timer = window.setTimeout(open, retry)
    retry = Math.min(4000, retry * 1.7)
  }
  function open() {
    ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host +
      (viewer ? '/ws/overlay' : '/ws/driver'))
    activity = lastDrive = performance.now()
    ws.onmessage = e => {
      try {
        const message: Message = JSON.parse(e.data)
        retry = 300
        activity = performance.now()
        if (message.type === 'drive') lastDrive = activity
        update(message)
      } catch { ws.close() }
    }
    ws.onclose = disconnected
  }
  const monitor = window.setInterval(() => {
    const now = performance.now()
    if (now - activity > 4000 && ws.readyState < 2) {
      ws.onmessage = ws.onclose = null
      ws.close()
      disconnected()
    } else if (now - lastDrive > 2000 && link.get().phase === 'Live') {
      link.set({ ...link.get(), phase: 'Stale', recording: false })
    }
  }, 500)
  open()
  window.addEventListener('pagehide', () => {
    active = false; clearInterval(monitor); clearTimeout(timer); ws.close()
  })
  window.addEventListener('pageshow', e => { if (e.persisted) location.reload() })
}

export async function api<T>(path: string, method = 'GET', body?: unknown, signal?: AbortSignal): Promise<T> {
  const r = await fetch('/api/' + path, {
    method, signal, cache: 'no-store', credentials: 'omit', headers: method === 'GET' ? {} :
      { 'Content-Type': 'application/json', 'X-Nagi-Request': 'local' },
    body: body == null ? undefined : JSON.stringify(body)
  })
  if (!r.ok) throw Error(({
    400: '参数或布局不符合要求', 403: '请从本机应用访问', 404: '未找到对应记录',
    409: '当前状态不允许此操作，请先结束会话', 422: '完整性检查失败，请保留原始文件',
    429: '正在处理其他请求，请稍后再试'
  } as Record<number,string>)[r.status] ?? '服务暂时不可用')
  return (r.status === 204 || r.status === 202 ? null : await r.json()) as T
}

export function useData<T>(path: string, revision: string | number = 0) {
  const { generation } = link.use()
  const [result, setResult] = useState<{ path: string; data?: T; error?: string }>({ path })
  const [attempt, retry] = useState(0)
  useEffect(() => {
    if (!path) { setResult({ path }); return }
    const ctl = new AbortController()
    api<T>(path, 'GET', undefined, ctl.signal).then(data => {
      if (!ctl.signal.aborted) setResult({ path, data })
    }).catch(e => { if (!ctl.signal.aborted) setResult({ path, error: e.message }) })
    return () => ctl.abort()
  }, [path, revision, attempt, generation])
  const reload = useCallback(() => retry(a => a + 1), [])
  return { ...(path === result.path ? result : {}), reload }
}
