import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import { access, readFile, readdir, writeFile } from 'node:fs/promises'
import { join } from 'node:path'
import { setTimeout as delay } from 'node:timers/promises'
import { start, until, workspace } from './host.mjs'

const data = await workspace()
let service = await start(data)
const state = () => service.get('/api/live')
const control = async action => assert.equal((await service.post('/api/control/' + action)).status, 204)

async function frames(route) {
  const ws = new WebSocket(service.base.replace('http:', 'ws:') + '/ws/' + route)
  const packets = {}
  ws.onmessage = evt => { const m = JSON.parse(evt.data); packets[m.type] = m }
  try { return await until(() => packets, m => m.layout && m.drive?.data && m.stats?.data && m.map?.data, 7000) }
  finally { ws.close() }
}

try {
  let live = await until(state, x => x.phase === 'Live' && x.recording)
  assert.equal(live.mode, 'Demo')
  assert.equal(live.stats.challenge.count, 0)
  assert.equal(live.entry, 'Isolated')
  assert.equal((await service.get('/api/instance')).instance, live.instance)
  assert.equal(live.stats.sessionBest, 113944)
  assert.equal(live.stats.lastDelta, 0) // The previous demo session set the same PB.
  assert.equal((await service.post('/api/challenge/create')).status, 409)
  for (const options of [
    { headers: { Origin: 'https://example.org' } },
    { method: 'POST' }, { headers: { 'Sec-Fetch-Site': 'cross-site' } }
  ]) {
    const r = await fetch(service.base + (options.method ? '/api/control/stop' : '/api/live'), options)
    assert.equal(r.status, 403)
  }
  for (const path of ['/data/demo/nagi.sqlite', '/assets/..%2fconfig.json', '/config.json', '/api/layouts/bad'])
    assert.ok([400, 404].includes((await fetch(service.base + path)).status))
  const driver = await frames('driver')
  assert.ok(driver.diagnostics)
  assert.ok(driver.map.data.complete && driver.map.data.points.length > 50)
  const viewer = await frames('overlay')
  assert.deepEqual(Object.keys(viewer).sort(), ['drive', 'hello', 'layout', 'map', 'session', 'stats', 'vehicle'])
  assert.deepEqual(Object.keys(viewer.session.data).sort(), ['game', 'layout', 'track'])
  assert.deepEqual(Object.keys(viewer.vehicle.data).sort(), ['pressure', 'tyreCore'])
  assert.ok('todayBest' in viewer.stats.data && typeof viewer.stats.data.total.distanceM === 'number')
  const goal = viewer.stats.data.challenge
  assert.equal(goal.rule, 'ValidOnly')
  assert.equal(goal.count, 0)
  assert.ok(goal.completedCount == null)
  assert.doesNotMatch(JSON.stringify(viewer), /"instance"|"entry"|"armed"|completedBestMs|validCount/)
  assert.doesNotMatch(JSON.stringify(viewer), /sessionId|processCpu|diagnostics|storage|supplement|directory|sessionKey|"car"|steer|\.sqlite/i)
  console.log('PASS independent WebSocket streams, restricted requests and redaction')

  const tile = { id: 'private', kind: 'timer', x: 0, y: 0, w: 6, h: 5, scale: 1, unit: 'metric',
    color: '#e5484d', opacity: 0.7, title: true, seconds: 15, fields: ['current','delta'], rotation: 0, zoom: 1 }
  const book = t => ({ schema: 1, active: 'hidden', locked: true,
    presets: [{ id: 'hidden', name: 'Secret preset name', items: [tile, ...t] }] })
  const save = t => service.post('/api/layouts/overlay', book(t))
  assert.equal((await save([])).status, 204)
  assert.equal((await save([{ ...tile, id: 'copy' }])).status, 400)
  assert.equal((await save([{ ...tile, id: 'extra', x: 8, kind: 'system' }])).status, 400)
  assert.equal((await save([{ ...tile, id: 'extra', x: 8, color: 'url(test)' }])).status, 400)
  assert.equal(await service.get('/api/layouts/driver'), null)
  assert.doesNotMatch(JSON.stringify(await service.get('/api/viewer/layout')), /secret|hidden|private/i)
  console.log('PASS isolated layouts, bounds, overlap, widget allowlist and spectator projection')

  const history = await service.get('/api/history?game=Nagi%20Simulator')
  const run = history.find(r => r.endReason === 'Demo')
  assert.ok(run && run.valid === 2 && run.laps === 3)
  assert.deepEqual(await service.get('/api/history?car=missing'), [])
  const url = '/api/sessions/' + run.id
  const details = await service.get(url)
  const invalid = details.laps.find(l => l.verdict === 'Invalid')
  assert.ok(invalid && !invalid.credited)
  const trace = await service.get('/api/laps/' + invalid.id + '/trace')
  assert.ok(trace.points.length > 100 && trace.points.length <= 1502)
  assert.ok((await service.get(url + '/trace')).points.length <= 1502)
  const lapDetail = await service.get('/api/laps/' + invalid.id)
  assert.equal(lapDetail.run.id, run.id)
  assert.ok(Array.isArray(lapDetail.peers) && lapDetail.peers.length >= 2)
  assert.equal(lapDetail.peers[0].isBest, true)
  assert.equal(lapDetail.peers[0].verdict, 'Valid')
  assert.ok(lapDetail.peers.every(p => p.id !== invalid.id))
  const prog = await service.get('/api/history/progression?game=Nagi%20Simulator')
  assert.ok(Array.isArray(prog) && prog.length >= 3)
  assert.ok(prog.every((p, i) => i === 0 || prog[i - 1].endMs <= p.endMs))
  assert.deepEqual(await service.get('/api/history/progression?car=missing'), [])
  const exportFile = async kind => {
    const r = await fetch(service.base + url + '/export/' + kind)
    assert.equal(r.status, 200, 'export ' + kind)
    return Buffer.from(await r.arrayBuffer())
  }
  assert.equal((await exportFile('csv')).toString().trim().split('\n').length, run.frames + 1)
  assert.equal((await exportFile('parquet')).subarray(-4).toString(), 'PAR1')
  assert.equal((await exportFile('raw')).subarray(0,2).toString(), 'PK')
  assert.equal((await service.post(url + '/verify')).status, 200)
  const dir = join(data, 'demo', 'runs', run.id)
  const raw = join(dir, (await readdir(dir)).sort().find(p => p.endsWith('.nagi')))
  const checksum = async () => createHash('sha256').update(await readFile(raw)).digest('hex')
  const before = await checksum()
  await writeFile(raw.replace(/\.nagi$/, '.parquet'), Buffer.from('broken'))
  assert.equal((await service.post(url + '/verify')).status, 422)
  const rebuilt = await service.post(url + '/reparse')
  assert.equal((await rebuilt.json()).rebuilt, details.chunks)
  assert.equal(await checksum(), before)
  assert.equal((await service.post(url + '/verify')).status, 200)
  assert.deepEqual((await service.get(url)).laps, details.laps)
  console.log('PASS history, traces, CSV, Parquet, private archive and derived recovery with identical verdicts')

  await control('pause')
  const frozen = await until(state, x => x.phase === 'Paused')
  await delay(300)
  assert.equal((await state()).sequence, frozen.sequence)
  await control('resume')
  await until(state, x => x.phase === 'Live' && x.sequence > frozen.sequence)
  await control('offline')
  live = await until(state, x => x.phase === 'Disconnected' && !x.storage.run)
  assert.equal(live.sample, null)
  assert.equal(live.recording, false)
  await control('resume')
  live = await until(state, x => x.phase === 'Live' && x.recording)
  assert.notEqual(live.storage.run.id, frozen.storage.run.id)
  const unfinished = live.storage.run.id
  await until(() => service.get('/api/sessions/' + unfinished), x => x.chunks >= 1)
  await service.crash()
  service = await start(data)
  const recovered = await service.get('/api/sessions/' + unfinished)
  assert.equal(recovered.run.endReason, 'Recovered')
  assert.ok(recovered.run.frames > 0)
  assert.deepEqual(await service.get('/api/layouts/overlay'), book([]))
  assert.equal((await state()).stats.challenge.count, 0)
  const opened = (await until(state, x => x.recording)).storage.run.id
  await service.stop()
  service = await start(data)
  assert.equal((await service.get('/api/sessions/' + opened)).run.endReason, 'Shutdown')
  await service.stop()
  console.log('PASS pause, disconnect, reconnect, hard stop, indexed recovery and graceful shutdown')

  service = await start(data, ['--replay', raw])
  await until(state, x => x.ended && !x.storage.run)
  const playback = await service.get('/api/history')
  assert.equal(playback.length, 1)
  assert.equal(playback[0].mode, 'Replay')
  assert.equal(playback[0].endReason, 'PlaybackEnd')
  assert.equal((await service.get('/api/challenge')).state.count, 0)
  await assert.rejects(access(join(data, 'practice')))
  console.log('PASS isolated recording playback without practice data')
} finally {
  await service.stop()
}
