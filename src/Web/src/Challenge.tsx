import { useState } from 'react'
import { CheckCircle2, PauseCircle, PlayCircle, PlusCircle, ShieldAlert, SlidersHorizontal, Trophy } from 'lucide-react'
import { Bar } from './Driving'
import { clamp, delta, displayMode, na, num, pad, split, stamp, time, tone } from './format'
import { api, diag, link, useData } from './stream'
import type { Challenge as ChallengeState, Lap } from './types'

type ChallengeResponse = { state: ChallengeState; laps: Lap[] }
type ChallengeAction = 'create' | 'start' | 'pause' | 'rule-completed' | 'rule-valid'

const rules = [
  ['目标游戏与数据源', 'Assetto Corsa EVO 直接共享内存（不接受 SimHub 独立桥接、回放或 DEMO）'],
  ['目标赛道与布局', 'Nürburgring GP 大奖赛布局（5000–5300 m，严格排除北环与自由驾驶）'],
  ['目标车辆组别', 'GT3 认证赛车白名单（排除 GT3 公路版及单一品牌杯赛车型）'],
  ['严格有效圈口径', '仅计入游戏明确判定有效、完整起终点过线、非进站、无数据间断或瞬移的单圈'],
  ['完整完成圈口径', '额外计入轻微压白线判无效的完整飞驰圈，仍排除出入维修区、中途接入、未完成、AI、间断与瞬移'],
  ['模式隔离与留档', '日常试车默认处于普通练习模式；所有圈的原始有效/无效判定永久保留，口径随时无损切换']
] as const

