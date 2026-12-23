import { memo, useState } from 'react'
import { CheckCircle2, PauseCircle, PlayCircle, PlusCircle, ShieldAlert, SlidersHorizontal, Trophy } from 'lucide-react'
import { Bar } from './Driving'
import { clamp, delta, displayMode, entryLabels, na, num, pad, split, stamp, time, tone } from './format'
import { api, diag, link, stats, useData } from './stream'
import type { Challenge as ChallengeState, Lap } from './types'

type ChallengeResponse = { state: ChallengeState; laps: Lap[] }
type ChallengeAction = 'create' | 'start' | 'pause' | 'rule-completed' | 'rule-valid'

const rules = [
  ['目标游戏与数据源', 'Assetto Corsa EVO 直接共享内存（不接受 SimHub 独立桥接、回放或 DEMO）'],
  ['目标赛道与布局', 'Nürburgring GP 大奖赛布局（5000–5300 m，严格排除北环与自由驾驶）'],
  ['目标车辆组别', 'GT3 认证赛车白名单（排除 GT3 公路版及单一品牌杯赛车型）'],
  ['严格有效圈口径', '仅计入游戏明确判定有效、完整起终点过线、非进站、无数据间断或瞬移的单圈'],
  ['训练完整圈口径', '包含有效圈和游戏判无效的完整飞驰圈。游戏未说明违规原因，不能据此断定是轻微压线。'],
  ['模式隔离与留档', '每次启动默认普通练习。开启后仅统计符合条件的新场次，既有成绩保留。']
] as const

