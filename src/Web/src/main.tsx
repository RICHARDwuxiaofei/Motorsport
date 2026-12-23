import { lazy, Suspense, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import {
  Activity, CarFront, Flag, History as HistoryIcon, LayoutDashboard, Maximize,
  Minimize, MonitorPlay, PanelsTopLeft, Settings as SettingsIcon, Trophy
} from 'lucide-react'
import '@fontsource-variable/jetbrains-mono'
import '@fontsource/barlow-condensed/latin-600.css'
import '@fontsource/barlow-condensed/latin-700-italic.css'
import { Brand } from './Brand'
import { Challenge } from './Challenge'
import { Dashboard } from './Dashboard'
import { Debug } from './Debug'
import { History, LapDetail, SessionDetail } from './History'
import { Settings } from './Settings'
import { connect, link, session, stats, viewer } from './stream'
import { displayMode, entryLabels, game, phaseName, track } from './format'
import './base.css'
import './board.css'
import './pages.css'

const path = location.pathname.replace(/\/$/, '') || '/dashboard'
const Editor = lazy(() => import('./Editor'))
const sections = [
  ['/dashboard', '仪表盘', LayoutDashboard],
  ['/editor', '布局编辑', PanelsTopLeft],
  ['/history', '历史记录', HistoryIcon],
  ['/challenge', '千圈挑战', Trophy],
  ['/overlay', '直播输出', MonitorPlay],
  ['/settings', '系统设置', SettingsIcon],
  ['/debug', '采集诊断', Activity]
] as const

function Fullscreen() {
  const [full, setFull] = useState(!!document.fullscreenElement)
  const [hint, setHint] = useState(false)
  useEffect(() => {
    const sync = () => setFull(!!document.fullscreenElement)
    document.addEventListener('fullscreenchange',sync)
    return () => document.removeEventListener('fullscreenchange',sync)
  }, [])
  const text = full ? '退出全屏' : '全屏模式'
  return <button className="icon-btn" aria-label={text} title={text} onClick={async () => {
    try {
      if (full) await document.exitFullscreen()
      else await document.documentElement.requestFullscreen()
    } catch { setHint(true); setTimeout(() => setHint(false), 3000) }
  }}>{full ? <Minimize/> : <Maximize/>}{hint && <span className="hint">按 F11 进入全屏</span>}</button>
}

function Header() {
  const meta = session.use()
  const l = link.use()
  const status = stats.use()
  const state = !l.connected ? '重连中' : l.phase === 'Live' ? 'LIVE' : phaseName[l.phase]
  const armed = l.mode === 'Practice' && status?.data?.challenge.armed
  const entry = l.connected && (l.phase === 'Live' || l.phase === 'Paused') && l.recording
    ? status?.entry ?? 'NoSignal' : 'Waiting'
  const mode = armed ? entryLabels[entry] : l.mode && displayMode(l.mode)
  return <header className="top">
    <a href="/dashboard" title="驾驶仪表盘"><Brand/></a>
    <i className="divider"/>
    <div className="session-meta">
      <div><Flag/><strong>{meta ? track(meta) : '等待赛道'}</strong></div>
      <div><span>{meta ? game(meta) : 'Nagi Motorsport'}</span>
        {meta?.car && <><i/><CarFront/><span>{meta.car}</span></>}</div>
    </div>
    <div className="signals">
      {mode && <span className={l.mode !== 'Practice' || (armed && entry !== 'Active') ? 'tag yellow' : 'tag'}>{mode}</span>}
      <span className={l.phase === 'Live' && l.connected ? 'green' : 'muted'}><i className="dot"/>{state}</span>
      {l.recording && <span className="red"><i className="dot"/>REC</span>}
    </div>
    <i className="divider"/>
    <nav>{sections.map(([href, title, Icon]) => {
      const current = path === href ||
        (href === '/editor' && path === '/overlay/editor') ||
        (href === '/history' && path.startsWith('/history/'))
      return <a className={'icon-btn' + (current ? ' current' : '')} key={href}
        href={href} title={title} aria-label={title} target={href === '/overlay' ? '_blank' : undefined} rel="noreferrer">
        <Icon/><span className="tooltip">{title}</span></a>
    })}
      <i className="divider"/><Fullscreen/>
    </nav>
  </header>
}

function Page() {
  if (path === '/editor' || path === '/overlay/editor')
    return <Suspense fallback={<main className="page">加载布局工具…</main>}><Editor overlay={path === '/overlay/editor'}/></Suspense>
  if (path === '/history') return <History/>
  const sessionMatch = path.match(/^\/history\/session\/([^/]+)$/)
  if (sessionMatch) return <SessionDetail id={decodeURIComponent(sessionMatch[1])}/>
  const lapMatch = path.match(/^\/history\/lap\/([^/]+)$/)
  if (lapMatch) return <LapDetail id={decodeURIComponent(lapMatch[1])}/>
  if (path === '/challenge') return <Challenge/>
  if (path === '/settings') return <Settings/>
  if (path === '/debug') return <Debug/>
  return <Dashboard/>
}
function App() {
  if (viewer) return <Dashboard/>
  return <><Header/><Page/></>
}

const pageTitle = path === '/overlay/editor' ? '直播布局编辑'
  : path.startsWith('/history/session/') ? '会话详情'
  : path.startsWith('/history/lap/') ? '单圈遥测'
  : sections.find(([url]) => url === path)?.[1] ?? 'Nagi'
if (viewer) {
  document.documentElement.classList.add('transparent')
  document.body.classList.add('transparent')
}
document.title = pageTitle + ' · Nagi Motorsport'
connect()
createRoot(document.getElementById('root')!).render(<App/>)
