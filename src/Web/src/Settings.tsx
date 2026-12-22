import { useState } from 'react'
import {
  Activity, ArrowUpRight, Check, Copy, FileText, Lock, MonitorPlay,
  PanelsTopLeft, Radio, Settings as SettingsIcon, ShieldCheck
} from 'lucide-react'
import { InfoCard } from './Debug'
import { displayMode, na, yes } from './format'
import { useData } from './stream'
import type { Config } from './types'

export function Settings() {
  const cfg = useData<Config>('settings')
  const [copied, setCopied] = useState('')
  const c = cfg.data
  const overlayUrl = `http://127.0.0.1:${c?.port ?? 5279}/overlay`
  const customCss = 'html, body, #root { background: transparent !important; margin: 0; overflow: hidden; }'

  async function copy(key: string, text: string) {
    try {
      await navigator.clipboard.writeText(text)
      setCopied(key)
      setTimeout(() => setCopied(prev => prev === key ? '' : prev), 2000)
    } catch { /* clipboard unavailable */ }
  }

  return <main className="page">
    <div className="page-heading">
      <div><p>CONFIGURATION & BROADCAST</p><h1>系统设置与直播指南</h1></div>
      <div className="controls">
        <a className="button" href="/editor"><PanelsTopLeft/>驾驶布局编辑</a>
        <a className="button" href="/overlay/editor"><MonitorPlay/>直播布局编辑</a>
        <a className="button" href="/overlay" target="_blank" rel="noreferrer">打开直播画面 <ArrowUpRight/></a>
      </div>
    </div>

    <div className="card-grid two-col">
      <InfoCard title="当前运行参数 · RUNTIME" icon={SettingsIcon} rows={[
        ['软件版本', c?.version ?? na],
        ['运行模式', c ? displayMode(c.mode) : na],
        ['本地管理监听', c ? `127.0.0.1:${c.port}` : na],
        ['采样频率上限', c ? `${c.sampleHz} Hz` : na],
        ['SimHub 辅助桥接', yes(c?.simHub)],
        ['DiRT UDP 游戏', c?.dirtGame ?? '未启用'],
        ['DiRT UDP 端口', c?.dirtGame ? String(c.dirtPort) : na],
        ['局域网观众口', c ? (c.lanEnabled ? `已启用 · 端口 ${c.viewerPort}` : '默认关闭') : na]
      ]}>
        <p className="explain">
          运行参数通过本地私有配置文件 <code>config/config.json</code> 或环境变量（见 <code>.env.example</code>）配置，修改后重启服务生效。私有配置默认被 Git 忽略，不会暴露给局域网观众口。
        </p>
      </InfoCard>

      <section className="card info-card">
        <h2><MonitorPlay/>OBS / 哔哩哔哩直播姬 透明浏览器源</h2>
        <div className="copy-box">
          <code>{overlayUrl}</code>
          <button onClick={() => copy('url', overlayUrl)}>{copied === 'url' ? <><Check/>已复制</> : <><Copy/>复制地址</>}</button>
        </div>
        <div className="copy-box">
          <code>{customCss}</code>
          <button onClick={() => copy('css', customCss)}>{copied === 'css' ? <><Check/>已复制</> : <><Copy/>复制透明 CSS</>}</button>
        </div>
        <dl>
          <div><dt>OBS Studio</dt><dd>来源 → 浏览器 → 填上方地址，1920 × 1080，60 fps</dd></div>
          <div><dt>哔哩哔哩直播姬</dt><dd>添加素材 → 网页/浏览器，填上方地址并勾选透明背景</dd></div>
          <div><dt>透明兜底</dt><dd>原生 rgba(0,0,0,0)；若旧版内核发黑/发白，粘贴上方 CSS</dd></div>
          <div><dt>实时同步</dt><dd>在直播布局编辑器保存后自动刷新，无需重开直播源</dd></div>
          <div><dt>隔离策略</dt><dd>不输出曲线、硬件占用、路径或诊断</dd></div>
        </dl>
        <p className="explain">
          直接打开浏览器标签页看 <code>/overlay</code> 时浏览器自身底色会显白或显黑，这是正常的；放入 OBS 或直播姬的“浏览器源”并置于游戏画面上方时，中间区域会自动完全透明。双机局域网直播请在 <code>config/config.json</code> 开启 <code>lan.enabled</code> 并指定独立端口 5280。
        </p>
      </section>

      <section className="card info-card">
        <h2><ShieldCheck/>安全与数据隔离 · PRIVACY</h2>
        <dl>
          <div><dt>L0 / L1 / L2 数据目录</dt><dd>practice / demo / replay 完全隔离</dd></div>
          <div><dt>公网遥测上传</dt><dd>关闭（纯本地运行）</dd></div>
          <div><dt>LAN 观众口白名单</dt><dd>仅放行 /overlay 与只读 /ws/overlay</dd></div>
          <div><dt>管理接口保护</dt><dd>仅限 127.0.0.1 + 同源校验</dd></div>
        </dl>
        <p className="explain">
          原始 L0 分块可能包含游戏内的车手标识或会话元数据，仅供本机私用。导出或分享前请勿上传原始 <code>.nagi</code> 文件或私有配置。
        </p>
      </section>

      <section className="card info-card">
        <h2><Radio/>工作区工具与许可 · TOOLS</h2>
        <div className="quick-links">
          <a className="button" href="/dashboard">驾驶员仪表盘</a>
          <a className="button" href="/challenge">千圈挑战管理</a>
          <a className="button" href="/history">训练历史记录</a>
          <a className="button" href="/debug"><Activity/>采集诊断</a>
          <a className="button" href="/notices" target="_blank" rel="noreferrer"><FileText/>第三方开源声明 <ArrowUpRight/></a>
        </div>
        <p className="explain">
          <Lock className="inline-icon"/> 本机启动可使用仓库根目录的 <code>Start-NagiMotorsport.ps1</code> 与 <code>Stop-NagiMotorsport.ps1</code>，可选 SimHub 桥接使用 <code>Install-SimHubBridge.ps1</code>。
        </p>
      </section>
    </div>
  </main>
}
