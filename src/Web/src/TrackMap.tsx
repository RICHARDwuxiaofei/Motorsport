import { useMemo } from 'react'
import { FlagTriangleRight, MapPinned } from 'lucide-react'
import { position, route, session } from './stream'
import { clamp, num, pct, present } from './format'
import { shown, useImperial } from './layouts'
import type { Tile } from './layouts'
import type { Route } from './types'

function project(track: Route, rotation: number, zoom: number) {
  const a = rotation * Math.PI / 180, c = Math.cos(a), s = Math.sin(a)
  const rotate = (x: number, z: number) => [c*x - s*z, s*x + c*z]
  const cloud = track.points.map(p => rotate(p.x, p.z))
  const xs = cloud.map(p => p[0]), zs = cloud.map(p => p[1])
  const x0 = Math.min(...xs), y0 = Math.min(...zs)
  const w = Math.max(5, Math.max(...xs) - x0), h = Math.max(5, Math.max(...zs) - y0)
  const scale = 710 / Math.max(w, h * 1.34)
  const fit = (v: number[]) => [(v[0]-x0)*scale, (v[1]-y0)*scale]
  const points = cloud.map(fit)
  const full = track.complete && !track.open
  const d = 'M' + points.map(([x,y]) => x.toFixed(2)+','+y.toFixed(2)).join('L') + (full ? 'Z' : '')
  const labels: { n: number; x: number; y: number; dx: number; dy: number }[] = []
  let last = 0
  track.points.forEach(({sector}, i) => {
    if (sector != null && sector > last && sector <= 3) {
      const [x,y] = points[i]
      labels.push({ n: sector, x, y, dx: x > w*scale/2 ? 31 : -31, dy: y > h*scale/2 ? 28 : -28 })
      last = sector
    }
  })
  const vw = (w * scale + 118) / zoom, vh = (h * scale + 108) / zoom
  return {
    d, labels, start: full || track.open || (track.points[0].progress ?? 1) < .02 ? points[0] : null,
    viewBox: [(w*scale-vw)/2, (h*scale-vh)/2, vw, vh].join(' '), full,
    locate: (x: number, z: number) => fit(rotate(x, z))
  }
}

export function TrackMap({ t, broadcast }: { t: Tile; broadcast: boolean }) {
  const map = route.use()
  const frame = position.use()
  const s = frame?.data
  const info = session.use()
  const shape = useMemo(() => map && map.points.length > 1 ? project(map, t.rotation, t.zoom) : null, [map, t.rotation, t.zoom])
  const loc = s?.location
  const dot = loc && shape ? shape.locate(loc.x, loc.z) : null
  const length = info?.trackLengthM
  const imperial = useImperial(t)
  const open = info?.openRoute || map?.open
  const complete = !!shape?.full
  const ready = present(s?.progress)
  return <div className={'track-map ' + (broadcast ? 'on-air' : '')}>
    {shape ? <svg className="map-shape" viewBox={shape.viewBox} preserveAspectRatio="xMidYMid meet" role="img"
      aria-label={open ? '开放路线' : complete ? '赛道及车辆位置' : '正在构建赛道'}>
      <path d={shape.d} fill="none" stroke="#080e17" strokeWidth="21" strokeLinejoin="round" strokeLinecap="round"/>
      <path d={shape.d} fill="none" stroke={broadcast ? '#e4e9f1' : '#65758b'} strokeWidth="12" strokeLinejoin="round" strokeLinecap="round"/>
      {complete && ready && <path d={shape.d} fill="none" pathLength="1" stroke="#edf4ff"
        strokeWidth="12" strokeDasharray={clamp(s!.progress!) + ' 1'} strokeLinecap="round" strokeLinejoin="round"/>}
      {!broadcast && shape.labels.map(({x,y,n,dx,dy}) => <g key={n} transform={`translate(${x},${y})`}>
        <circle r="6" fill="#91bfff" stroke="#131b25" strokeWidth="3"/>
        <path d={`M0 0L${dx} ${dy}`} stroke="#94a3b8" strokeWidth="1.5" />
        <rect x={dx-20} y={dy-13} rx="4" width="40" height="26" fill="#29384b" stroke="#526780"/>
        <text x={dx} y={dy+6.2} fontSize="17" fontFamily="var(--mono)" fontWeight="700" fill="#d4e4fb" textAnchor="middle">S{n}</text>
      </g>)}
      {shape.start && <g transform={`translate(${shape.start[0]},${shape.start[1]})`}>
        <path d="M0 4V-37" fill="none" stroke="#080e17" strokeWidth="7" />
        <path d="M0 4V-37" fill="none" stroke="white" strokeWidth="3"/>
        <path d="M1-36H25V-18H1Z" fill="#fafafa"/>
        <path d="M1-36h6v6H1zm12 0h6v6h-6zM7-30h6v6H7zm12 0h6v6h-6zM1-24h6v6H1zm12 0h6v6h-6z" fill="#141921"/>
      </g>}
      {dot && <g transform={`translate(${dot[0]},${dot[1]})`}>
        <circle r="26" fill="#ff414c" fillOpacity=".24"/>
        <circle r="15" fill="#ff404d" stroke="white" strokeWidth="4"/>
        <circle r="5" fill="#fff"/>
      </g>}
    </svg> : <div className="map-empty">
      <MapPinned/><b>{s ? '等待世界坐标' : '等待赛道数据'}</b>
      {!broadcast && <span>{s ? '该数据源需要提供车辆位置' : '进入赛道后自动绘制'}</span>}
    </div>}
    {shown(t,'progress') && <div className="map-meta">
      <span className="flex"><FlagTriangleRight/>{open ? '开放路线' : complete ? '完整赛道' : '地图构建中'}</span>
      {present(length) && <b>{num(length * (imperial ? .000621371 : .001),3,imperial ? ' MI' : ' KM')}</b>}
      <div className="linear"><i style={{ width: ready ? clamp(s!.progress!)*100+'%' : 0 }}/></div>
      <b>{pct(s?.progress)}</b>
    </div>}
  </div>
}
