import assert from 'node:assert/strict'
import { mkdir } from 'node:fs/promises'
import { join } from 'node:path'
import { setTimeout as delay } from 'node:timers/promises'
import { chromium } from 'playwright'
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
  assert.equal(await page.evaluate(() => getComputedStyle(document.body).backgroundColor),'rgba(0, 0, 0, 0)')
  assert.doesNotMatch(await page.locator('body').innerText(),/RAM|CPU|GPU|Nagi GT3|采集|诊断|录制|本机/i)
  await inspect('overlay',1920,1080)
  await inspect('overlay',2560,1440)
  console.log('PASS transparent viewer, no controls, no driver-only fields')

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
  await svc.stop()
  await page.getByText('后台连接中断，正在重连').waitFor()
  assert.equal(await page.locator('.timer-digits').innerText(),'N/A')
  assert.equal(await page.locator('.velocity b').innerText(),'N/A')
  svc = await start(data, ['--demo'], svc.port)
  await page.locator('.map-shape').waitFor({timeout:30000})
  await page.waitForFunction(() => document.querySelector('.timer-digits')?.textContent.includes(':'))
  assert.equal((await svc.get('/api/challenge')).state.count,0)
  assert.deepEqual(errors.filter(x => !/WebSocket connection|ERR_CONNECTION_REFUSED/.test(x)),[])
  console.log('PASS stale values clear, browser reattaches to a fresh host generation')
} finally {
  await browser?.close()
  await svc.stop()
}
