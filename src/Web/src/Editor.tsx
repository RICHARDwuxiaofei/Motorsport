import { useEffect, useRef, useState } from 'react'
import { ArrowUpRight, CopyPlus, Download, LockKeyhole, LockKeyholeOpen, Redo2, RotateCcw, Save, Trash2, Undo2, Upload } from 'lucide-react'
import { defaults, selected, validBook } from './layouts'
import type { Book, Kind, Preset, Tile } from './layouts'
import { api, useData } from './stream'
import { LayoutCanvas, insert } from './LayoutCanvas'
import { TileSettings } from './TileSettings'
import './editor.css'

type Snapshot = { book: Book; focus: string }
const json = JSON.stringify
export default function Editor({ overlay }: { overlay: boolean }) {
  const path = 'layouts/' + (overlay ? 'overlay' : 'driver')
  const result = useData<Book|null>(path)
  if (result.data === undefined) return <main className="page">
    {result.error ? <button onClick={result.reload}>加载失败，重试</button> : '正在读取布局…'}</main>
  return <Studio overlay={overlay} path={path} initial={result.data || defaults(overlay)}/>
}

function Studio({ overlay, path, initial }: { overlay: boolean; path: string; initial: Book }) {
  const [base, setBase] = useState(initial)
  const [draft, setDraft] = useState<Snapshot>({ book: initial, focus: selected(initial).items[0].id })
  const [epoch, remount] = useState(0)
  const [tip, setTip] = useState('')
  const [busy, setBusy] = useState(false)
  const past = useRef<Snapshot[]>([])
  const future = useRef<Snapshot[]>([])
  const upload = useRef<HTMLInputElement>(null)
  const { book,focus } = draft
  const preset = selected(book)
  const item = preset.items.find(t => t.id === focus) ?? preset.items[0]
  const dirty = json(book) !== json(base)
  useEffect(() => {
    if (!dirty) return
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = true }
    window.addEventListener('beforeunload',warn)
    return () => window.removeEventListener('beforeunload',warn)
  },[dirty])
  const change = (next: Book, focusId = item.id, structure = false) => {
    if (!validBook(next,overlay)) { setTip('布局超出画布或有重叠，已撤销'); remount(v => v+1); return }
    if (json(next) === json(book)) return
    past.current = [...past.current.slice(-39),draft]
    future.current = []
    setDraft({ book: next, focus: focusId })
    if (structure) remount(v => v+1)
    setTip('')
  }
  function undo(redo = false) {
    const previous = (redo ? future : past).current.pop()
    if (!previous) return
    const stack = redo ? past : future
    stack.current.push(draft)
    setDraft(previous)
    remount(v => v+1)
    setTip('')
  }
  const setPreset = (patch: Partial<Preset>, structure = false, id = item.id) => {
    change({ ...book, presets: book.presets.map(p => p === preset ? { ...p,...patch } : p) }, id, structure)
  }
  const update = (patch: Partial<Tile>) =>
    setPreset({ items: preset.items.map(t => t === item ? { ...t,...patch } : t) })
  function activate(next: Book) {
    change(next,selected(next).items[0].id,true)
  }
  const add = (kind: Kind) => {
    if (preset.items.length >= 32) { setTip('单套布局最多 32 个组件'); return }
    const next = insert(preset.items,kind,item.id,overlay)
    if (!next) { setTip('请先腾出至少 2 × 2 的位置'); return }
    setPreset({ items: next.items },true,next.id)
    if (next.split) setTip('已拆分面板，可撤销')
  }
  function remove() {
    if (preset.items.length <= 1) return
    const items = preset.items.filter(t => t !== item)
    setPreset({items},true,items[0].id)
  }
  function duplicate() {
    const name = window.prompt('新预设名称',preset.name + ' · 副本')?.trim()
    if (!name) return
    if (name.length > 44) { setTip('名称最多 44 个字符'); return }
    const id = 'preset-' + crypto.randomUUID().slice(0,8)
    activate({ ...book, active: id, presets: [...book.presets,{ ...preset,id,name }] })
  }
  function deletePreset() {
    if (book.presets.length < 2 || !window.confirm('删除预设“' + preset.name + '”？保存后生效。')) return
    const presets = book.presets.filter(p => p !== preset)
    activate({ ...book,active:presets[0].id,presets })
  }
  function download() {
    const url = URL.createObjectURL(new Blob([json(book,null,2)],{type:'application/json'}))
    const a = document.createElement('a')
    a.download = 'nagi-' + (overlay ? 'overlay' : 'driver') + '-v1.json'
    a.href = url
    a.click()
    setTimeout(() => URL.revokeObjectURL(url),1000)
  }
  async function importLayout(file?: File) {
    if (!file) return
    try {
      if (file.size > 262144) throw Error()
      const parsed: unknown = JSON.parse(await file.text())
      if (!validBook(parsed,overlay)) throw Error()
      activate(parsed)
      setTip('已读取 JSON，保存后生效')
    } catch { setTip('无法导入，请检查布局类型、大小和位置') }
    finally { if (upload.current) upload.current.value = '' }
  }
  async function save() {
    setBusy(true)
    try {
      const current = await api<Book | null>(path)
      if (json(current ?? defaults(overlay)) !== json(base) &&
        !window.confirm('其他窗口已修改此布局。仍要用当前草稿覆盖吗？')) return
      await api(path,'PUT',book)
      setBase(book)
      setTip('已保存并同步')
    } catch (e) { setTip(e instanceof Error ? e.message : '保存失败') }
    finally { setBusy(false) }
  }
  const lock = book.locked
  return <main className="editor">
    <div className="toolrow">
      <div className="modes"><a className={!overlay ? 'active' : ''} href="/editor">驾驶布局</a>
        <a className={overlay ? 'active' : ''} href="/overlay/editor">直播布局</a></div>
      <select aria-label="切换预设" value={book.active} disabled={lock}
        onChange={e => activate({ ...book,active:e.target.value })}>
        {book.presets.map(p => <option value={p.id} key={p.id}>{p.name}</option>)}</select>
      <button className="icon-btn" title="另存为预设" aria-label="另存为预设" onClick={duplicate} disabled={lock || book.presets.length >= 16}><CopyPlus/></button>
      <button className="icon-btn" title="删除当前预设" aria-label="删除当前预设" disabled={lock || book.presets.length < 2} onClick={deletePreset}><Trash2/></button>
      <i className="divider"/>
      <button className="icon-btn" title="撤销" aria-label="撤销" onClick={() => undo()} disabled={lock || !past.current.length}><Undo2/></button>
      <button className="icon-btn" title="重做" aria-label="重做" onClick={() => undo(true)} disabled={lock || !future.current.length}><Redo2/></button>
      <button className="icon-btn" title="恢复本组默认布局" aria-label="恢复本组默认布局" onClick={() => {
        if (window.confirm('恢复本组全部默认预设？保存前可撤销。')) activate(defaults(overlay))
      }} disabled={lock}><RotateCcw/></button>
      <button className="icon-btn" title="导入 JSON" aria-label="导入 JSON" disabled={lock} onClick={() => upload.current?.click()}><Upload/></button>
      <input hidden type="file" accept="application/json,.json" ref={upload} onChange={e => importLayout(e.target.files?.[0])}/>
      <button className="icon-btn" title="导出 JSON" aria-label="导出 JSON" onClick={download}><Download/></button>
      <div className="grow"/>
      <span className={'save-label ' + (dirty ? 'amber' : 'green')} aria-live="polite">{tip || (dirty ? '未保存' : '已同步')}</span>
      <button aria-pressed={lock} onClick={() => change({ ...book, locked:!lock },item.id,true)}>
        {lock ? <LockKeyhole/> : <LockKeyholeOpen/>}{lock ? '解锁' : '锁定'}</button>
      <a className="button" href={overlay ? '/overlay' : '/dashboard'} target="_blank" rel="noreferrer" title="查看已保存的布局">
        查看输出 <ArrowUpRight/></a>
      <button className="main" disabled={busy} onClick={save}><Save/>保存布局</button>
    </div>
    <div className="edit-area">
      <div className="workbench">
        <LayoutCanvas key={epoch} items={preset.items} active={item.id} overlay={overlay} locked={lock}
          select={id => setDraft(d => d.focus === id ? d : { ...d,focus:id })} move={items => setPreset({items})}/>
        <div className="canvas-meta"><span>{overlay ? 'OBS · 1920 × 1080' : 'DRIVER · 24 × 24'}</span>
          <span>{preset.items.length} 个组件</span>
          <span>{lock ? '布局已锁定' : '拖动位置 · 四角缩放'}</span></div>
      </div>
      <TileSettings t={item} locked={lock} only={preset.items.length === 1} overlay={overlay} update={update} add={add} remove={remove}/>
    </div>
  </main>
}
