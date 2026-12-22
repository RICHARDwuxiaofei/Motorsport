import { useState } from 'react'
import { Activity, Check, CirclePause, Copy, Cpu, Database, Play, PlugZap, Radio, Route, Unplug } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import type { ReactNode } from 'react'
import { api, diag, events, link, position, route, session, stats, vehicle } from './stream'
import { delta, displayMode, game, gear, na, num, pct, phaseName, present, reason, stamp, time, track, yes } from './format'
import type { Qty } from './format'

export function InfoCard({ title, icon: Icon, rows, children }:
  { title: string; icon: LucideIcon; rows: [string, ReactNode][]; children?: ReactNode }) {
  return <section className="card info-card"><h2><Icon/>{title}</h2>
    <dl>{rows.map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value ?? na}</dd></div>)}</dl>
    {children}</section>
}
export function Controls() {
  const l = link.use()
  const snapshot = diag.use()
  const [error, setError] = useState('')
  if (!l.mode || l.mode === 'Practice') return null
  const run = (command: string) => async () => {
    try { setError(''); await api('control/' + command,'POST') }
    catch (err) { setError(err instanceof Error ? err.message : '操作失败') }
  }
  const disabled = !l.connected || !snapshot?.ready || snapshot.ended
  return <div className="controls">
    {error && <span className="red">{error}</span>}
    <span className="muted">{snapshot?.ended ? '回放结束' : displayMode(l.mode) + ' 控制'}</span>
    <button disabled={disabled || l.phase !== 'Live'} onClick={run('pause')}><CirclePause/>暂停</button>
    <button disabled={disabled || snapshot.offline} onClick={run('offline')}><Unplug/>模拟断开</button>
    <button disabled={disabled || l.phase === 'Live'} onClick={run('resume')}><Play/>恢复</button>
  </div>
}

