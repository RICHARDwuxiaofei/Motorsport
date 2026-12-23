import { useMemo, useState } from 'react'
import {
  ArrowLeft, CheckCircle2, Database, Download, Filter, Flag, History as HistoryIcon,
  RefreshCw, RotateCcw, ShieldCheck, Timer, Wrench
} from 'lucide-react'
import { Curve } from './Curve'
import { LapComparePlot, LapHeatmapPath, ProgressionChart } from './Compare'
import type { HoverTelemetry } from './Compare'
import { delta, displayMode, duration, game, na, num, pad, pct, present, reason, split, stamp, time, tone, track, verdict } from './format'
import { tile } from './layouts'
import { api, link, useData } from './stream'
import type { Event, Lap, LapPeer, ProgressionPoint, Run, Trace, TraceRow } from './types'

type SessionResponse = { run: Run; laps: Lap[]; events: Event[]; chunks: number }
type LapResponse = { lap: Lap; run: Run | null; peers?: LapPeer[] }
type Inspection = { frames: number; chunks: number; rebuilt: number }

const verdictClass: Record<Lap['verdict'], string> = {
  Valid: 'badge green', Invalid: 'badge red', Pending: 'badge amber', Incomplete: 'badge muted'
}

export function History() {
  const l = link.use()
  const [date, setDate] = useState('')
  const [gameFilter, setGame] = useState('')
  const [carFilter, setCar] = useState('')
  const [trackFilter, setTrack] = useState('')
  const [rev, setRev] = useState(0)
  const catalog = useData<Run[]>('history', rev)
  const query = useMemo(() => {
    const p = new URLSearchParams()
    if (date) p.set('date', date)
    if (gameFilter) p.set('game', gameFilter)
    if (carFilter) p.set('car', carFilter)
    if (trackFilter) p.set('track', trackFilter)
    const s = p.toString()
    return s ? 'history?' + s : 'history'
  }, [date, gameFilter, carFilter, trackFilter])
  const progQuery = useMemo(() => query.replace(/^history/, 'history/progression'), [query])
  const filtered = useData<Run[]>(query, rev)
  const progression = useData<ProgressionPoint[]>(progQuery, rev)
  const all = catalog.data ?? []
  const runs = filtered.data ?? []
  const games = useMemo(() => [...new Set(all.map(r => r.info.game).filter(Boolean))].sort(), [all])
  const cars = useMemo(() => [...new Set(all.map(r => r.info.car).filter((x): x is string => !!x))].sort(), [all])
  const tracks = useMemo(() => [...new Set(all.map(r => r.info.track).filter((x): x is string => !!x))].sort(), [all])
  const totals = useMemo(() => runs.reduce((a, r) => ({
    laps: a.laps + r.laps, valid: a.valid + r.valid,
    distance: a.distance + r.distanceM, drive: a.drive + r.driveMs
  }), { laps: 0, valid: 0, distance: 0, drive: 0 }), [runs])
  const hasFilter = !!(date || gameFilter || carFilter || trackFilter)
  const clear = () => { setDate(''); setGame(''); setCar(''); setTrack('') }

  return <main className="page">
    <div className="page-heading">
      <div><p>TRAINING ARCHIVE</p><h1>历史记录</h1></div>
      <div className="controls">
        {l.mode && l.mode !== 'Practice' && <span className="tag yellow">{displayMode(l.mode)} · 隔离历史</span>}
        <button onClick={() => setRev(v => v + 1)}><RefreshCw/>刷新</button>
      </div>
    </div>

    <section className="card filter-bar">
      <div className="filter-group">
        <label><span>日期</span><input aria-label="按日期筛选" type="date" value={date} onChange={e => setDate(e.target.value)}/></label>
        <label><span>游戏</span><select aria-label="按游戏筛选" value={gameFilter} onChange={e => setGame(e.target.value)}>
          <option value="">全部游戏</option>
          {games.map(g => <option key={g} value={g}>{game({ game: g } as Run['info'])}</option>)}
        </select></label>
        <label><span>车辆</span><select aria-label="按车辆筛选" value={carFilter} onChange={e => setCar(e.target.value)}>
          <option value="">全部车辆</option>
          {cars.map(c => <option key={c} value={c}>{c}</option>)}
        </select></label>
        <label><span>赛道</span><select aria-label="按赛道筛选" value={trackFilter} onChange={e => setTrack(e.target.value)}>
          <option value="">全部赛道</option>
          {tracks.map(t => <option key={t} value={t}>{t}</option>)}
        </select></label>
      </div>
      {hasFilter && <button onClick={clear}><Filter/>清除筛选</button>}
    </section>

    <div className="summary-strip">
      <div className="stat-box"><span>会话数</span><b>{runs.length}</b></div>
      <div className="stat-box"><span>有效 / 总圈</span><b>{totals.valid} <small>/ {totals.laps}</small></b></div>
      <div className="stat-box"><span>有效圈比例</span><b className="green">{totals.laps ? pct(totals.valid / totals.laps) : na}</b></div>
      <div className="stat-box"><span>累计里程</span><b>{num(totals.distance / 1000, 1, ' km')}</b></div>
      <div className="stat-box"><span>驾驶时长</span><b>{duration(totals.drive)}</b></div>
    </div>

    <ProgressionChart points={progression.data ?? []} title="圈速进步趋势" subtitle={hasFilter ? '按当前筛选' : '最近完整计时圈'}/>

    <section className="card table-card">
      <h2><HistoryIcon/>会话列表</h2>
      {filtered.error ? <div className="empty-box red">加载失败：{filtered.error}</div>
        : filtered.data === undefined ? <div className="empty-box muted">正在加载历史记录…</div>
        : runs.length === 0 ? <div className="empty-box muted">{hasFilter ? '当前筛选条件下没有匹配的会话。' : '暂无历史会话，开始驾驶后将自动记录。'}</div>
        : <div className="table-wrap"><table className="data-table">
          <thead><tr>
            <th>开始时间</th><th>游戏 / 来源</th><th>赛道与布局</th><th>车辆</th>
            <th>有效 / 总圈</th><th>最佳圈速</th><th>时长</th><th>里程</th><th>状态</th><th/>
          </tr></thead>
          <tbody>{runs.map(r => <tr key={r.id}>
            <td><time>{stamp(r.startMs)}</time></td>
            <td>{game(r.info)} <span className="pill">{r.source}</span>
              {r.challenge && <span className="pill challenge">挑战</span>}</td>
            <td>{track(r.info)}</td>
            <td>{r.info.car ?? na}</td>
            <td><b className="green">{r.valid}</b> <span className="muted">/ {r.laps}</span></td>
            <td><b className={r.bestMs ? 'purple' : ''}>{time(r.bestMs)}</b></td>
            <td><b>{duration(r.driveMs)}</b></td>
            <td><b>{num(r.distanceM / 1000, 2, ' km')}</b></td>
            <td><span className={r.endMs == null ? 'badge green' : 'badge muted'}>
              {r.endMs == null ? '录制中' : reason[r.endReason ?? ''] ?? r.endReason ?? '已结束'}</span></td>
            <td className="action-cell"><a className="button small" href={'/history/session/' + r.id}>查看详情</a></td>
          </tr>)}</tbody>
        </table></div>}
    </section>
  </main>
}

