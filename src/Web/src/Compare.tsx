import { useEffect, useMemo, useRef, useState } from 'react'
import { Flame, Gauge, GitCompareArrows, Route as RouteIcon, TrendingDown } from 'lucide-react'
import uPlot from 'uplot'
import { delta, na, num, pad, pct, present, stamp, time, tone, verdict } from './format'
import type { ProgressionPoint, TraceRow } from './types'

export type HoverTelemetry = {
  progress: number | null
  timeSec: number | null
  deltaSec?: number | null
  speed: number | null
  throttle: number | null
  brake: number | null
  steer: number | null
  x: number | null
  z: number | null
}

type AlignedLap = {
  pct: number[]
  t: (number | null)[]
  speed: (number | null)[]
  throttle: (number | null)[]
  brake: (number | null)[]
  steer: (number | null)[]
  x: (number | null)[]
  z: (number | null)[]
}

const GRID_STEPS = 400

function alignByProgress(points: TraceRow[]): AlignedLap | null {
  type Node = {
    p: number; t: number; speed: number | null; throttle: number | null
    brake: number | null; steer: number | null; x: number | null; z: number | null
  }
  const clean: Node[] = []
  let started = false
  let passedLate = false
  let lastP = -1

  for (const row of points) {
    const p = row[5]
    if (!present(p) || p < 0 || p > 1) continue
    if (!started) {
      if (p > 0.85) continue
      started = true
    }
    if (passedLate && p < 0.15) break
    if (p > 0.85) passedLate = true
    if (p <= lastP + 0.0001) continue
    lastP = p
    clean.push({
      p, t: row[0],
      speed: present(row[1]) ? row[1] : null,
      throttle: present(row[2]) ? row[2] : null,
      brake: present(row[3]) ? row[3] : null,
      steer: present(row[4]) ? row[4] : null,
      x: present(row[6]) ? row[6] : null,
      z: present(row[7]) ? row[7] : null
    })
  }

  if (clean.length < 30) return null
  const firstP = clean[0].p
  const endP = clean[clean.length - 1].p
  if (endP - firstP < 0.6) return null

  const t0 = clean[0].t
  const pctArr: number[] = []
  const t: (number | null)[] = []
  const speed: (number | null)[] = []
  const throttle: (number | null)[] = []
  const brake: (number | null)[] = []
  const steer: (number | null)[] = []
  const x: (number | null)[] = []
  const z: (number | null)[] = []

  const lerp = (a: number | null, b: number | null, f: number) =>
    a != null && b != null ? a + (b - a) * f : a ?? b

  let cursor = 0
  for (let i = 0; i <= GRID_STEPS; i++) {
    const frac = i / GRID_STEPS
    pctArr.push(frac * 100)
    if (frac < firstP || frac > endP) {
      t.push(null); speed.push(null); throttle.push(null); brake.push(null)
      steer.push(null); x.push(null); z.push(null)
      continue
    }
    while (cursor < clean.length - 2 && clean[cursor + 1].p < frac) cursor++
    const a = clean[cursor]
    const b = clean[Math.min(cursor + 1, clean.length - 1)]
    const span = Math.max(1e-6, b.p - a.p)
    const f = Math.min(1, Math.max(0, (frac - a.p) / span))
    t.push(a.t - t0 + (b.t - a.t) * f)
    speed.push(lerp(a.speed, b.speed, f))
    throttle.push(lerp(a.throttle, b.throttle, f))
    brake.push(lerp(a.brake, b.brake, f))
    steer.push(lerp(a.steer, b.steer, f))
    x.push(lerp(a.x, b.x, f))
    z.push(lerp(a.z, b.z, f))
  }
  return { pct: pctArr, t, speed, throttle, brake, steer, x, z }
}

const channelsMeta = [
  { key: 'throttle', name: '油门', color: '#45df93', refColor: '#45df9378', scale: 'ratio' },
  { key: 'brake', name: '刹车', color: '#ff5c68', refColor: '#ff5c6878', scale: 'ratio' },
  { key: 'speed', name: '速度', color: '#5ab2ff', refColor: '#5ab2ff80', scale: 'speed' },
  { key: 'steer', name: '转向', color: '#f6be58', refColor: '#f6be5878', scale: 'steer' }
] as const

