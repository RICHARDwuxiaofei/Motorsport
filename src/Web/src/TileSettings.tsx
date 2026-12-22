import { Check, ChevronDown, Plus, Trash2 } from 'lucide-react'
import { channels, labels, kinds, spec } from './layouts'
import type { Kind, Tile } from './layouts'

export function TileSettings({ t, overlay, locked, only, update, add, remove }: {
  t: Tile; overlay: boolean; locked: boolean; only: boolean
  update: (value: Partial<Tile>) => void; add: (kind: Kind) => void; remove: () => void
}) {
  const { title, caption, icon: Icon } = spec(t.kind)
  const range = (k: 'scale' | 'opacity' | 'rotation' | 'zoom' | 'seconds', label: string,
    min: number, max: number, step: number, unit = '%') =>
    <label className="range"><span>{label}</span>
      <input type="range" min={min} max={max} step={step} value={t[k]} onChange={e => update({ [k]: Number(e.target.value) })}/>
      <b>{Math.round(t[k] * (unit === '%' ? 100 : 1))}{unit}</b>
    </label>
  const fields = channels(t.kind,overlay)
  return <aside className="inspector">
    <fieldset disabled={locked}>
      <div className="inspect-name"><Icon/><strong>{title}</strong><span>{caption}</span>
        <button title="移除组件" aria-label="移除组件" className="icon-btn" onClick={remove} disabled={only}><Trash2/></button>
      </div>
      <div className="dimensions">{(['x','y','w','h'] as const).map(k =>
        <span key={k}>{k.toUpperCase()} <b>{t[k]}</b></span>)}</div>
      <h3>显示样式</h3>
      {range('scale','字号',.6,2,.05)}
      {range('opacity','背景',0,1,.05)}
      {t.kind === 'map' && <>{range('zoom','缩放',.5,4,.05)}{range('rotation','旋转',-180,180,1,'°')}</>}
      {t.kind === 'curve' && range('seconds','范围',5,120,1,'s')}
      {['speed','map','stats','tyres','curve','fuel'].includes(t.kind) &&
        <label className="setting-line"><span>单位</span>
          <select value={t.unit} onChange={e => update({ unit: e.target.value as Tile['unit'] })}>
            <option value="metric">公制{t.kind === 'tyres' ? ' · psi' : ''}</option>
            <option value="imperial">英制{t.kind === 'tyres' ? ' · °F' : ''}</option>
            {t.kind === 'tyres' && <><option value="bar">公制 · bar</option><option value="kpa">公制 · kPa</option></>}
          </select></label>}
      <label className="setting-line"><span>主文字颜色</span>
        <b>{t.color.toUpperCase()}</b><input aria-label="主文字颜色" type="color" value={t.color} onChange={e => update({ color: e.target.value })}/></label>
      <label className="setting-line"><span>显示标题</span>
        <input type="checkbox" checked={t.title} onChange={e => update({title:e.target.checked})}/></label>
      {fields.length > 1 && <>
        <h3>显示字段</h3><div className="fields">{fields.map(f => {
          const on = t.fields.includes(f)
          return <button key={f} aria-pressed={on} disabled={on && t.fields.length === 1} onClick={() =>
            update({ fields: on ? t.fields.filter(x => x !== f) : [...t.fields,f] })}>{on && <Check/>}{labels[f]}</button>
        })}</div>
      </>}
      <details className="library" open>
        <summary>组件库 <ChevronDown/></summary>
        <div>{kinds(overlay).map(k => {
          const { title, icon: Glyph } = spec(k)
          return <button key={k} aria-label={'添加' + title} onClick={() => add(k)}><Glyph/>{title}<Plus/></button>
        })}</div>
        <p>拖动面板调整位置，拖动角标改变尺寸。没有空位时会拆分选中的面板。</p>
      </details>
    </fieldset>
  </aside>
}