export function SessionDetail({ id }: { id: string }) {
  const [rev, setRev] = useState(0)
  const detail = useData<SessionResponse>('sessions/' + encodeURIComponent(id), rev)
  const trace = useData<Trace>('sessions/' + encodeURIComponent(id) + '/trace', rev)
  const [status, setStatus] = useState<{ text: string; tone?: string }>({ text: '' })
  const [busy, setBusy] = useState('')

  async function runExport(format: 'csv' | 'parquet' | 'raw') {
    setBusy(format)
    setStatus({ text: '' })
    try {
      const r = await fetch('/api/sessions/' + encodeURIComponent(id) + '/export/' + format,
        { cache: 'no-store', credentials: 'omit' })
      if (!r.ok) throw Error(r.status === 409 ? '请先结束当前会话再导出' : r.status === 422 ? '数据完整性校验未通过' : '导出失败 (' + r.status + ')')
      const blob = await r.blob()
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = 'nagi-' + id + (format === 'raw' ? '-private.zip' : '.' + format)
      a.click()
      setTimeout(() => URL.revokeObjectURL(url), 1000)
      setStatus({ text: '已生成导出文件：' + a.download, tone: 'green' })
    } catch (e) { setStatus({ text: e instanceof Error ? e.message : '导出失败', tone: 'red' }) }
    finally { setBusy('') }
  }

  async function inspect(action: 'verify' | 'reparse') {
    setBusy(action)
    setStatus({ text: '' })
    try {
      const res = await api<Inspection>('sessions/' + encodeURIComponent(id) + '/' + action, 'POST')
      setStatus({
        text: action === 'verify'
          ? `完整性校验通过：${res.chunks} 个分块，共 ${res.frames} 帧`
          : `已重新解析并重建 ${res.rebuilt} 个 Parquet 分块（共 ${res.frames} 帧，圈速判定保持不变）`,
        tone: 'green'
      })
      if (action === 'reparse') setRev(v => v + 1)
    } catch (e) { setStatus({ text: e instanceof Error ? e.message : '操作失败', tone: 'red' }) }
    finally { setBusy('') }
  }

  if (detail.error) return <main className="page">
    <a className="back-link" href="/history"><ArrowLeft/>返回历史记录</a>
    <div className="card empty-box red">无法读取会话：{detail.error}</div>
  </main>
  if (!detail.data) return <main className="page"><div className="empty-box muted">正在加载会话详情…</div></main>

  const { run, laps, events, chunks } = detail.data
  const closed = run.endMs != null && run.frames > 0
  const sessionProg: ProgressionPoint[] = laps
    .filter(l => l.timeMs != null && l.timeMs > 0 && (l.verdict === 'Valid' || l.verdict === 'Invalid'))
    .map(l => ({
      id: l.id, runId: l.runId, number: l.number, endMs: l.endMs, timeMs: l.timeMs!,
      verdict: l.verdict, game: run.info.game, car: run.info.car, track: run.info.track, layout: run.info.layout
    }))
  return <main className="page">
    <a className="back-link" href="/history"><ArrowLeft/>返回历史记录</a>
    <div className="page-heading">
      <div>
        <p>SESSION DETAIL · {run.source} · {displayMode(run.mode)}</p>
        <h1>{track(run.info)} {run.challenge && <span className="pill challenge">正式挑战</span>}</h1>
        <span className="subline">{game(run.info)} · {run.info.car ?? na} · {stamp(run.startMs)}</span>
      </div>
      <div className="controls">
        <button disabled={!closed || !!busy} onClick={() => runExport('csv')}><Download/>导出 CSV</button>
        <button disabled={!closed || !!busy} onClick={() => runExport('parquet')}><Download/>导出 Parquet</button>
        <button disabled={!closed || !!busy} onClick={() => runExport('raw')} title="包含 L0 原始私有分块，请勿公开发布"><Database/>导出原始 L0</button>
        <button disabled={!closed || !!busy} onClick={() => inspect('verify')}><ShieldCheck/>校验完整性</button>
        <button disabled={!closed || !!busy} onClick={() => inspect('reparse')}><Wrench/>重解析 Parquet</button>
      </div>
    </div>

    {status.text && <div className={'banner ' + (status.tone ?? '')} role="status">{status.text}</div>}

    <div className="summary-strip">
      <div className="stat-box"><span>有效 / 总圈</span><b>{run.valid} <small>/ {run.laps}</small></b></div>
      <div className="stat-box"><span>会话最佳</span><b className="purple">{time(run.bestMs)}</b></div>
      <div className="stat-box"><span>驾驶时长</span><b>{duration(run.driveMs)}</b></div>
      <div className="stat-box"><span>行驶里程</span><b>{num(run.distanceM / 1000, 2, ' km')}</b></div>
      <div className="stat-box"><span>记录帧数 / 分块</span><b>{run.frames} <small>/ {chunks}</small></b></div>
      <div className="stat-box"><span>结束状态</span><b>{run.endMs == null ? '录制中' : reason[run.endReason ?? ''] ?? run.endReason ?? '已结束'}</b></div>
    </div>

    <section className="card trace-card">
      <div className="card-top">
        <h2><Timer/>会话遥测概览</h2>
        <span className="muted">{trace.data ? `${trace.data.points.length} 采样点（步长 ${trace.data.stride}）` : '加载曲线中…'}</span>
      </div>
      <div className="trace-plot"><Curve history={trace.data?.points ?? []}/></div>
    </section>

    <ProgressionChart points={sessionProg} title="本场圈速节奏" subtitle="点击任意圈进入遥测对比"/>

    <section className="card table-card">
      <h2><Flag/>单圈成绩（含有效圈与无效圈）</h2>
      {laps.length === 0 ? <div className="empty-box muted">此会话尚未记录完整单圈。</div>
        : <div className="table-wrap"><table className="data-table">
          <thead><tr>
            <th>圈号</th><th>判定</th><th>原因</th><th>圈速</th><th>Δ vs 最佳</th>
            <th>S1</th><th>S2</th><th>S3</th><th>正式挑战</th><th/>
          </tr></thead>
          <tbody>{laps.map(l => <tr key={l.id}>
            <td><b>LAP {pad(l.number)}</b></td>
            <td><span className={verdictClass[l.verdict]}>{verdict[l.verdict]}</span></td>
            <td className="muted">{reason[l.reason] ?? l.reason}</td>
            <td><b className={l.verdict === 'Valid' ? '' : 'muted'}>{time(l.timeMs)}</b></td>
            <td><b className={tone(l.deltaMs)}>{delta(l.deltaMs)}</b></td>
            <td><b>{split(l.sectors[0])}</b></td>
            <td><b>{split(l.sectors[1])}</b></td>
            <td><b>{split(l.sectors[2])}</b></td>
            <td>{l.credited ? <span className="badge green"><CheckCircle2/>已计入</span> : <span className="muted">—</span>}</td>
            <td className="action-cell"><a className="button small" href={'/history/lap/' + l.id}>单圈遥测</a></td>
          </tr>)}</tbody>
        </table></div>}
    </section>

    <section className="card timeline">
      <h2>会话事件时间线</h2>
      {events.length === 0 ? <span className="muted">无记录事件</span>
        : events.map((e, i) => <div key={i}><time>{stamp(e.utcMs)}</time> LAP {pad(e.lap)} <b>{reason[e.kind] ?? e.kind}</b>
          {e.detail && <span className="muted">{e.detail}</span>}</div>)}
    </section>
  </main>
}