export function Challenge() {
  const l = link.use()
  const d = diag.use()
  const [rev, setRev] = useState(0)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState<{ text: string; tone?: string }>({ text: '' })
  const res = useData<ChallengeResponse>('challenge', rev)

  const state = res.data?.state
  const laps = res.data?.laps ?? []
  const practice = l.mode === 'Practice'
  const idle = l.phase === 'Waiting' || l.phase === 'Disconnected'
  const blocked = !l.connected || !practice || !idle || !d?.ready || !!d?.error || busy
  const completedRule = state?.rule === 'Completed'

  async function act(action: ChallengeAction) {
    setBusy(true)
    setMsg({ text: '' })
    try {
      await api<ChallengeState>('challenge/' + action, 'POST')
      setRev(v => v + 1)
      setMsg({
        text: action === 'create' ? '正式挑战已创建。准备就绪后点击“开启正式挑战模式”，也可按需切换计圈口径。'
          : action === 'start' ? '正式挑战模式已开启。下一场符合条件的 EVO 练习将计入进度。'
          : action === 'pause' ? '已切回普通练习模式。既有挑战进度已永久保存。'
          : action === 'rule-completed' ? '已切换为“完整完成圈”口径：含轻微压白线的完整飞驰圈也会计入挑战，原始判定不变。'
          : '已切换为“严格有效圈”口径：仅游戏确认有效的单圈计入挑战进度。',
        tone: 'green'
      })
    } catch (e) { setMsg({ text: e instanceof Error ? e.message : '操作失败', tone: 'red' }) }
    finally { setBusy(false) }
  }

  const pctDone = state ? (state.count / state.target) * 100 : 0
  return <main className="page">
    <div className="page-heading">
      <div><p>OFFICIAL CHALLENGE · 1000 LAPS</p><h1>纽博格林 GP GT3 千圈挑战</h1></div>
      <div className="controls">
        {!state?.created && <button className="main" disabled={blocked} onClick={() => act('create')}>
          <PlusCircle/>创建正式挑战</button>}
        {state?.created && !state.armed && <button className="main" disabled={blocked} onClick={() => act('start')}>
          <PlayCircle/>开启正式挑战模式</button>}
        {state?.armed && <button disabled={blocked} onClick={() => act('pause')}>
          <PauseCircle/>切回普通练习</button>}
      </div>
    </div>

    {!practice && l.mode && <div className="banner amber">
      <ShieldAlert/>当前处于 {displayMode(l.mode)} 隔离模式，测试数据绝不会污染正式挑战进度，控制按钮已锁定。
    </div>}
    {practice && !idle && <div className="banner amber">
      <ShieldAlert/>当前存在进行中的赛道会话，请先退出赛道后再切换挑战武装状态或计圈口径。
    </div>}
    {msg.text && <div className={'banner ' + (msg.tone ?? '')} role="status">{msg.text}</div>}

    <section className="card challenge-hero">
      <div className="hero-row">
        <div>
          <span className="muted">{completedRule ? '累计完整完成圈（当前主口径）' : '累计严格有效圈（当前主口径）'}</span>
          <div className="hero-count">
            <b>{num(state?.count)}</b><span> / {state?.target ?? 1000}</span>
            <em>{num(pctDone, 1, '%')}</em>
          </div>
        </div>
        <div className="hero-badges">
          <span className="badge">{completedRule ? '完整完成圈口径' : '严格有效圈口径'}</span>
          <span className={state?.armed ? 'badge green' : state?.created ? 'badge amber' : 'badge muted'}>
            {state?.armed ? '挑战模式已开启' : state?.created ? '已创建 · 普通练习待机' : '尚未创建正式挑战'}
          </span>
        </div>
      </div>
      <Bar value={state ? clamp(state.count / state.target) : 0} color="#ee4751"/>
      <div className="summary-strip compact">
        <div className="stat-box"><span>完整完成圈</span><b>{num(state?.completedCount)} 圈</b></div>
        <div className="stat-box"><span>其中严格有效圈</span><b className="green">{num(state?.validCount)} 圈</b></div>
        <div className="stat-box"><span>剩余目标</span><b>{state ? Math.max(0, state.target - state.count) : na} 圈</b></div>
        <div className="stat-box"><span>挑战最佳圈速</span><b className="purple">{time(state?.bestMs)}</b></div>
      </div>
    </section>

    <section className="card rule-card">
      <div className="card-top">
        <h2><SlidersHorizontal/>计圈口径切换</h2>
        <div className="controls">
          <button aria-pressed={completedRule} disabled={blocked || !state?.created}
            onClick={() => act('rule-completed')}>完整完成圈（含压白线）</button>
          <button aria-pressed={!completedRule} disabled={blocked || !state?.created}
            onClick={() => act('rule-valid')}>严格有效圈（仅游戏有效）</button>
        </div>
      </div>
      <p className="explain">
        无论使用哪种口径，L0 原始遥测、Parquet 与数据库均原样保留每圈的游戏有效/无效判定，并在上方同时展示「完整完成圈」与「其中严格有效圈」。
        随时可在场次间无损切换，不会修改历史记录；出入维修区、中途接入、未完成、AI 驾驶、数据间断与瞬移在两种口径下均不计入。
      </p>
    </section>

    <section className="card info-card">
      <h2><Trophy/>正式计圈规则</h2>
      <dl>{rules.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
    </section>

    <section className="card table-card">
      <h2><CheckCircle2/>已计入挑战的单圈（{laps.length}）</h2>
      {res.error ? <div className="empty-box red">加载失败：{res.error}</div>
        : laps.length === 0 ? <div className="empty-box muted">暂无已计入正式挑战的单圈。普通测试会话不会显示在此处。</div>
        : <div className="table-wrap"><table className="data-table">
          <thead><tr>
            <th>#</th><th>完成时间</th><th>会话圈号</th><th>判定</th><th>圈速</th><th>Δ vs 最佳</th>
            <th>S1</th><th>S2</th><th>S3</th><th/>
          </tr></thead>
          <tbody>{laps.map((lap, idx) => <tr key={lap.id}>
            <td><b>#{laps.length - idx}</b></td>
            <td><time>{stamp(lap.endMs)}</time></td>
            <td>LAP {pad(lap.number)}</td>
            <td><span className={lap.verdict === 'Valid' ? 'badge green' : 'badge amber'}>
              {lap.verdict === 'Valid' ? '严格有效' : '压线完成'}</span></td>
            <td><b className={lap.verdict === 'Valid' ? 'green' : ''}>{time(lap.timeMs)}</b></td>
            <td><b className={tone(lap.deltaMs)}>{delta(lap.deltaMs)}</b></td>
            <td><b>{split(lap.sectors[0])}</b></td>
            <td><b>{split(lap.sectors[1])}</b></td>
            <td><b>{split(lap.sectors[2])}</b></td>
            <td className="action-cell"><a className="button small" href={'/history/lap/' + lap.id}>单圈遥测</a></td>
          </tr>)}</tbody>
        </table></div>}
    </section>
  </main>
}
