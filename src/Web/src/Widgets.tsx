import type { ComponentType, CSSProperties } from 'react'
import { Brand } from './Brand'
import { Curve } from './Curve'
import { FuelStatus, Gforce, Pedals, Speed, Tyres, Wheel } from './Driving'
import type { Props } from './Driving'
import { Best, CurrentLap, DriveTime, Goal, LapFlag, Sectors, Statistics } from './Timing'
import { TrackMap } from './TrackMap'
import { game, num, phaseName, track } from './format'
import { shown, spec } from './layouts'
import type { Kind } from './layouts'
import { diag, link, position, session, stats } from './stream'

function Performance() {
  const h = diag.use()?.data?.hardware
  return <div className="best-list">
    <div><span>CPU</span><b>{num(h?.cpu,1,'%')}</b></div>
    <div><span>GPU</span><b>{num(h?.gpu,1,'%')}</b></div>
    <div><span>RAM</span><b>{num(h?.memoryGiB,1,' GiB')}</b></div>
    <div><span>VRAM</span><b>{num(h?.vramGiB,1,' GiB')}</b></div>
  </div>
}

function Status() {
  const d = diag.use()?.data, st = link.use()
  return <div className="best-list">
    <div><span>采集</span><b>{phaseName[st.phase]}</b></div>
    <div><span>写入</span><b>{st.recording ? 'REC' : '待机'}</b></div>
    <div><span>更新</span><b>{num(d?.uniqueHz,1,' Hz')}</b></div>
    <div><span>队列</span><b>{num(d?.queueDepth)} / {num(d?.capacity)}</b></div>
  </div>
}

function Identity({ t }: Props) {
  const meta = session.use()
  return <div className="identity">
    <Brand/>{shown(t,'version') && <span>{game(meta)} · {track(meta)}</span>}
  </div>
}

function Side({ kind }: { kind: Kind }) {
  const s = stats.use()
  const meta = session.use()
  const d = position.use()?.data
  switch (kind) {
    case 'timer': return <LapFlag/>
    case 'map': return <span className="map-tag">{meta?.layout || meta?.track || '—'}</span>
    case 'speed': return <span className="right-label">{d?.pitLimiter ? 'PIT LIMIT' : meta?.carClass || meta?.sessionType}</span>
    case 'stats': return <span className="right-label">{s?.run?.challenge ? '正式挑战' : ''}</span>
    case 'sectors': return <span className="right-label">Δ vs PB</span>
    default: return null
  }
}

const widgets: Record<Kind, ComponentType<Props>> = {
  map: TrackMap, speed: Speed, wheel: Wheel, pedals: Pedals, gforce: Gforce, tyres: Tyres, fuel: FuelStatus,
  timer: CurrentLap, sectors: Sectors, best: Best, stats: Statistics, curve: Curve,
  status: Status, system: Performance, challenge: () => <Goal/>, duration: DriveTime, brand: Identity
}
export function Widget({ t, broadcast }: Props) {
  const { title, caption, icon: Icon } = spec(t.kind)
  const Content = widgets[t.kind]
  if (!Content) return null
  return <section className={`panel panel-${t.kind}${t.title ? '' : ' no-title'}`} data-widget={t.kind}
    aria-label={title}
    style={{ '--scale': t.scale, '--ink': t.color, '--opacity': t.opacity } as CSSProperties}>
    {t.title && <div className="panel-head">
      <Icon/><h2>{title}</h2><span className="caption">{caption}</span>
      <div className="head-end"><Side kind={t.kind}/></div>
    </div>}
    <div className="panel-content"><Content t={t} broadcast={broadcast}/></div>
  </section>
}
