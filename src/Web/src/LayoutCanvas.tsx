import { useLayoutEffect, useRef } from 'react'
import { GridStack } from 'gridstack'
import 'gridstack/dist/gridstack.min.css'
import type { Kind, Tile } from './layouts'
import { spec, tile } from './layouts'
import { Widget } from './Widgets'

type Rect = Pick<Tile,'x'|'y'|'w'|'h'>
type Props = {
  items: Tile[]; active: string; overlay: boolean; locked: boolean
  select: (id: string) => void; move: (next: Tile[]) => void
}

export function LayoutCanvas(props: Props) {
  const grid = useRef<HTMLDivElement>(null)
  const latest = useRef(props)
  latest.current = props
  // React owns tile content. GridStack owns only geometry. Structural edits remount this canvas.
  useLayoutEffect(() => {
    const el = grid.current!
    const parent = el.parentElement!
    const h = () => parent.clientHeight / 24
    let currentH = h()
    const init = latest.current
    const stack = GridStack.init({
      column: 24, row: 24, cellHeight: currentH, margin: init.overlay ? 3 : 4, auto: false,
      mode: 'float', animate: false, staticGrid: init.locked, alwaysShowResizeHandle: true,
      resizable: { handles: 'se, sw, ne, nw' }, handle: '.grid-stack-item-content'
    }, el)
    if (!stack) return
    stack.batchUpdate()
    const cells = Array.from(el.children) as HTMLElement[]
    init.items.forEach(({ id,x,y,w,h }, i) => stack.makeWidget(cells[i], { id,x,y,w,h,minW:2,minH:2 }))
    stack.batchUpdate(false)
    const resize = new ResizeObserver(() => {
      const next = h()
      if (next > 0 && Math.abs(next - currentH) > 0.05) { currentH = next; stack.cellHeight(next) }
    })
    resize.observe(parent)
    stack.on('change', () => {
      const now = latest.current
      if (now.locked) return
      const next = now.items.map(t => {
        const n = stack.engine.nodes.find(v => v.id === t.id)
        return n ? { ...t, x: n.x!, y: n.y!, w: n.w!, h: n.h! } : t
      })
      if (next.some((t,i) => {
        const p = now.items[i]
        return t.x !== p.x || t.y !== p.y || t.w !== p.w || t.h !== p.h
      })) now.move(next)
    })
    return () => { resize.disconnect(); stack.offAll(); stack.destroy(false) }
  }, [])
  return <div className={'studio ' + (props.overlay ? 'broadcast-preview' : '')}>
    <div ref={grid} className="grid-stack">
      {props.items.map(t => <div key={t.id} data-tile={t.id} className="grid-stack-item"
        tabIndex={0} aria-label={'选择' + spec(t.kind).title} onFocus={() => props.select(t.id)}
        onPointerDown={() => props.select(t.id)} aria-current={props.active === t.id}>
        <div className="grid-stack-item-content"><Widget t={t} broadcast={props.overlay}/></div>
      </div>)}
    </div>
  </div>
}

export function insert(items: Tile[], kind: Kind, active: string, overlay: boolean) {
  const next = [...items]
  const spot = (w: number,h: number): Rect | null => {
    for (let y=0; y<=24-h; y++) for (let x=0; x<=24-w; x++)
      if (!next.some(t => x < t.x+t.w && x+w > t.x && y < t.y+t.h && y+h > t.y)) return { x,y,w,h }
    return null
  }
  let space = spot(6,6) ?? spot(5,4) ?? spot(4,3) ?? spot(3,3) ?? spot(2,2)
  let split = false
  if (!space) {
    const canSplit = (t: Tile) => t.w >= 4 || t.h >= 4
    const chosen = items.find(i => i.id === active && canSplit(i)) ||
      items.filter(canSplit).sort((a,b) => b.w*b.h - a.w*a.h)[0]
    if (!chosen) return
    const { x,y,w,h } = chosen
    const wide = w >= 4 && (w * 1.7 >= h || h < 4)
    const part = wide ? { w: Math.ceil(w/2),h } : { w,h: Math.ceil(h/2) }
    next[items.indexOf(chosen)] = { ...chosen, ...part }
    space = wide ? { x:x+part.w, y, w:w-part.w,h } : { x,y:y+part.h,w,h:h-part.h }
    split = true
  }
  const id = kind + '-' + crypto.randomUUID().slice(0,8)
  next.push({ ...tile(kind,space.x,space.y,space.w,space.h,overlay),id })
  return { items: next, id, split }
}