export function LapComparePlot({
  target, reference, channels, imperial, onHover
}: {
  target: TraceRow[]
  reference: TraceRow[]
  channels: ('throttle' | 'brake' | 'speed' | 'steer')[]
  imperial: boolean
  onHover?: (h: HoverTelemetry | undefined) => void
}) {
  const deltaHost = useRef<HTMLDivElement>(null)
  const traceHost = useRef<HTMLDivElement>(null)
  const hoverRef = useRef(onHover)
  hoverRef.current = onHover
  const [cursorIdx, setCursorIdx] = useState<number | null>(null)

  const aligned = useMemo(() => {
    const a = alignByProgress(target)
    const b = alignByProgress(reference)
    if (!a || !b) return null
    const dSec: (number | null)[] = []
    const dPos: (number | null)[] = []
    const dNeg: (number | null)[] = []
    const zero: number[] = []
    let baseOffset: number | null = null
    for (let i = 0; i <= GRID_STEPS; i++) {
      if (a.t[i] != null && b.t[i] != null) {
        baseOffset = a.t[i]! - b.t[i]!
        break
      }
    }
    if (baseOffset == null) return null

    let minD = Infinity, maxD = -Infinity, minIdx = -1, maxIdx = -1
    let lastValid = -1
    for (let i = 0; i <= GRID_STEPS; i++) {
      zero.push(0)
      if (a.t[i] != null && b.t[i] != null) {
        const d = (a.t[i]! - b.t[i]!) - baseOffset
        dSec.push(d)
        dPos.push(d > 0 ? d : 0)
        dNeg.push(d < 0 ? d : 0)
        lastValid = i
        if (d < minD) { minD = d; minIdx = i }
        if (d > maxD) { maxD = d; maxIdx = i }
      } else {
        dSec.push(null); dPos.push(null); dNeg.push(null)
      }
    }
    const at = (pctIdx: number) => dSec[pctIdx]
    const end = lastValid >= 0 ? dSec[lastValid] : null
    const p33 = at(Math.round(GRID_STEPS / 3))
    const p66 = at(Math.round((GRID_STEPS * 2) / 3))
    const thirds: (number | null)[] = [
      p33 != null ? p33 * 1000 : null,
      p66 != null && p33 != null ? (p66 - p33) * 1000 : null,
      end != null && p66 != null ? (end - p66) * 1000 : null
    ]
    return {
      a, b, dSec, dPos, dNeg, zero,
      totalDeltaMs: end != null ? end * 1000 : null,
      bestGain: minIdx >= 0 && minD < -0.005 ? { pct: a.pct[minIdx], ms: minD * 1000 } : null,
      worstLoss: maxIdx >= 0 && maxD > 0.005 ? { pct: a.pct[maxIdx], ms: maxD * 1000 } : null,
      thirds
    }
  }, [target, reference])

  const showSpeed = channels.includes('speed')

  useEffect(() => {
    if (!aligned || !deltaHost.current || !traceHost.current) return
    const sync = uPlot.sync('nagi-lap-compare')
    const dEl = deltaHost.current
    const tEl = traceHost.current
    const smooth = uPlot.paths.spline?.()

    const maxAbs = Math.max(0.5, ...aligned.dSec.filter((v): v is number => v != null).map(Math.abs))
    const yBound = Math.ceil(maxAbs * 4) / 4

    const notify = (idx: number | null | undefined) => {
      if (idx == null || idx < 0 || idx > GRID_STEPS) {
        setCursorIdx(null)
        hoverRef.current?.(undefined)
        return
      }
      setCursorIdx(idx)
      hoverRef.current?.({
        progress: aligned.a.pct[idx] / 100,
        timeSec: aligned.a.t[idx],
        deltaSec: aligned.dSec[idx],
        speed: aligned.a.speed[idx],
        throttle: aligned.a.throttle[idx],
        brake: aligned.a.brake[idx],
        steer: aligned.a.steer[idx],
        x: aligned.a.x[idx],
        z: aligned.a.z[idx]
      })
    }

    const deltaPlot = new uPlot({
      width: Math.max(1, dEl.clientWidth),
      height: Math.max(1, dEl.clientHeight),
      legend: { show: false },
      cursor: { show: true, y: false, sync: { key: sync.key }, drag: { x: false, y: false } },
      padding: [10, showSpeed ? 44 : 18, 10, 0],
      scales: {
        x: { time: false, range: [0, 100] },
        d: { auto: false, range: [-yBound, yBound] }
      },
      bands: [
        { series: [1, 3], fill: 'rgba(255, 92, 104, 0.25)' },
        { series: [3, 2], fill: 'rgba(69, 223, 147, 0.25)' }
      ],
      series: [
        {},
        { scale: 'd', stroke: 'transparent', points: { show: false } },
        { scale: 'd', stroke: 'transparent', points: { show: false } },
        { scale: 'd', stroke: '#4d6078', width: 1, dash: [4, 4], points: { show: false } },
        { scale: 'd', stroke: '#e6effa', width: 2.1, points: { show: false }, paths: smooth }
      ],
      axes: [
        { show: false },
        {
          scale: 'd', stroke: '#8393a9', size: 46,
          grid: { stroke: '#263242', width: 1, dash: [3, 4] },
          ticks: { show: false }, gap: 6,
          font: '11px "JetBrains Mono Variable", monospace',
          splits: () => [-yBound, 0, yBound],
          values: (_u, vals) => vals.map(v => v === 0 ? '0.0s' : (v > 0 ? '+' : '−') + Math.abs(v).toFixed(2) + 's')
        }
      ],
      hooks: { setCursor: [u => notify(u.cursor.idx)] }
    }, [aligned.a.pct, aligned.dPos, aligned.dNeg, aligned.zero, aligned.dSec], dEl)

    const tracePlot = new uPlot({
      width: Math.max(1, tEl.clientWidth),
      height: Math.max(1, tEl.clientHeight),
      legend: { show: false },
      cursor: { show: true, y: false, sync: { key: sync.key }, drag: { x: false, y: false } },
      padding: [8, showSpeed ? 4 : 18, 0, 0],
      scales: {
        x: { time: false, range: [0, 100] },
        ratio: { auto: false, range: [-.04, 1.04] },
        speed: { auto: false, range: [-10, 330] },
        steer: {
          auto: true,
          range: (_u, min, max) => {
            const peak = Math.max(90, Math.ceil(Math.max(Math.abs(min ?? 0), Math.abs(max ?? 0)) / 45) * 45)
            return [-peak, peak]
          }
        }
      },
      series: [
        {},
        ...channelsMeta.flatMap(ch => ([
          {
            scale: ch.scale, label: ch.name + ' (参考)', show: channels.includes(ch.key),
            stroke: ch.refColor, width: 1.5, dash: [5, 4], points: { show: false }, paths: smooth
          },
          {
            scale: ch.scale, label: ch.name, show: channels.includes(ch.key),
            stroke: ch.color, width: 2.1, points: { show: false }, paths: smooth
          }
        ]))
      ],
      axes: [
        {
          stroke: '#8393a9', size: 22, space: 80, grid: { stroke: '#232e3d', width: 1 },
          ticks: { show: false }, gap: 5, font: '11px "JetBrains Mono Variable", monospace',
          splits: () => [0, 25, 50, 75, 100],
          values: (_u, vals) => vals.map(v => Math.round(v) + '%')
        },
        {
          scale: 'ratio', stroke: '#8393a9', size: 46, grid: { stroke: '#263242', width: 1, dash: [3, 4] },
          ticks: { show: false }, gap: 6, font: '11px "JetBrains Mono Variable", monospace',
          splits: () => [0, .5, 1],
          values: (_u, vals) => vals.map(v => Math.round(v * 100) + '%')
        },
        {
          scale: 'speed', side: 1, show: showSpeed, stroke: '#5ab2ff99', size: 40,
          grid: { show: false }, ticks: { show: false }, gap: 6,
          font: '11px "JetBrains Mono Variable", monospace',
          splits: () => imperial ? [0, 96.56, 193.12, 289.68] : [0, 100, 200, 300],
          values: (_u, vals) => vals.map(v => String(Math.round(imperial ? v * .621371 : v)))
        }
      ],
      hooks: { setCursor: [u => notify(u.cursor.idx)] }
    }, [
      aligned.a.pct,
      aligned.b.throttle, aligned.a.throttle,
      aligned.b.brake, aligned.a.brake,
      aligned.b.speed, aligned.a.speed,
      aligned.b.steer, aligned.a.steer
    ], tEl)

    const resize = new ResizeObserver(() => {
      if (dEl.clientWidth > 0 && dEl.clientHeight > 0) deltaPlot.setSize({ width: dEl.clientWidth, height: dEl.clientHeight })
      if (tEl.clientWidth > 0 && tEl.clientHeight > 0) tracePlot.setSize({ width: tEl.clientWidth, height: tEl.clientHeight })
    })
    resize.observe(dEl)
    resize.observe(tEl)
    return () => {
      resize.disconnect()
      deltaPlot.destroy()
      tracePlot.destroy()
    }
  }, [aligned, channels, imperial, showSpeed])

  if (!aligned) {
    return <div className="empty-box muted">这两圈缺少足够连续的赛道进度数据（progress），暂时无法按赛道距离对齐对比。</div>
  }

  const idx = cursorIdx ?? Math.round(GRID_STEPS / 2)
  const curDeltaMs = aligned.dSec[idx] != null ? aligned.dSec[idx]! * 1000 : null
  const fmtSpd = (v: number | null) => v == null ? na : num(v * (imperial ? .621371 : 1), 0, imperial ? ' mph' : ' km/h')

  return <div className="compare-wrap">
    <div className="compare-summary">
      <div><span>距离三分段参考 Δ</span>
        <b className="splits">
          {aligned.thirds.map((ms, i) => <em key={i} className={tone(ms)}>D{i + 1} {delta(ms)}</em>)}
        </b>
      </div>
      <div><span>最大领先 / 落后</span>
        <b>
          {aligned.bestGain
            ? <em className="green">{`${delta(aligned.bestGain.ms)} @ ${aligned.bestGain.pct.toFixed(0)}%`}</em>
            : <em className="muted">无领先</em>}
          <span className="muted"> / </span>
          {aligned.worstLoss
            ? <em className="red">{`${delta(aligned.worstLoss.ms)} @ ${aligned.worstLoss.pct.toFixed(0)}%`}</em>
            : <em className="green">全程领先</em>}
        </b>
      </div>
      <div><span>{cursorIdx != null ? `光标 @ ${aligned.a.pct[idx].toFixed(1)}%` : '实线本圈 · 虚线参考'}</span>
        <b className={tone(curDeltaMs)}>
          {cursorIdx != null
            ? `Δ ${delta(curDeltaMs)} · ${fmtSpd(aligned.a.speed[idx])} vs ${fmtSpd(aligned.b.speed[idx])}`
            : `总 Δ ${delta(aligned.totalDeltaMs)}`}
        </b>
      </div>
    </div>
    <div className="compare-subhead">
      <span><GitCompareArrows className="inline-icon"/>时间差 Δt（绿 = 本圈领先 · 红 = 本圈落后）</span>
      <span className="muted">横轴：赛道进度 0% → 100%</span>
    </div>
    <div className="delta-plot" ref={deltaHost}/>
    <div className="compare-subhead">
      <span>对齐遥测叠加（实线 = 本圈 · 虚线 = 参考圈）</span>
      <span className="compare-legend">
        {channelsMeta.filter(c => channels.includes(c.key)).map(c =>
          <span key={c.key}><i style={{ background: c.color }}/>{c.name}</span>)}
      </span>
    </div>
    <div className="aligned-plot" ref={traceHost}/>
  </div>
}

