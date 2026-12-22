import { Droplet, Thermometer } from 'lucide-react'
import { drive, position, vehicle } from './stream'
import { clamp, gear, na, num, pct, present } from './format'
import type { Qty } from './format'
import type { Tile } from './layouts'
import { shown, useImperial } from './layouts'

export type Props = { t: Tile; broadcast: boolean }
export function Bar({ value, color }: { value: Qty; color?: string }) {
  return <div className="linear"><i style={{ width: (present(value) ? clamp(value)*100 : 0) + '%', backgroundColor: color }}/></div>
}

export function Speed({ t }: Props) {
  const d = drive.use()?.data, imperial = useImperial(t)
  const rpm = d?.rpm, limit = d?.maxRpm
  const fraction = present(rpm) && present(limit) && limit > 0 ? rpm / limit : null
  return <div className={'power ' + (fraction != null && fraction >= .95 ? 'shift' : '')}>
    <div className="motion">
      {shown(t,'speed') && <div className="velocity"><b>{present(d?.speed) ? num(d.speed * (imperial ? .621371 : 1)) : na}</b>
        <span>{imperial ? 'MPH' : 'KM/H'}</span></div>}
      {shown(t,'gear') && <div className={'gear ' + (!present(d?.gear) ? 'absent' : '')}>
        <b>{gear(d?.gear)}</b><span>GEAR</span></div>}
    </div>
    {shown(t,'rpm') && <div className="rpm">
      <div className="revs">{Array.from({ length: 36 }, (_,i) =>
        <i key={i} className={fraction == null || i >= fraction * 36 ? '' : i < 26 ? 'go' : i < 31 ? 'amber' : 'limit'} />)}</div>
      <div><b>{num(rpm)} <small>RPM</small></b><span>{d?.pitLimiter && 'PIT LIMITER · '}MAX {num(limit)}</span></div>
    </div>}
  </div>
}

const inputs = [
  ['throttle','油门','THR','#4ade95'], ['brake','刹车','BRK','#ff606d'],
  ['clutch','离合','CLT','#65b4ff'], ['handbrake','手刹','H/B','#f8ba5b']
] as const
export function Pedals({ t }: Props) {
  const d = drive.use()?.data
  return <div className="pedals">{inputs.filter(([k]) => shown(t,k)).map(([key,name,short,color]) =>
    <div key={key}><span>{name} <small>{short}</small></span>
      <Bar value={d?.[key]} color={color}/><b>{pct(d?.[key])}</b></div>
  )}</div>
}

function GPlot({ compact = false }: { compact?: boolean }) {
  const a = position.use()?.data?.accelerationG
  const x = a?.[0], z = a?.[2]
  return <div className={'g-force' + (compact ? ' compact' : '')}>
    {!compact && <svg viewBox="0 0 140 140" stroke="#465466" fill="none">
      <circle cx="70" cy="70" r="64"/><circle cx="70" cy="70" r="42"/>
      <circle cx="70" cy="70" r="21"/><path d="M3 70h134M70 3v134"/>
      {present(x) && present(z) && <circle cx={70+clamp(x,-3,3)*21} cy={70-clamp(z,-3,3)*21} r="7" stroke="#fff" strokeWidth="2" fill="#f24851"/>}
    </svg>}
    <div><span>LAT <b>{num(x,2,'g')}</b></span><span>LON <b>{num(z,2,'g')}</b></span></div>
  </div>
}
export function Gforce() { return <GPlot/> }

