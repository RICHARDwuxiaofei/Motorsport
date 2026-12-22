import { AlertTriangle, HardDrive, Radio, WifiOff } from 'lucide-react'
import { displayMode, na, num, phaseName, present, reason } from './format'
import { defaults, selected, validBook } from './layouts'
import type { Book, Tile } from './layouts'
import { changes, diag, drive, link, stats, useData, viewer } from './stream'
import { Widget } from './Widgets'

const standard = defaults(viewer)
const original = selected(standard)
function Grid({ items }: { items: Tile[] }) {
  return <div className="board">
    {items.map(t => <div key={t.id} className="cell"
      style={{ gridColumn: `${t.x+1} / span ${t.w}`, gridRow: `${t.y+1} / span ${t.h}` }}>
      <Widget t={t} broadcast={viewer}/>
    </div>)}
  </div>
}

export function Footer() {
  const dl = diag.use(), d = dl?.data, h = d?.hardware
  const l = link.use(), st = stats.use()
  return <footer className="strip">
    <span className={l.recording ? 'green' : ''}><Radio/> {l.recording ? 'RECORDING' : 'STANDBY'}</span>
    <i/><span>{l.source ?? '等待数据源'}</span>
    <span>有效采样 <b>{num(d?.uniqueHz,1,' Hz')}</b></span>
    <span>数据年龄 <b>{num(d?.ageMs,0,' ms')}</b></span>
    <span>队列 <b>{num(d?.queueDepth)} / {num(d?.capacity)}</b></span>
    <span>丢弃 <b className={d?.dropped ? 'red' : ''}>{num(d?.dropped)}</b></span>
    <div className="grow"/>
    <span data-private>CPU <b>{num(h?.cpu,0,'%')}</b></span>
    <span data-private>GPU <b>{num(h?.gpu,0,'%')}</b></span>
    <span data-private>RAM <b>{num(h?.memoryGiB,1,' GiB')}</b></span>
    <i data-private/><span data-private title="数据盘可用空间"><HardDrive/>
      {present(d?.freeBytes) ? num(d.freeBytes / 2**30,1,' GiB 可用') : na}</span>
    <span className={dl?.error ? 'red' : ''}>{dl?.error ? reason[dl.error] || dl.error : st?.buffered != null ? st.buffered + ' 帧待写' : ''}</span>
  </footer>
}

export function SignalNotice() {
  const l = link.use()
  const d = diag.use()
  const frozen = !!drive.use()?.data
  const error = !viewer && d?.error
  const notice = !l.connected
    ? (frozen ? '后台连接中断，画面已冻结 · 正在重连' : '后台连接中断，正在重连')
    : error ? reason[error] ?? error
    : l.phase === 'Waiting'
      ? (frozen ? '等待游戏重新接入 · 画面已冻结' : l.mode === 'Demo' ? '正在准备演示数据' : '等待游戏启动或进入赛道')
      : l.phase === 'Disconnected' || l.phase === 'Stale'
        ? (frozen ? `${phaseName[l.phase]} · 画面已冻结` : phaseName[l.phase])
        : l.phase !== 'Live' ? phaseName[l.phase] : null
  return notice && <div className={'notice ' + (l.phase === 'Waiting' || l.phase === 'Paused' ? '' : 'warn')} role="status">
    {!l.connected ? <WifiOff/> : <AlertTriangle/>}{notice}</div>
}
export function Dashboard() {
  const version = changes.use()
  const layout = useData<Book | { items: Tile[] } | null>(viewer ? 'viewer/layout' : 'layouts/driver',version)
  const b = layout.data
  const l = link.use()
  let items = original.items
  if (b && 'items' in b && viewer) items = b.items
  if (b && !viewer && validBook(b,false)) items = selected(b).items
  return <main className={viewer ? 'viewer' : 'dashboard'}>
    <Grid items={items}/>
    <SignalNotice/>
    {viewer && l.mode && l.mode !== 'Practice' && <div className="demo-bug">{displayMode(l.mode)}</div>}
    {!viewer && layout.error && <div className="layout-error">布局暂不可用，已显示默认布局</div>}
    {!viewer && <Footer/>}
  </main>
}