export function LapDetail({ id }: { id: string }) {
  const detail = useData<LapResponse>('laps/' + encodeURIComponent(id))
  const trace = useData<Trace>('laps/' + encodeURIComponent(id) + '/trace')
  const [imperial, setImperial] = useState(false)
  const [channels, setChannels] = useState<('throttle' | 'brake' | 'speed' | 'steer')[]>(['throttle', 'brake', 'speed', 'steer'])
  const [refId, setRefId] = useState<string>('')
  const [hover, setHover] = useState<HoverTelemetry | undefined>()
  const refTrace = useData<Trace>(refId ? 'laps/' + encodeURIComponent(refId) + '/trace' : '')
  const chartTile = useMemo(() => ({
    ...tile('curve', 0, 0, 24, 6), unit: imperial ? 'imperial' as const : 'metric' as const, fields: channels
  }), [imperial, channels])

  if (detail.error) return <main className="page">
    <a className="back-link" href="/history"><ArrowLeft/>返回历史记录</a>
    <div className="card empty-box red">无法读取单圈：{detail.error}</div>
  </main>
  if (!detail.data) return <main className="page"><div className="empty-box muted">正在加载单圈遥测…</div></main>

  const { lap, run, peers = [] } = detail.data
  const toggle = (k: 'throttle' | 'brake' | 'speed' | 'steer') => setChannels(prev =>
    prev.includes(k) ? (prev.length > 1 ? prev.filter(x => x !== k) : prev) : [...prev, k])
  const peakSpeed = trace.data?.points.reduce((m, p) => present(p[1]) && p[1] > m ? p[1] : m, -1) ?? -1
  const selectedPeer = peers.find(p => p.id === refId)

  const handleSingleHover = (row: TraceRow | undefined) => {
    if (!row) { setHover(undefined); return }
    setHover({
      progress: present(row[5]) ? row[5] : null,
      timeSec: row[0],
      speed: present(row[1]) ? row[1] : null,
      throttle: present(row[2]) ? row[2] : null,
      brake: present(row[3]) ? row[3] : null,
      steer: present(row[4]) ? row[4] : null,
      x: present(row[6]) ? row[6] : null,
      z: present(row[7]) ? row[7] : null
    })
  }

  return <main className="page">
    <div className="breadcrumbs">
      <a className="back-link" href="/history"><ArrowLeft/>历史记录</a>
      {run && <a className="back-link" href={'/history/session/' + run.id}>返回会话</a>}
    </div>
    <div className="page-heading">
      <div>
        <p>LAP TELEMETRY · {run ? game(run.info) : na}</p>
        <h1>LAP {pad(lap.number)} · {time(lap.timeMs)} <span className={verdictClass[lap.verdict]}>{verdict[lap.verdict]}</span></h1>
        <span className="subline">{run ? `${track(run.info)} · ${run.info.car ?? na}` : na} · {reason[lap.reason] ?? lap.reason}</span>
      </div>
      <div className="controls">
        {peers.length > 0 && <select className="peer-select" aria-label="对比参考圈" value={refId}
          onChange={e => { setRefId(e.target.value); setHover(undefined) }}>
          <option value="">单圈视图（不对比）</option>
          {peers.map(p => <option key={p.id} value={p.id}>
            {p.isBest ? '★ PB ' : p.sameSession ? '本场 ' : ''}{time(p.timeMs)} · LAP {pad(p.number)} ({verdict[p.verdict]})
          </option>)}
        </select>}
        {(['throttle', 'brake', 'speed', 'steer'] as const).map(k =>
          <button key={k} aria-pressed={channels.includes(k)} onClick={() => toggle(k)}>
            {{ throttle: '油门', brake: '刹车', speed: '速度', steer: '转向' }[k]}</button>)}
        <button onClick={() => setImperial(v => !v)}><RotateCcw/>{imperial ? 'MPH' : 'KM/H'}</button>
      </div>
    </div>

    <div className="summary-strip">
      <div className="stat-box"><span>单圈时间</span><b>{time(lap.timeMs)}</b></div>
      <div className="stat-box"><span>{selectedPeer ? 'Δ vs 参考圈' : 'Δ vs 最佳'}</span>
        <b className={tone(selectedPeer && lap.timeMs != null ? lap.timeMs - selectedPeer.timeMs : lap.deltaMs)}>
          {delta(selectedPeer && lap.timeMs != null ? lap.timeMs - selectedPeer.timeMs : lap.deltaMs)}</b></div>
      <div className="stat-box"><span>S1 / S2 / S3</span><b className="splits">{lap.sectors.map(split).join(' · ')}</b></div>
      <div className="stat-box"><span>最高速度</span><b>{peakSpeed >= 0 ? num(peakSpeed * (imperial ? .621371 : 1), 1, imperial ? ' mph' : ' km/h') : na}</b></div>
      <div className="stat-box"><span>正式挑战</span><b>{lap.credited ? '已计入' : '未计入'}</b></div>
      <div className="stat-box"><span>帧范围</span><b>{lap.fromFrame} – {lap.toFrame}</b></div>
    </div>

    <div className="lap-grid">
      <section className="card trace-card">
        <div className="card-top">
          <h2><Timer/>{selectedPeer ? `双圈距离对比（vs ${time(selectedPeer.timeMs)} · LAP ${pad(selectedPeer.number)}）` : '单圈遥测曲线'}</h2>
          <span className="muted">{trace.data ? `${trace.data.points.length} 点 · 总帧 ${trace.data.frames}` : '加载中…'}</span>
        </div>
        {refId
          ? (!trace.data || !refTrace.data
              ? <div className="empty-box muted">正在加载参考圈遥测数据…</div>
              : <LapComparePlot target={trace.data.points} reference={refTrace.data.points}
                  channels={channels} imperial={imperial} onHover={setHover}/>)
          : <div className="trace-plot tall"><Curve t={chartTile} history={trace.data?.points ?? []} onHover={handleSingleHover}/></div>}
      </section>
      <section className="card heatmap-card">
        <LapHeatmapPath points={trace.data?.points ?? []} hover={hover} imperial={imperial}/>
      </section>
    </div>
  </main>
}