type HeatMode = 'inputs' | 'speed' | 'plain'

function speedColor(v: number, lo: number, hi: number): string {
  const f = Math.min(1, Math.max(0, (v - lo) / Math.max(10, hi - lo)))
  // Deep blue -> cyan -> green -> amber -> red
  if (f < 0.33) return `hsl(${215 - f / 0.33 * 30}, 88%, 58%)`
  if (f < 0.66) return `hsl(${185 - (f - 0.33) / 0.33 * 55}, 78%, 54%)`
  return `hsl(${130 - (f - 0.66) / 0.34 * 125}, 88%, 58%)`
}

function inputColor(throttle: number | null, brake: number | null): string {
  if (brake != null && brake > 0.12) return brake > 0.55 ? '#ff4856' : '#ff7b61'
  if (throttle != null && throttle > 0.72) return '#45df93'
  if (throttle != null && throttle > 0.18) return '#9be870'
  return '#e6b85c'
}

export function LapHeatmapPath({
  points, hover, imperial
}: {
  points: TraceRow[]
  hover?: HoverTelemetry
  imperial: boolean
}) {
  const [mode, setMode] = useState<HeatMode>('inputs')

  const geom = useMemo(() => {
    const valid = points.filter(p => present(p[6]) && present(p[7]))
    if (valid.length < 3) return null
    const stride = Math.max(1, Math.floor(valid.length / 420))
    const sampled = valid.filter((_, i) => i % stride === 0 || i === valid.length - 1)
    const xs = sampled.map(p => p[6] as number)
    const zs = sampled.map(p => p[7] as number)
    const x0 = Math.min(...xs), z0 = Math.min(...zs)
    const w = Math.max(5, Math.max(...xs) - x0)
    const h = Math.max(5, Math.max(...zs) - z0)
    const scale = 320 / Math.max(w, h)
    const padPx = 22
    const mapPt = (x: number, z: number): [number, number] => [(x - x0) * scale + padPx, (z - z0) * scale + padPx]
    const speeds = sampled.map(p => p[1]).filter((v): v is number => present(v))
    const minSpd = speeds.length ? Math.min(...speeds) : 40
    const maxSpd = speeds.length ? Math.max(...speeds) : 260
    const mapped = sampled.map(p => {
      const [mx, my] = mapPt(p[6] as number, p[7] as number)
      return {
        x: mx, y: my,
        speed: present(p[1]) ? p[1] : null,
        throttle: present(p[2]) ? p[2] : null,
        brake: present(p[3]) ? p[3] : null
      }
    })
    const outline = 'M' + mapped.map(m => m.x.toFixed(1) + ',' + m.y.toFixed(1)).join('L')
    return {
      vw: w * scale + padPx * 2,
      vh: h * scale + padPx * 2,
      mapped, outline, mapPt, minSpd, maxSpd
    }
  }, [points])

  if (!geom) return <div className="empty-box muted">本圈未记录世界坐标轨迹</div>

  const cursorPt = hover && hover.x != null && hover.z != null ? geom.mapPt(hover.x, hover.z) : null

  return <div className="heatmap-shell">
    <div className="card-top heatmap-top">
      <h2>行驶轨迹热力图</h2>
      <div className="controls compact-controls">
        <button aria-pressed={mode === 'inputs'} onClick={() => setMode('inputs')}><Flame/>输入</button>
        <button aria-pressed={mode === 'speed'} onClick={() => setMode('speed')}><Gauge/>速度</button>
        <button aria-pressed={mode === 'plain'} onClick={() => setMode('plain')}><RouteIcon/>简洁</button>
      </div>
    </div>
    <div className="lap-path-box">
      <svg className="lap-svg" viewBox={`0 0 ${geom.vw.toFixed(0)} ${geom.vh.toFixed(0)}`} role="img" aria-label="单圈行驶热力轨迹">
        <path d={geom.outline} fill="none" stroke="#0a0f17" strokeWidth="9" strokeLinecap="round" strokeLinejoin="round"/>
        {mode === 'plain'
          ? <path d={geom.outline} fill="none" stroke="#64b5ff" strokeWidth="3.8" strokeLinecap="round" strokeLinejoin="round"/>
          : geom.mapped.slice(1).map((pt, i) => {
              const prev = geom.mapped[i]
              const stroke = mode === 'speed'
                ? (pt.speed != null ? speedColor(pt.speed, geom.minSpd, geom.maxSpd) : '#64b5ff')
                : inputColor(pt.throttle, pt.brake)
              return <line key={i} x1={prev.x.toFixed(1)} y1={prev.y.toFixed(1)}
                x2={pt.x.toFixed(1)} y2={pt.y.toFixed(1)} stroke={stroke} strokeWidth="4.2" strokeLinecap="round"/>
            })}
        <circle cx={geom.mapped[0].x} cy={geom.mapped[0].y} r="5.5" fill="#f9c361" stroke="#0d1117" strokeWidth="2"/>
        {cursorPt && <g>
          <circle cx={cursorPt[0]} cy={cursorPt[1]} r="13" fill="#ffffff" fillOpacity="0.22"/>
          <circle cx={cursorPt[0]} cy={cursorPt[1]} r="6.5" fill="#ffffff" stroke="#ee4751" strokeWidth="2.8"/>
        </g>}
      </svg>
    </div>
    <div className="heatmap-foot">
      {hover && hover.speed != null
        ? <span className="cursor-readout">
            {hover.progress != null && <b>{(hover.progress * 100).toFixed(1)}%</b>}
            {hover.deltaSec != null && <b className={tone(hover.deltaSec * 1000)}>Δ {delta(hover.deltaSec * 1000)}</b>}
            <b>{num(hover.speed * (imperial ? .621371 : 1), 0, imperial ? ' mph' : ' km/h')}</b>
            <em className="green">油 {pct(hover.throttle)}</em>
            <em className="red">刹 {pct(hover.brake)}</em>
          </span>
        : mode === 'inputs'
          ? <span className="heat-legend">
              <span><i style={{ background: '#45df93' }}/>全油门</span>
              <span><i style={{ background: '#e6b85c' }}/>滑行/过渡</span>
              <span><i style={{ background: '#ff4856' }}/>刹车</span>
            </span>
          : mode === 'speed'
            ? <span className="heat-legend">
                <span>{num(geom.minSpd * (imperial ? .621371 : 1), 0)}</span>
                <b className="speed-grad"/>
                <span>{num(geom.maxSpd * (imperial ? .621371 : 1), 0, imperial ? ' mph' : ' km/h')}</span>
              </span>
            : <span className="muted">滑动左侧遥测曲线可联动定位弯角</span>}
    </div>
  </div>
}

