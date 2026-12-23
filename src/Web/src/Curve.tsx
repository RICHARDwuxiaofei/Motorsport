import { useEffect, useRef, useState } from 'react'
import uPlot from 'uplot'
import 'uplot/dist/uPlot.min.css'
import { na, num, pct, present } from './format'
import { shown, useImperial, tile } from './layouts'
import type { Tile } from './layouts'
import type { TraceRow } from './types'
import { trace } from './stream'

const series = [
  { key: 'throttle', name: '油门', color: '#45df93', i: 2, scale: 'ratio' },
  { key: 'brake', name: '刹车', color: '#ff5c68', i: 3, scale: 'ratio' },
  { key: 'speed', name: '速度', color: '#5ab2ff', i: 1, scale: 'speed' },
  { key: 'steer', name: '转向', color: '#f6be58', i: 4, scale: 'steer' }
] as const
const normal = tile('curve', 0, 0, 24, 6)
const smoothPath = uPlot.paths.spline?.()

function plotData(points: TraceRow[], offset: number) {
  const x: number[] = []
  const y: (number | null)[][] = series.map(() => [])
  for (const p of points) {
    x.push(p[0] - offset)
    for (let j = 0; j < series.length; j++) y[j].push(p[series[j].i])
  }
  return [x, ...y] as uPlot.AlignedData
}

export function Curve({ t = normal, history, onHover }: {
  t?: Tile; history?: TraceRow[]; onHover?: (row: TraceRow | undefined) => void
}) {
  const host = useRef<HTMLDivElement>(null)
  const hoverRef = useRef(onHover)
  hoverRef.current = onHover
  const [point, setPoint] = useState<TraceRow>()
  const imperial = useImperial(t)
  const showSpeed = shown(t, 'speed')
  useEffect(() => {
    const el = host.current!
    const options: uPlot.Options = {
      width: Math.max(1, el.clientWidth), height: Math.max(1, el.clientHeight),
      legend: { show: false }, cursor: { show: !!history, y: false, drag: { x: false, y: false } },
      focus: { alpha: 1 }, padding: [8, showSpeed ? 4 : 18, 0, 0],
      scales: {
        x: { time: false, range: () => history ? [0, Math.max(1, history.at(-1)?.[0] ?? 0)] : [-t.seconds, 0] },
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
        ...series.map(s => ({
          scale: s.scale, label: s.name, show: shown(t, s.key), stroke: s.color, width: 2.1,
          paths: smoothPath,
          fill: s.key === 'throttle' || s.key === 'brake' ? s.color + '1a' : undefined,
          points: { show: false }, value: (_u: uPlot, v: number) => num(v)
        }))
      ],
      axes: [
        {
          stroke: '#8393a9', size: 22, space: 68, grid: { stroke: '#232e3d', width: 1 },
          ticks: { show: false }, gap: 5, font: '11px "JetBrains Mono Variable", monospace',
          values: (_u, ticks) => ticks.map(s => s === 0 && !history ? 'NOW' : +s.toFixed(1) + 's')
        },
        {
          scale: 'ratio', stroke: '#8393a9', size: 42, grid: { stroke: '#263242', width: 1, dash: [3, 4] },
          ticks: { show: false }, gap: 6, font: '11px "JetBrains Mono Variable", monospace',
          splits: () => [0, .25, .5, .75, 1],
          values: (_u, values) => values.map(v => v === 0 || v === .5 || v === 1 ? Math.round(v * 100) + '%' : '')
        },
        {
          scale: 'speed', side: 1, show: showSpeed, stroke: '#5ab2ff99', size: 40,
          grid: { show: false }, ticks: { show: false }, gap: 6,
          font: '11px "JetBrains Mono Variable", monospace',
          splits: () => imperial ? [0, 96.56, 193.12, 289.68] : [0, 100, 200, 300],
          values: (_u, values) => values.map(v => String(Math.round(imperial ? v * .621371 : v)))
        }
      ],
      hooks: history ? {
        setCursor: [u => {
          const idx = u.cursor.idx
          const row = idx != null ? history[idx] : undefined
          setPoint(row ?? history.at(-1))
          hoverRef.current?.(row)
        }]
      } : {}
    }
    const chart = new uPlot(options, plotData(history ?? [], 0), el)
    const resize = new ResizeObserver(() => {
      if (el.clientWidth > 0 && el.clientHeight > 0) chart.setSize({ width: el.clientWidth, height: el.clientHeight })
    })
    resize.observe(el)
    let frame = 0, prev = 0, labelDue = 0, prevRow: TraceRow | undefined
    if (history) setPoint(history.at(-1))
    function tick(now: number) {
      frame = requestAnimationFrame(tick)
      const row = trace.at(-1)
      if (prevRow === row || now - prev < 15) return
      prev = now
      prevRow = row
      const end = row?.[0] ?? 0
      let begin = trace.length
      while (begin > 0 && trace[begin - 1][0] >= end - t.seconds) begin--
      chart.setData(plotData(trace.slice(begin), end))
      if (labelDue < now || !row) { setPoint(row); labelDue = now + 100 }
    }
    if (!history) frame = requestAnimationFrame(tick)
    return () => {
      cancelAnimationFrame(frame)
      resize.disconnect()
      chart.destroy()
    }
  }, [history, imperial, showSpeed, t])

  return <div className="curve">
    <div className="chart-keys">
      {series.filter(s => shown(t, s.key)).map(s => {
        const v = point?.[s.i]
        return <span key={s.key}><i style={{ background: s.color }}/>{s.name}
          <b>{!present(v) ? na : s.key === 'speed' ? num(v * (imperial ? .621371 : 1), 0, imperial ? ' mph' : ' km/h')
            : s.key === 'steer' ? num(v, 0, '°') : pct(v)}</b></span>
      })}
      <em>{history ? num(point?.[0], 2, ' s') : t.seconds + ' s'}</em>
    </div>
    <div className="plot" ref={host}/>
    {!point && <span className="no-trace">暂无遥测</span>}
  </div>
}
