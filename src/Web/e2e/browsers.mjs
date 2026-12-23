import assert from 'node:assert/strict'
import { mkdir } from 'node:fs/promises'
import { join } from 'node:path'
import { setTimeout as delay } from 'node:timers/promises'
import { chromium } from 'playwright'
import { checkChallenge } from './challenge.mjs'
import { root, start, workspace } from '../../../tests/host.mjs'

const data = await workspace()
let svc = await start(data)
let browser
const capture = process.argv.includes('--capture')
const screens = join(root, '.local', 'ui-review')
const errors = []

try {
  browser = await chromium.launch({ headless: true }).catch(() =>
    chromium.launch({ channel: 'chrome', headless: true }))
  const page = await browser.newPage({ locale: 'zh-CN', viewport: { width: 1920, height: 1080 } })
  page.setDefaultTimeout(12000)
  page.on('pageerror', error => errors.push(error.message.slice(0,120)))
  page.on('console', msg => { if (msg.type() === 'error') errors.push(msg.text().slice(0,120)) })
  page.on('response', res => { if (res.status() >= 400) errors.push(new URL(res.url()).pathname + ' ' + res.status()) })
  const visit = async path => {
    await page.goto(svc.base + path)
    await page.getByText('DEMO', { exact: true }).first().waitFor()
    await page.evaluate(() => document.fonts.ready)
  }
  async function inspect(label, width, height, screenshot = true) {
    await page.setViewportSize({ width, height })
    await page.evaluate(async () => {
      await document.fonts.ready
      await new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))
    })
    const problems = await page.evaluate(() => {
      const list = []
      if (document.documentElement.scrollWidth > innerWidth || document.documentElement.scrollHeight > innerHeight)
        list.push('document')
      for (const el of document.querySelectorAll('.panel,.panel-content,.panel-content>div,.panel-head,.strip,.chart-keys,.controls,.card,.toolrow')) {
        if (el.scrollWidth > el.clientWidth+3 || el.scrollHeight > el.clientHeight+3)
          list.push(el.className + ' ' + (el.scrollWidth-el.clientWidth) + '/' + (el.scrollHeight-el.clientHeight))
      }
      return list
    })
    assert.deepEqual(problems, [], label + ' @ ' + width + ': ' + JSON.stringify(problems))
    if (capture && screenshot) {
      assert.equal((await svc.get('/api/live')).mode, 'Demo')
      await mkdir(screens,{ recursive:true })
      await page.screenshot({ path: join(screens, label + '-' + width + '.png'), omitBackground: true,
        style: '[data-private] { display:none !important } .tooltip { visibility:hidden !important }' })
    }
  }
  await visit('/dashboard')
  await page.locator('.map-shape').waitFor()
  await page.locator('.plot canvas').first().waitFor()
  const before = await page.locator('.timer-digits').innerText()
  await delay(capture ? 15800 : 500)
  assert.notEqual(before, await page.locator('.timer-digits').innerText())
  assert.equal(await page.locator('.panel').count(),11)
  await inspect('dashboard',1920,1080)
  await inspect('dashboard',2560,1440)
  await inspect('dashboard',1366,768)
  await page.getByRole('button',{name:'全屏模式'}).click()
  await page.waitForFunction(() => document.fullscreenElement != null)
  await page.getByRole('button',{name:'退出全屏'}).click()
  await page.waitForFunction(() => !document.fullscreenElement)
  console.log('PASS driver timings, live map, telemetry, fullscreen and three viewports')

  await visit('/overlay')
  await page.locator('.map-shape').waitFor()
  assert.equal(await page.locator('button,nav,.plot,footer,.grid-stack-item,.panel-system,.panel-status').count(),0)
  assert.equal(await page.evaluate(() => getComputedStyle(document.documentElement).backgroundColor),'rgba(0, 0, 0, 0)')
  assert.equal(await page.evaluate(() => getComputedStyle(document.body).backgroundColor),'rgba(0, 0, 0, 0)')
  assert.ok(await page.evaluate(() => document.documentElement.classList.contains('transparent')))
  assert.doesNotMatch(await page.locator('body').innerText(),/RAM|CPU|GPU|Nagi GT3|采集|诊断|录制|本机/i)
  await page.getByText('当天最佳').waitFor()
  await page.getByText('总里程').waitFor()
  await inspect('overlay',1920,1080)
  await inspect('overlay',2560,1440)
  console.log('PASS transparent viewer, no controls, no driver-only fields')

  await visit('/editor')
  await page.locator('.studio .grid-stack-item').first().waitFor()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 11)
  await inspect('editor', 1920, 1080)
  await inspect('editor', 2560, 1440)
  // Test adding a widget when full (splits active tile), undo, redo, remove, drag, resize, lock, save
  await page.getByRole('button', { name: '添加加速度' }).click()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 12)
  await page.getByRole('button', { name: '撤销' }).click()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 11)
  await page.getByRole('button', { name: '重做' }).click()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 12)
  await page.getByRole('button', { name: '移除组件' }).click()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 11)
  // Resize the focused split tile back across the freed space with real mouse drag
  const dimBefore = await page.locator('.dimensions').innerText()
  const activeTile = page.locator('.studio .grid-stack-item[aria-current="true"]')
  const handle = activeTile.locator('.ui-resizable-se')
  const hb = await handle.boundingBox()
  assert.ok(hb)
  await page.mouse.move(hb.x + hb.width / 2, hb.y + hb.height / 2)
  await page.mouse.down()
  await page.mouse.move(hb.x + hb.width / 2 + 90, hb.y + hb.height / 2 + 40, { steps: 8 })
  await page.mouse.up()
  assert.notEqual(await page.locator('.dimensions').innerText(), dimBefore)
  // Switch preset to Timing, tweak color & lock, save, and verify on /dashboard
  await page.getByLabel('切换预设').selectOption('timing')
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 7)
  await page.getByRole('button', { name: '锁定' }).click()
  assert.ok(await page.locator('.studio .grid-stack-static').count() === 1)
  await page.getByRole('button', { name: '解锁' }).click()
  await page.getByRole('button', { name: '保存布局' }).click()
  await page.getByText('已保存并同步').waitFor()
  await visit('/dashboard')
  assert.equal(await page.locator('.panel').count(), 7)
  // Restore driver layout back to default GT3 so subsequent checks see GT3
  await visit('/editor')
  page.once('dialog', d => d.accept())
  await page.getByRole('button', { name: '恢复本组默认布局' }).click()
  await page.getByRole('button', { name: '保存布局' }).click()
  await page.getByText('已保存并同步').waitFor()
  console.log('PASS driver layout editor add/split/undo/redo/remove/resize/preset/lock/save')

  await visit('/overlay/editor')
  await page.locator('.studio.broadcast-preview .grid-stack-item').first().waitFor()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 8)
  await inspect('overlay-editor', 1920, 1080)
  // Real mouse drag of an overlay tile into open canvas space
  const brandTile = page.locator('.studio .grid-stack-item[data-tile="brand"]')
  await brandTile.click()
  const brandDim = await page.locator('.dimensions').innerText()
  const bb = await brandTile.boundingBox()
  assert.ok(bb)
  await page.mouse.move(bb.x + bb.width / 2, bb.y + bb.height / 2)
  await page.mouse.down()
  await page.mouse.move(bb.x + bb.width / 2 + 220, bb.y + bb.height / 2 + 160, { steps: 10 })
  await page.mouse.up()
  const brandDimAfter = await page.locator('.dimensions').innerText()
  assert.notEqual(brandDimAfter, brandDim)
  // Add tyres widget to overlay, export JSON, save, and verify on /overlay without affecting /dashboard
  await page.getByRole('button', { name: '添加轮胎状态' }).click()
  assert.equal(await page.locator('.studio .grid-stack-item').count(), 9)
  const [dl] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: '导出 JSON' }).click()
  ])
  assert.equal(dl.suggestedFilename(), 'nagi-overlay-v1.json')
  await page.getByRole('button', { name: '保存布局' }).click()
  await page.getByText('已保存并同步').waitFor()
  await visit('/overlay')
  assert.equal(await page.locator('.panel').count(), 9)
  await visit('/dashboard')
  assert.equal(await page.locator('.panel').count(), 11)
  console.log('PASS overlay editor drag, add, export, independent persistence and viewer sync')

  await visit('/history')
  await page.locator('.data-table tbody tr').first().waitFor()
  await page.locator('.prog-svg circle').first().waitFor()
  assert.ok(await page.locator('.data-table tbody tr').count() >= 2)
  await inspect('history', 1920, 1080)
  await inspect('history', 2560, 1440)
  await inspect('history', 1366, 768)
  // Filter by game and navigate into completed Demo session detail
  await page.getByLabel('按游戏筛选').selectOption('Nagi Simulator')
  await page.locator('.data-table tbody tr').first().waitFor()
  const finishedRow = page.locator('.data-table tbody tr', { hasText: '模拟结束' }).first()
  await finishedRow.getByRole('link', { name: '查看详情' }).click()
  await page.getByRole('heading', { name: /单圈成绩/ }).waitFor()
  await page.locator('.trace-plot .plot canvas').first().waitFor()
  await page.locator('.prog-svg circle').first().waitFor()
  await inspect('session', 1920, 1080)
  await page.getByRole('button', { name: '校验完整性' }).click()
  await page.getByText(/完整性校验通过/).waitFor()
  const [csvDl] = await Promise.all([
    page.waitForEvent('download'),
    page.getByRole('button', { name: '导出 CSV' }).click()
  ])
  assert.match(csvDl.suggestedFilename(), /\.csv$/)
  // Navigate to an invalid lap detail page and verify heatmap trajectory + mode switches + dual-lap compare + cursor sync
  const invalidRow = page.locator('.data-table tbody tr', { hasText: '无效' }).first()
  await invalidRow.getByRole('link', { name: '单圈遥测' }).click()
  await page.getByRole('heading', { name: /单圈遥测曲线/ }).waitFor()
  await page.locator('.trace-plot .plot canvas').first().waitFor()
  await page.locator('.lap-svg line').first().waitFor()
  await inspect('lap', 1920, 1080)
  await page.getByRole('button', { name: '速度', exact: true }).last().click()
  await page.locator('.speed-grad').waitFor()
  await inspect('lap-speed-heatmap', 1920, 1080)
  await page.getByRole('button', { name: '简洁', exact: true }).click()
  await page.getByRole('button', { name: '输入', exact: true }).click()
  // Select the PB peer lap to enter distance-aligned comparison + delta curve
  const peerSel = page.getByLabel('对比参考圈')
  await peerSel.waitFor()
  const firstPeerVal = await peerSel.locator('option').nth(1).getAttribute('value')
  assert.ok(firstPeerVal)
  await peerSel.selectOption(firstPeerVal)
  await page.locator('.delta-plot canvas').first().waitFor()
  await page.locator('.aligned-plot canvas').first().waitFor()
  await page.getByText(/距离三分段参考 Δ/).waitFor()
  // Hover across the aligned telemetry plot and verify live cursor sync readout on the track map
  const plotBox = await page.locator('.aligned-plot canvas').first().boundingBox()
  assert.ok(plotBox)
  await page.mouse.move(plotBox.x + plotBox.width * 0.42, plotBox.y + plotBox.height * 0.5)
  await page.locator('.cursor-readout').waitFor()
  await inspect('lap-compare', 1920, 1080)
  await inspect('lap-compare', 1366, 768)
  console.log('PASS history progression, session detail, verify, CSV export, heatmap modes, dual-lap compare and map cursor sync')

  await visit('/challenge')
  await page.getByRole('heading', { name: /纽博格林 GP GT3 千圈挑战/ }).waitFor()
  await page.getByText(/隔离模式/).waitFor()
  assert.ok(await page.getByRole('button', { name: '创建正式挑战' }).isDisabled())
  assert.ok(await page.getByRole('button', { name: '训练完整圈（含无效）' }).isDisabled())
  assert.ok(await page.getByRole('button', { name: '严格有效圈（仅游戏有效）' }).isDisabled())
  await page.getByText('训练完整圈', { exact: true }).waitFor()
  await page.getByText('正式最佳', { exact: true }).waitFor()
  await inspect('challenge', 1366, 768, false)
  await inspect('challenge', 2560, 1440, false)
  await inspect('challenge', 1920, 1080)
  console.log('PASS challenge rules, dual counters and demo isolation guard')
  await checkChallenge(browser, svc.base)

  await visit('/settings')
  await page.getByRole('heading', { name: /系统设置与直播指南/ }).waitFor()
  await page.getByText('/overlay').first().waitFor()
  await inspect('settings', 1920, 1080)
  console.log('PASS settings runtime view and OBS guide')

  await visit('/debug')
  await page.getByText('Nagi Simulator',{exact:true}).first().waitFor()
  await inspect('debug',1920,1080,false)
  await inspect('debug',2560,1440,false)
  await page.getByRole('button',{name:'暂停'}).click()
  await page.locator('.health-line').getByText('已暂停').waitFor()
  await page.getByRole('button',{name:'模拟断开'}).click()
  await page.locator('.health-line').getByText('数据源断开').waitFor()
  await page.getByRole('button',{name:'恢复'}).click()
  await page.locator('.health-line').getByText('实时').waitFor()
  assert.deepEqual(errors,[])
  console.log('PASS diagnostics and pause / disconnect / reconnect controls')

  await visit('/dashboard')
  await page.locator('.map-shape').waitFor()
  await page.waitForFunction(() => document.querySelector('.timer-digits')?.textContent.includes(':'))
  await svc.stop()
  await page.getByText('后台连接中断，画面已冻结 · 正在重连').waitFor()
  const frozenTimer = await page.locator('.timer-digits').innerText()
  const frozenSpeed = await page.locator('.velocity b').innerText()
  assert.ok(frozenTimer.includes(':'), 'expected frozen lap timer instead of ' + frozenTimer)
  assert.notEqual(frozenSpeed, 'N/A')
  await delay(350)
  assert.equal(await page.locator('.timer-digits').innerText(), frozenTimer)
  assert.equal(await page.locator('.velocity b').innerText(), frozenSpeed)
  svc = await start(data, ['--demo'], svc.port)
  await page.locator('.map-shape').waitFor({timeout:30000})
  await page.waitForFunction(prev => {
    const now = document.querySelector('.timer-digits')?.textContent
    return !!now && now.includes(':') && now !== prev
  }, frozenTimer)
  assert.equal((await svc.get('/api/challenge')).state.count,0)
  assert.deepEqual(errors.filter(x => !/WebSocket connection|ERR_CONNECTION_REFUSED/.test(x)),[])
  console.log('PASS disconnect freezes last values cleanly, browser reattaches to a fresh host generation')
} finally {
  await browser?.close()
  await svc.stop()
}