export function ProgressionChart({
  points, title = '圈速进步趋势', subtitle
}: {
  points: ProgressionPoint[]
  title?: string
  subtitle?: string
}) {
  const [hoverIdx, setHoverIdx] = useState<number | null>(null)
  const wrapRef = useRef<HTMLDivElement>(null)
  const [boxWidth, setBoxWidth] = useState(1100)

  useEffect(() => {
    const el = wrapRef.current
    if (!el) return
    const sync = () => {
      const w = Math.floor(el.clientWidth)
      if (w > 120) setBoxWidth(w)
    }
    sync()
    const obs = new ResizeObserver(sync)
    obs.observe(el)
    return () => obs.disconnect()
  }, [points.length])

  const layout = useMemo(() => {
    if (points.length < 2) return null
    const times = points.map(p => p.timeMs)
    const minT = Math.min(...times)
    const maxT = Math.max(...times)
    const span = Math.max(2000, maxT - minT)
    const yLo = Math.max(0, minT - span * 0.1)
    const yHi = maxT + span * 0.12
    const W = Math.max(480, boxWidth - 16)
    const H = 192
    const padL = 74, padR = 24, padT = 16, padB = 26
    const pw = W - padL - padR
    const ph = H - padT - padB

    const xAt = (i: number) => padL + (i / (points.length - 1)) * pw
    const yAt = (ms: number) => padT + ((ms - yLo) / Math.max(1, yHi - yLo)) * ph

    const linePath = 'M' + points.map((p, i) => `${xAt(i).toFixed(1)},${yAt(p.timeMs).toFixed(1)}`).join('L')

    // Running PB step envelope across valid laps (or all laps if none valid)
    const hasValid = points.some(p => p.verdict === 'Valid')
    let bestSoFar = Infinity
    const pbSegs: string[] = []
    points.forEach((p, i) => {
      const prevBest = bestSoFar
      if ((!hasValid || p.verdict === 'Valid') && p.timeMs < bestSoFar) bestSoFar = p.timeMs
      if (bestSoFar < Infinity) {
        const x = xAt(i).toFixed(1)
        const y = yAt(bestSoFar).toFixed(1)
        if (pbSegs.length === 0) pbSegs.push(`M${x},${y}`)
        else if (bestSoFar !== prevBest) pbSegs.push(`H${x}V${y}`)
        else pbSegs.push(`H${x}`)
      }
    })
    const pbPath = pbSegs.length > 1 ? pbSegs.join('') : ''

    const yTicks = [yLo, (yLo + yHi) / 2, yHi]
    const bestOverall = Math.min(...times)
    const validTimes = points.filter(p => p.verdict === 'Valid').map(p => p.timeMs)
    const bestValid = validTimes.length ? Math.min(...validTimes) : null
    return { W, H, padL, padR, padT, padB, pw, ph, xAt, yAt, linePath, pbPath, yTicks, bestOverall, bestValid }
  }, [points, boxWidth])

  if (!layout) return null
  const active = hoverIdx != null ? points[hoverIdx] : null

  return <section className="card prog-card">
    <div className="card-top">
      <h2><TrendingDown/>{title} {subtitle && <span className="muted prog-sub">{subtitle} · 越靠上越快</span>}</h2>
      <div className="prog-readout">
        {active ? <>
          <span className={active.verdict === 'Valid' ? 'badge green' : 'badge amber'}>{verdict[active.verdict]}</span>
          <b>{time(active.timeMs)}</b>
          <span className="muted">LAP {pad(active.number)} · {stamp(active.endMs)}</span>
          <span className="muted">点击圆点看遥测</span>
        </> : <>
          <span className="heat-legend">
            <span><i style={{ background: '#45df93' }}/>有效圈</span>
            <span><i style={{ background: '#f9c361' }}/>完整无效圈</span>
            <span><i style={{ background: '#ca9aff' }}/>PB 推进线</span>
          </span>
          {layout.bestValid != null && <b className="purple">PB {time(layout.bestValid)}</b>}
          <span className="muted">共 {points.length} 圈</span>
        </>}
      </div>
    </div>
    <div className="prog-svg-wrap" ref={wrapRef}>
      <svg className="prog-svg" width={layout.W} height={layout.H} viewBox={`0 0 ${layout.W} ${layout.H}`} role="img" aria-label={title}>
        {layout.yTicks.map((ms, idx) => {
          const y = layout.yAt(ms)
          return <g key={idx}>
            <line x1={layout.padL} y1={y} x2={layout.W - layout.padR} y2={y} stroke="#263242" strokeDasharray="3 4"/>
            <text x={layout.padL - 8} y={y + 4} textAnchor="end" fill="#899bb1" fontSize="11" fontFamily="var(--mono)">{time(ms)}</text>
          </g>
        })}
        {hoverIdx != null && <line x1={layout.xAt(hoverIdx)} y1={layout.padT} x2={layout.xAt(hoverIdx)} y2={layout.H - layout.padB} stroke="#4e627b" strokeWidth="1" strokeDasharray="3 3"/>}
        {layout.pbPath && <path d={layout.pbPath} fill="none" stroke="#ca9aff" strokeWidth="1.9" strokeDasharray="5 4" opacity="0.88"/>}
        <path d={layout.linePath} fill="none" stroke="#5ab2ff" strokeWidth="1.8" opacity="0.65"/>
        {points.map((p, i) => {
          const cx = layout.xAt(i)
          const cy = layout.yAt(p.timeMs)
          const isHover = hoverIdx === i
          const baseR = points.length > 60 ? 3.2 : points.length <= 20 ? 4.8 : 4.0
          const fill = p.verdict === 'Valid' ? '#45df93' : '#f9c361'
          return <a key={p.id} href={'/history/lap/' + p.id} aria-label={`查看第 ${p.number} 圈 ${time(p.timeMs)}`}>
            <circle cx={cx} cy={cy} r={isHover ? 7 : baseR} fill={fill}
              stroke={isHover ? '#ffffff' : '#0d1117'} strokeWidth={isHover ? 2.2 : 1.5}
              onMouseEnter={() => setHoverIdx(i)} onMouseLeave={() => setHoverIdx(null)} style={{ cursor: 'pointer' }}/>
          </a>
        })}
        <text x={layout.padL} y={layout.H - 6} fill="#7e90a6" fontSize="10.5" fontFamily="var(--mono)">{stamp(points[0].endMs, true)}</text>
        <text x={layout.W - layout.padR} y={layout.H - 6} textAnchor="end" fill="#7e90a6" fontSize="10.5" fontFamily="var(--mono)">{stamp(points[points.length - 1].endMs, true)}</text>
      </svg>
    </div>
  </section>
}
