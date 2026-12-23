import assert from 'node:assert/strict'
import { setTimeout as delay } from 'node:timers/promises'

// Keep synthetic challenge frames entirely in this browser context. The real host stays in Demo.
export async function checkChallenge(browser, base) {
  const tab = await browser.newPage({ locale: 'zh-CN', viewport: { width: 1366, height: 768 } })
  tab.setDefaultTimeout(6000)
  const errors = []
  tab.on('pageerror', err => errors.push(err.message))
  const state = { created: true, armed: true, count: 0, target: 1000, rule: 'ValidOnly',
    validCount: 0, completedCount: 0, bestMs: null, completedBestMs: null }
  let requests = 0
  const laps = []
  let socket
  let entry = 'WrongCar'
  let phase = 'Live'
  const send = m => socket.send(JSON.stringify(m))
  const tick = () => {
    send({ type: 'drive', mode: 'Practice', phase, recording: phase === 'Live', data: null })
    send({ type: 'stats', data: { challenge: state }, entry })
    send({ type: 'diagnostics', ready: true, recording: true })
  }
  try {
    await tab.route('**/api/challenge', route => {
      requests++
      assert.equal(route.request().method(), 'GET')
      return route.fulfill({ json: { state, laps } })
    })
    await tab.routeWebSocket('**/ws/driver', ws => {
      socket = ws
      send({ type: 'hello', mode: 'Practice', generation: 'synthetic' })
      tick()
    })
    await tab.goto(base + '/challenge')
    await tab.getByText(/当前车型未列入 GT3/).waitFor()
    await tab.locator('.hero-count b').getByText('0', { exact: true }).waitFor()
    await tab.locator('.signals').getByText('车型不符').waitFor()
    const before = requests
    entry = 'WrongLayout'
    tick()
    await tab.getByText(/请确认纽博格林 GP/).waitFor()
    entry = 'Active'
    tick()
    await tab.locator('.signals').getByText('正式计圈中').waitFor()
    await delay(150)
    assert.equal(requests, before, 'status-only changes must not refetch the ledger')
    const lap = { id: 'synthetic-1', number: 1, endMs: 1700000000000, verdict: 'Valid',
      credited: true, sectors: [40000, 40000, 40000], timeMs: 120000, deltaMs: null }
    laps.push(lap)
    Object.assign(state, { validCount: 1, count: 1, completedCount: 1, bestMs: 120000, completedBestMs: 120000 })
    tick()
    await tab.locator('.hero-count b').getByText('1', { exact: true }).waitFor()
    await tab.locator('tbody').getByText('严格有效', { exact: true }).waitFor()
    assert.equal(requests, before + 1)
    tick()
    tick()
    await delay(150)
    assert.equal(requests, before + 1, 'steady stream must not cause repeated requests')
    laps.unshift({ ...lap, id: 'synthetic-2', number: 2, verdict: 'Invalid', credited: false, timeMs: 118000 })
    Object.assign(state, { completedCount: 2, completedBestMs: 118000, rule: 'Completed' })
    tick()
    await tab.locator('tbody').getByText('完整 · 游戏无效').waitFor()
    assert.equal(await tab.locator('.hero-count b').innerText(), '1')
    assert.equal(await tab.locator('.stat-box').filter({ hasText: '正式最佳' }).locator('b').innerText(), '2:00.000')
    assert.equal(await tab.locator('.stat-box').filter({ hasText: '完整圈最佳' }).locator('b').innerText(), '1:58.000')
    phase = 'Stale'
    tick()
    await tab.locator('[role=status]').getByText(/正在等待有效数据/).waitFor()
    assert.equal(await tab.locator('.signals').getByText('正式计圈中').count(), 0)
    await tab.routeWebSocket('**/ws/overlay', ws => {
      socket = ws
      send({ type: 'hello', mode: 'Practice', generation: 'viewer' })
      send({ type: 'stats', data: { challenge: { count: 1, completedCount: 2, target: 1000, rule: 'Completed' } } })
    })
    await tab.goto(base + '/overlay')
    await tab.locator('.goal').getByText('训练 · 完整圈').waitFor()
    assert.match(await tab.locator('.goal b').innerText(), /^2\s*\/\s*1000/)
    send({ type: 'stats', data: { challenge: { count: 1, target: 1000, rule: 'ValidOnly' } } })
    await tab.locator('.goal').getByText('千圈挑战 · 有效').waitFor()
    assert.match(await tab.locator('.goal b').innerText(), /^1\s*\/\s*1000/)
    assert.deepEqual(errors, [])
    console.log('PASS live qualification, ledger refresh, official PB and labeled training overlay')
  } finally {
    await tab.close()
  }
}