export function Challenge() {
  const l = link.use()
  const d = diag.use()
  const [rev, setRev] = useState(0)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState<{ text: string; tone?: string }>({ text: '' })
  const snapshot = stats.use()
  const c = snapshot?.data?.challenge
  // Refresh on new results or settings changes, without downloading the ledger at 1 Hz.
  const revision = [rev, c?.created, c?.armed, c?.rule, c?.count, c?.completedCount].join('/')
  const res = useData<ChallengeResponse>('challenge', revision)

  const state = res.data?.state
  const laps = res.data?.laps ?? []
  const practice = l.mode === 'Practice'
  const idle = l.phase === 'Waiting' || l.phase === 'Disconnected'
  const blocked = !state || !l.connected || !practice || !idle || !d?.ready || !!d?.error || busy
  const entry = l.recording && (l.phase === 'Live' || l.phase === 'Paused') && !d?.error
    ? snapshot?.entry ?? 'NoSignal' : 'NoSignal'
  const detail = entry === 'WrongCar' ? '当前车型未列入 GT3 赛车白名单'
    : entry === 'WrongLayout' ? '请确认纽博格林 GP 布局和赛道长度'
    : entry === 'WrongSource' ? '请使用 Assetto Corsa EVO 直接共享内存'
    : entry === 'Practice' ? '请先退出赛道并开启正式挑战，再开始新场次'
    : entry === 'Active' ? '当前场次符合资格，过线后以游戏判定为准'
    : '正在等待有效数据和录制确认'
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
          : action === 'rule-completed' ? '已切换到训练完整圈，正式进度与正式最佳保持不变。'
          : '已切换到严格有效圈，仅显示游戏确认有效的成绩。',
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
    {practice && !l.connected && <div className="banner amber" role="status"><ShieldAlert/>后台连接中断，当前显示上次确认的进度。</div>}
    {practice && l.connected && !idle && <div role="status" className={'banner ' + (entry === 'Active' ? 'green' : 'amber')}>
      {entry === 'Active' ? <CheckCircle2/> : <ShieldAlert/>}
      <span><strong>{entryLabels[entry]}</strong> · {detail}。{entry !== 'Active' && entry !== 'NoSignal' && '本场不计入正式挑战。'}退出赛道后可调整设置。</span>
    </div>}
    {practice && l.connected && idle && state?.armed && <div className="banner" role="status">
      <Trophy/>挑战待命。进入赛道后，确认顶部显示「正式计圈中」再开始计时圈。
    </div>}
    {msg.text && idle && <div className={'banner ' + (msg.tone ?? '')} role="status">{msg.text}</div>}

    <section className="card challenge-hero">
      <div className="hero-row">
        <div>
          <span className="muted">正式挑战 · 累计有效圈</span>
          <div className="hero-count">
            <b>{num(state?.count)}</b><span> / {state?.target ?? 1000}</span>
            <em>{num(pctDone, 1, '%')}</em>
          </div>
        </div>
        <div className="hero-badges">
          <span className="badge">{completedRule ? '仪表盘与直播 · 训练完整圈' : '仪表盘与直播 · 严格有效圈'}</span>
          <span className={state?.armed && entry === 'Active' && l.connected ? 'badge green' : 'badge muted'}>
            {state?.armed ? l.connected ? idle ? '挑战待命' : entryLabels[entry] : '已断开'
              : state?.created ? '普通练习' : '尚未创建正式挑战'}
          </span>
        </div>
      </div>
      <Bar value={state ? clamp(state.count / state.target) : 0} color="#ee4751"/>
      <div className="summary-strip compact">
        <div className="stat-box"><span>正式剩余</span><b>{state ? Math.max(0, state.target - state.count) : na} 圈</b></div>
        <div className="stat-box"><span>正式最佳</span><b className="green">{time(state?.bestMs)}</b></div>
        <div className="stat-box"><span>训练完整圈</span><b>{num(state?.completedCount)} 圈</b></div>
        <div className="stat-box"><span>完整圈最佳（含无效）</span><b className="purple">{time(state?.completedBestMs)}</b></div>
      </div>
    </section>

    <section className="card rule-card">
      <div className="card-top">
        <h2><SlidersHorizontal/>仪表盘、直播与下方列表</h2>
        <div className="controls">
          <button aria-pressed={completedRule} disabled={blocked || !state?.created}
            onClick={() => act('rule-completed')}>训练完整圈（含无效）</button>
          <button aria-pressed={!completedRule} disabled={blocked || !state?.created}
            onClick={() => act('rule-valid')}>严格有效圈（仅游戏有效）</button>
        </div>
      </div>
      <p className="explain">
        选择显示口径不会改变正式挑战的进度、最佳圈速或历史判定。进出维修区、途中接入、AI 驾驶、数据中断、瞬移和判定待确认的圈均排除。
      </p>
    </section>

    <section className="card info-card">
      <h2><Trophy/>正式计圈规则</h2>
      <dl>{rules.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
    </section>

    <ChallengeTable laps={laps} training={completedRule} error={res.error} retry={res.reload}/>
  </main>
}

const ChallengeTable = memo(function ChallengeTable({ laps, training, error, retry }: {
  laps: Lap[]; training: boolean; error?: string; retry: () => void
}) {
  return <section className="card table-card">
      <h2><CheckCircle2/>{training ? '训练完整圈' : '已计入正式挑战的单圈'}（{laps.length}）</h2>
      {error ? <div className="empty-box red">加载失败，{error} <button onClick={retry}>重试</button></div>
        : laps.length === 0 ? <div className="empty-box muted">该口径下暂无单圈。普通练习不会显示在此处。</div>
        : <div className="table-wrap"><table className="data-table">
          <thead><tr>
            <th>#</th><th>完成时间</th><th>会话圈号</th><th>判定</th><th>圈速</th><th>Δ vs 当时 PB</th>
            <th>S1</th><th>S2</th><th>S3</th><th/>
          </tr></thead>
          <tbody>{laps.map((lap, idx) => <tr key={lap.id}>
            <td><b>#{laps.length - idx}</b></td>
            <td><time>{stamp(lap.endMs)}</time></td>
            <td>LAP {pad(lap.number)}</td>
            <td><span className={lap.verdict === 'Valid' ? 'badge green' : 'badge amber'}>
              {lap.verdict === 'Valid' ? '严格有效' : '完整 · 游戏无效'}</span></td>
            <td><b className={lap.verdict === 'Valid' ? 'green' : ''}>{time(lap.timeMs)}</b></td>
            <td><b className={tone(lap.deltaMs)}>{delta(lap.deltaMs)}</b></td>
            <td><b>{split(lap.sectors[0])}</b></td>
            <td><b>{split(lap.sectors[1])}</b></td>
            <td><b>{split(lap.sectors[2])}</b></td>
            <td className="action-cell"><a className="button small" href={'/history/lap/' + lap.id}>单圈遥测</a></td>
          </tr>)}</tbody>
        </table></div>}
    </section>
})
