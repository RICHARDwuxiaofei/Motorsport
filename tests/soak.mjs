import assert from 'node:assert/strict'
import { setTimeout as delay } from 'node:timers/promises'
import { start, workspace } from './host.mjs'

const seconds = Number(process.argv[2] ?? 1800)
if (!Number.isFinite(seconds) || seconds < 20 || seconds > 43200) throw Error('Duration must be 20 to 43200 seconds')
const srv = await start(await workspace(), ['--demo'], null, process.argv[3])
const counts = { driver: 0, overlay: 0 }
let viewerSafe = true
const clients = Object.keys(counts).map(kind => {
  const socket = new WebSocket(srv.base.replace('http:', 'ws:') + '/ws/' + kind)
  socket.onmessage = e => {
    const msg = JSON.parse(e.data)
    if (msg.type === 'drive') counts[kind]++
    if (kind === 'overlay' && ['event', 'diagnostics'].includes(msg.type)) viewerSafe = false
  }
  return socket
})
const startTime = performance.now()
const samples = []
const quantile = (values, p) => values.sort((a,b) => a-b)[Math.floor((values.length - 1) * p)]
const round = n => Math.round(n * 100) / 100
let cycles = 0, lastPhase, lastSequence = 0
function report() {
  const summary = { seconds: Math.round((performance.now() - startTime) / 1000), frames: lastSequence,
    cycles, messages: { ...counts } }
  for (const key of ['hz', 'depth', 'writeMs', 'cpu', 'heap', 'rss']) {
    const values = samples.map(s => s[key]).filter(Number.isFinite)
    summary[key] = values.length === 0 ? null : [0, .5, .95, 1].map(p => round(quantile(values, p)))
  }
  console.log(JSON.stringify(summary))
}
try {
  while (performance.now() - startTime < seconds * 1000) {
    await delay(1000)
    const state = await srv.get('/api/live')
    const d = state.diagnostics
    assert.equal(state.mode, 'Demo')
    assert.equal(state.error, null)
    assert.equal(state.stats.challenge.count, 0)
    assert.equal(d.dropped, 0)
    assert.equal(d.rejected, 0)
    assert.ok(d.queueDepth < d.capacity)
    assert.ok(state.sequence >= lastSequence)
    assert.ok(viewerSafe && clients.every(s => s.readyState === WebSocket.OPEN))
    assert.ok(state.phase === 'Live' || state.phase === 'Disconnected')
    if (lastPhase === 'Disconnected' && state.phase === 'Live') cycles++
    lastPhase = state.phase
    lastSequence = state.sequence
    samples.push({ hz: d.uniqueHz, depth: d.queueDepth, writeMs: d.writeMs, cpu: d.hardware.processCpu,
      heap: d.hardware.managedMiB, rss: d.hardware.processMiB })
    if (samples.length % 120 === 0) report()
  }
  report()
  assert.ok(lastSequence <= Math.ceil((performance.now() - startTime) * .060) + 15)
  assert.ok(counts.driver > seconds * 10 && counts.overlay > seconds * 10)
  if (seconds >= 500) assert.ok(cycles > 0)
  if (samples.length > 360) {
    const window = rows => quantile(rows.map(s => s.heap), .1)
    const growth = window(samples.slice(-120)) - window(samples.slice(60, 180))
    console.log('Managed heap low-water change in MiB: ' + round(growth))
    assert.ok(growth < 64, 'Investigate retained heap growth')
  }
  console.log('PASS synthetic soak with concurrent driver and overlay viewers')
} finally {
  clients.forEach(s => s.close())
  await srv.stop()
}