const hz = (v: Qty) => num(v,2,' Hz')
const ms = (v: Qty) => num(v,1,' ms')
const pair = (a: Qty,b: Qty) => num(a,1) + ' / ' + num(b,1,' GiB')
function DataCard() {
  const frame = position.use(), s = frame?.data, v = vehicle.use()
  return <InfoCard title="标准化字段 · SAMPLE" icon={Activity} rows={[
    ['速度 / 挡位 / 转速', num(s?.speed,1,' km/h') + ' · ' + gear(s?.gear) + ' · ' + num(s?.rpm,0,' rpm')],
    ['油门 / 刹车 / 离合', [s?.throttle,s?.brake,s?.clutch].map(pct).join(' · ')],
    ['手刹 / 转向', pct(s?.handbrake) + ' · ' + num(s?.steer,1,'°')],
    ['当前圈 / 上一圈', time(s?.currentMs) + ' · ' + time(s?.lastMs)],
    ['实时差值 / 进度', delta(s?.deltaMs) + ' · ' + pct(s?.progress)],
    ['游戏有效 / 玩家控制', yes(s?.lapValid) + ' · ' + yes(s?.playerControlled)],
    ['进站 / 限速器', yes(s?.inPit) + ' · ' + yes(s?.pitLimiter)],
    ['计圈器 / 分段', num(s?.completed) + ' · ' + num(s?.sector)],
    ['燃油 / 水温', num(v?.fuel,2,' L') + ' · ' + num(v?.coolant,1,' °C')],
    ['补充字段来源', v?.supplement]
  ]}/>
}
function LocationCard() {
  const s = position.use()?.data, p = s?.location, map = route.use()
  const v = vehicle.use()
  return <InfoCard title="位置与环境 · TRACK" icon={Route} rows={[
    ['路线点数', map ? map.points.length : na], ['缓存状态', !map ? na : map.open ? '开放路线' : map.complete ? '完整' : '构建中'],
    ['坐标来源', p?.origin], ['X / Y / Z  (m)', [p?.x,p?.y,p?.z].map(q => num(q,1)).join(' · ')],
    ['横向 / 纵向', [s?.accelerationG?.[0],s?.accelerationG?.[2]].map(q => num(q,2,'g')).join(' · ')],
    ['天气', v?.weather], ['气温 / 路温', num(v?.air,1,' °C')+' · '+num(v?.road,1,' °C')],
    ['胎压  FL / FR / RL / RR', v?.pressure?.map(p => num(p,1)).join(' · ')],
    ['胎温  FL / FR / RL / RR', v?.tyreCore?.map(p => num(p,1)).join(' · ')],
    ['游戏 FPS', num(v?.fps,1)]
  ]}/>
}
export function Debug() {
  const l = link.use(), stream = diag.use(), d = stream?.data
  const meta = session.use(), s = stats.use(), h = d?.hardware
  const frame = position.use()?.data
  const log = events.use()
  const [copied, setCopied] = useState(false)
  const pages = l.source === 'AC' || l.source === 'ACEVO'
  async function copySummary() {
    const lines = [
      `Nagi Motorsport v0.1.0 | Mode=${l.mode ?? na} | Phase=${l.phase} | Source=${l.source ?? na}`,
      `Game=${meta?.game ?? na} | Version=${meta?.version ?? na} | Protocol=${meta?.protocol ?? na}`,
      `Car=${meta?.car ?? na} | CarClass=${meta?.carClass ?? na} | Track=${meta?.track ?? na} | Layout=${meta?.layout ?? na} | LengthM=${num(meta?.trackLengthM, 1)}`,
      `Pages(B)=${pages && d ? `${d.physicsBytes}/${d.graphicsBytes}/${d.staticBytes}` : na} | PollHz=${num(d?.pollHz, 1)} | UniqueHz=${num(d?.uniqueHz, 1)} | PhysHz=${num(d?.physicsHz, 1)} | GraphHz=${num(d?.graphicsHz, 1)}`,
      `LapValid=${yes(frame?.lapValid)} | Completed=${num(frame?.completed)} | CoordOrigin=${frame?.location?.origin ?? na} | SteerDeg=${num(frame?.steer, 1)} | SteerIn=${pct(frame?.steeringInput)} | Queue=${num(d?.queueDepth)}/${num(d?.capacity)} | Dropped=${num(d?.dropped)}`
    ]
    try {
      await navigator.clipboard.writeText(lines.join('\n'))
      setCopied(true)
      setTimeout(() => setCopied(false), 2000)
    } catch { /* clipboard unavailable */ }
  }
  return <main className="page">
    <div className="page-heading">
      <div><p>DATA ACQUISITION</p><h1>采集诊断</h1></div>
      <div className="controls">
        <button onClick={copySummary}>{copied ? <><Check/>已复制脱敏摘要</> : <><Copy/>复制脱敏诊断</>}</button>
        <Controls/>
      </div>
    </div>
    <div className="health-line"><Radio/><b>{!l.connected ? '正在重连服务' : phaseName[l.phase]}</b>
      <span>{stream?.error ? reason[stream.error] || stream.error : l.mode === 'Practice'
        ? '启动游戏并进入赛道后自动录制。采样率按实际变化统计。'
        : '已隔离测试记录。此页频率只代表当前演示或文件回放。'}</span></div>
    <div className="card-grid">
      <InfoCard title="数据源 · SESSION" icon={PlugZap} rows={[
        ['游戏', game(meta)], ['版本 / 协议', [meta?.version, meta?.protocol].filter(Boolean).join(' · ') || na],
        ['车辆', meta?.car], ['赛道', track(meta)], ['类型', meta?.sessionType], ['来源', l.source],
        ['SimHub Bridge', d?.bridge], ['DiRT UDP', d?.udp], ['正式挑战会话', yes(s?.run?.challenge)],
        ['会话 ID', s?.run?.id]
      ]}/>
      <InfoCard title="采样时序 · ACQUISITION" icon={Activity} rows={[
        ['轮询频率', hz(d?.pollHz)], ['唯一帧频率', hz(d?.uniqueHz)],
        ['物理页变化 / 年龄', hz(d?.physicsHz) + ' · ' + ms(d?.physicsAgeMs)],
        ['计时页变化 / 年龄', hz(d?.graphicsHz) + ' · ' + ms(d?.graphicsAgeMs)],
        ['物理 / 计时 / 静态 (B)', pages && d ? [d.physicsBytes,d.graphicsBytes,d.staticBytes].join(' / ') : na],
        ['有效接收帧', num(d?.frames)], ['数据年龄', ms(d?.ageMs)], ['重复 / 撕裂', num(d?.duplicates) + ' / ' + num(d?.torn)],
        ['丢弃 / 拒收', num(d?.dropped)+' / '+num(d?.rejected)], ['Bridge 报告丢弃', d?.bridge === 'Connected' ? num(d.bridgeDropped) : na]
      ]}/>
      <InfoCard title="记录与恢复 · STORAGE" icon={Database} rows={[
        ['记录状态', l.recording ? 'RECORDING' : 'STANDBY'], ['队列占用', num(d?.queueDepth) + ' / ' + num(d?.capacity)],
        ['队列延迟', ms(d?.storageDelayMs)], ['最近写入耗时', ms(d?.writeMs)], ['本块待写入', num(s?.buffered,0,' 帧')],
        ['最近提交', s?.writtenMs ? stamp(s.writtenMs) : na], ['可用空间', present(d?.freeBytes) ? num(d.freeBytes/2**30,2,' GiB') : na],
        ['启动时恢复会话', d?.recovery?.runs], ['重建分块', d?.recovery?.reindexed], ['恢复失败', d?.recovery?.failed]
      ]}/>
      <DataCard/><LocationCard/>
      <InfoCard title="资源占用 · SYSTEM" icon={Cpu} rows={[
        ['CPU',num(h?.cpu,1,'%')], ['GPU',num(h?.gpu,1,'%')], ['内存',pair(h?.memoryGiB,h?.memoryTotalGiB)],
        ['显存',pair(h?.vramGiB,h?.vramTotalGiB)], ['服务 CPU',num(h?.processCpu,2,'%')],
        ['服务工作集',num(h?.processMiB,1,' MiB')], ['托管堆',num(h?.managedMiB,1,' MiB')]
      ]}><p className="explain">页面显示最近观察到的变化频率。缺少计数器时无法判断源端丢包。N/A 表示接口未提供或当前没有可信读数。</p></InfoCard>
    </div>
    <section className="card timeline"><h2>最近会话事件</h2>
      {!log.length && <span className="muted">等待事件</span>}
      {log.map((e,i) => <div key={i}><time>{stamp(e.utcMs,false)}</time> LAP {e.lap} <b>{reason[e.kind] ?? e.kind}</b></div>)}
    </section>
  </main>
}
