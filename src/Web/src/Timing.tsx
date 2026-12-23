import { Flag, Trophy } from 'lucide-react'
import { drive, position, stats } from './stream'
import { clamp, delta, duration, na, num, pad, pct, present, split, time, tone } from './format'
import { labels, shown, useImperial } from './layouts'
import type { Props } from './Driving'
import { Bar } from './Driving'

export function CurrentLap({ t }: Props) {
  const frame = drive.use(), d = frame?.data
  const ms = d?.deltaMs
  return <div className="lap-now">
    {shown(t,'current') && <b className="timer-digits">{time(d?.currentMs)}</b>}
    {shown(t,'delta') && <div className={'delta-line ' + tone(ms)}>
      <span>LIVE Δ</span>
      <div className="delta-track">
        {present(ms) && <i style={{
          width: Math.abs(clamp(ms / 1500,-1,1))*50+'%', [ms < 0 ? 'right' : 'left']: '50%'
        }}/>}
      </div>
      <b>{delta(ms)}</b>
    </div>}
  </div>
}

export function LapFlag() {
  const frame = position.use()
  const d = frame?.data
  const [text, color] = !d ? [na,''] : d.inPit ? ['PIT','amber'] : d.playerControlled === false ? ['非玩家','amber']
    : d.lapValid == null ? ['待确认','amber'] : d.lapValid ? ['有效','green'] : ['无效','red']
  return <div className="lap-flag"><b>LAP {frame?.lap ? pad(frame.lap) : '—'}</b>
    <span className={color}><Flag/>{text}</span></div>
}

export function Best({ t, broadcast }: Props) {
  const st = stats.use()?.data
  const d = position.use()?.data
  const entries = [
    ['personal', 'PB', st?.personalBest], ['today', 'TODAY', st?.todayBest],
    ['session', 'SESSION', st?.sessionBest ?? d?.bestMs], ['ideal', 'OPTIMAL', st?.theoretical ?? d?.idealMs],
    ['last', 'LAST LAP', st?.last ?? d?.lastMs]
  ] as const
  return <div className="best-list">
    {entries.filter(([key]) => shown(t,key)).map(([key,caption,ms]) => <div key={key} className={key === 'personal' ? 'pb' : ''}>
      <span>{labels[key]} <small>{caption}</small></span>
      {key === 'last' && shown(t,'previous') && <em className={tone(st?.lastDelta)}>Δ {delta(st?.lastDelta)}</em>}
      <b>{time(ms)}</b>
    </div>)}
    {shown(t,'previous') && !shown(t,'last') && <div><span>上圈 Δ</span><b className={tone(st?.lastDelta)}>{delta(st?.lastDelta)}</b></div>}
    {!broadcast && !t.fields.length && <span>未选择字段</span>}
  </div>
}

export function Sectors({ t }: Props) {
  const d = position.use()
  const st = stats.use()?.data
  const now = d?.data?.sector
  return <div className="sectors">{[0,1,2].map(i => {
    const current = d?.splits?.[i] ?? d?.data?.splitsMs?.[i]
    const best = st?.sectorBest?.[i]
    const recent = current ?? st?.lastSectors?.[i]
    const diff = present(recent) && present(best) ? recent-best : null
    return <div key={i} className={now === i+1 ? 'sector active' : 'sector'}>
      <div className="sector-name"><b>S{i+1}</b>
        {now === i+1 && <i>当前段</i>}
        <span>{present(current) ? '本圈' : present(recent) ? '上圈' : '—'}</span></div>
      {shown(t,'current') && <strong>{split(recent)}</strong>}
      {shown(t,'delta') && <em className={tone(diff)}>Δ {delta(diff)}</em>}
      {shown(t,'best') && <div className="sector-best"><span>最佳</span><b>{split(best)}</b></div>}
    </div>
  })}</div>
}

export function Goal({ small = false }: { small?: boolean }) {
  const c = stats.use()?.data?.challenge
  const training = c?.rule === 'Completed'
  const count = training ? c.completedCount : c?.count
  return <div className={small ? 'goal inline' : 'goal'}>
    <span><Trophy/> {training ? '训练 · 完整圈' : '千圈挑战 · 有效'}</span>
    <Bar value={c && count != null ? clamp(count / c.target) : null} color={training ? '#edb550' : '#f3545f'}/>
    <b>{num(count)} <small>/ {c?.target ?? 1000}</small></b>
  </div>
}

export function Statistics({ t }: Props) {
  const s = stats.use()?.data
  const imperial = useImperial(t)
  const distance = (meters?: number) => present(meters) ? num(meters * (imperial ? .000621371 : .001),1) : na
  return <div className="stats">
    <div className="totals">
      {shown(t,'laps') && <div><span>今日 / 总圈数</span><b>{num(s?.today.laps)} <small>/ {num(s?.total.laps)}</small></b></div>}
      {shown(t,'elapsed') && <div><span>今日驾驶</span><b>{duration(s?.today.driveMs)}</b></div>}
      {shown(t,'valid') && <div><span>累计有效率</span><b className="green">{s?.total.laps ? pct(s.total.valid/s.total.laps) : na}</b></div>}
      {shown(t,'distance') && <div><span>总里程 · {imperial ? 'MI' : 'KM'}</span><b>{distance(s?.total.distanceM)}</b></div>}
      {shown(t,'elapsed') && <div><span>累计驾驶</span><b>{duration(s?.total.driveMs)}</b></div>}
      {shown(t,'valid') && <div><span>有效圈数</span><b>{num(s?.total.valid)}</b></div>}
    </div>
    {shown(t,'challenge') && <Goal small/>}
  </div>
}
export function DriveTime({ t }: Props) {
  const total = stats.use()?.data?.total
  const imperial = useImperial(t)
  const showTime = !t.fields.length || shown(t, 'elapsed')
  const showDist = shown(t, 'distance')
  const dist = present(total?.distanceM)
    ? num(total.distanceM * (imperial ? .000621371 : .001), 1, imperial ? ' MI' : ' KM')
    : na
  return <div className="drive-time">
    {showTime && <div><span>累计驾驶 <small>DRIVE TIME</small></span><b>{duration(total?.driveMs)}</b></div>}
    {showDist && <div><span>总里程 <small>TOTAL DIST</small></span><b>{dist}</b></div>}
  </div>
}