export function Wheel({ t }: Props) {
  const d = drive.use()?.data
  const value = d?.steer
  return <div className="wheel">
    {shown(t, 'steer') && <>
      <svg viewBox="-4 -13 178 154" role="img" aria-label="方向盘转角">
        <g transform={`rotate(${value ?? 0} 85 64)`} opacity={present(value) ? 1 : .32}>
          <path d="M38 14Q17 14 14 37L11 79Q14 113 43 113L127 113Q156 113 159 79L156 37Q153 14 132 14Z"
            stroke="#657389" fill="none" strokeWidth="9"/>
          <path d="M85 14v8" stroke="#ff505c" strokeWidth="14"/>
          <path d="M19 29 57 39H113L151 29 150 78 109 96H61L20 78Z" fill="#263140" stroke="#586579" strokeWidth="2"/>
          <path d="M21 34Q14 68 20 89M149 34Q156 68 150 89" stroke="#acb8c9" strokeWidth="13" strokeLinecap="round"/>
          <circle cx="85" cy="67" r="19" fill="#101621" stroke="#465568" strokeWidth="3"/>
          <path d="m73 74 5-14h6l5 8 3-8h6l-5 14h-6l-5-8-3 8Z" fill="#ff4f59"/>
          {[43,127].map(x => <g key={x}><circle cx={x} cy="52" r="5" fill="#5cbbfc"/><circle cx={x} cy="70" r="5" fill="#ff636e"/></g>)}
        </g>
      </svg>
      <b>{present(value) ? num(value,1,'°') : present(d?.steeringInput) ? pct(d.steeringInput) : na}</b>
    </>}
    <GPlot compact/>
  </div>
}

const wheelNames = ['FL','FR','RL','RR']
export function Tyres({ t }: Props) {
  const v = vehicle.use()
  const unit = t.unit === 'kpa' ? 'kPa' : t.unit === 'bar' ? 'bar' : 'psi'
  const factor = unit === 'kPa' ? 6.894757 : unit === 'bar' ? .06894757 : 1
  const imperial = useImperial(t)
  const temp = (x: Qty) => present(x) ? num(imperial ? x*1.8+32 : x,0,imperial ? '°F' : '°C') : na
  return <div className="tyres">{wheelNames.map((name,i) => {
    const heat = v?.tyreCore?.[i], pressure = v?.pressure?.[i]
    const color = !present(heat) ? '#425063' : heat < 65 ? '#67baff' : heat > 110 ? '#ff6872' : heat > 99 ? '#eeb65d' : '#48d694'
    return <div className="tyre" key={name}>
      <i style={{ color }}><span>{name}</span></i>
      <div>
        {shown(t,'pressure') && <b>{present(pressure) ? num(pressure * factor, unit === 'bar' ? 2 : unit === 'kPa' ? 0 : 1) : na} <small>{unit}</small></b>}
        {shown(t,'temperature') && <strong style={{color}}>{temp(heat)}</strong>}
        {shown(t,'brakes') && <span className="brake-temp">BRK {temp(v?.brakeTemp?.[i])}</span>}
      </div>
    </div>
  })}</div>
}

export function FuelStatus({ t }: Props) {
  const v = vehicle.use()
  const d = position.use()?.data
  const imperial = useImperial(t)
  const box = (n: Qty) => present(n) ? num(n*(imperial ? .264172 : 1),1) : na
  return <div className="fuel">
    {shown(t,'fuel') && <>
      <div className="fuel-main"><b>{box(v?.fuel)} <small>{imperial ? 'GAL' : 'L'}</small></b><span>{num(v?.fuelLaps,1)} <small>LAPS</small></span></div>
      <Bar value={v?.fuelCapacity && present(v.fuel) ? v.fuel / v.fuelCapacity : null} color="#69baff"/>
      <div className="fuel-info"><span><Droplet/> 每圈</span><b>{box(v?.fuelPerLap)} {imperial ? 'gal' : 'L'}</b></div>
    </>}
    {shown(t,'aids') && <div className="aids">
      <span className={d?.tcActive ? 'amber' : ''}>TC <b>{num(v?.tc)}</b></span>
      <span className={d?.absActive ? 'amber' : ''}>ABS <b>{num(v?.abs)}</b></span>
      <span>BB <b>{pct(v?.brakeBias)}</b></span>
    </div>}
    {(shown(t,'weather') || shown(t,'engine')) && <div className="climate">
      {shown(t,'engine') && <span><Thermometer/> {num(v?.coolant,0,'°C')}</span>}
      {shown(t,'weather') && <span>路面 {num(v?.road,0,'°C')}</span>}
    </div>}
  </div>
}
