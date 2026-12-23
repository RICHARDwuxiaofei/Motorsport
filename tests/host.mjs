import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { mkdir, mkdtemp, writeFile } from 'node:fs/promises'
import { createServer } from 'node:net'
import { join, resolve } from 'node:path'
import { setTimeout as delay } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'

export const root = fileURLToPath(new URL('../', import.meta.url))
export const marker = { 'X-Nagi-Request': 'local' }

export async function workspace() {
  const base = join(root, '.local', 'tests')
  await mkdir(base, { recursive: true })
  const data = await mkdtemp(join(base, 'isolated-'))
  await writeFile(join(data, 'config.json'), JSON.stringify({ simHub: false }))
  return data
}

export async function freePort() {
  const sock = createServer()
  sock.listen(0, '127.0.0.1')
  await once(sock, 'listening')
  const port = sock.address().port
  sock.close()
  await once(sock, 'close')
  return port
}

export async function until(read, accept, timeout = 15000) {
  const end = performance.now() + timeout
  do {
    const result = await read()
    if (accept(result)) return result
    await delay(100)
  } while (performance.now() < end)
  throw Error('Expected state did not arrive: ' + accept.toString())
}

// Never load a local config or attach a test to a running server.
export async function start(data, args = ['--demo'], port = null, directory = null) {
  port ??= await freePort()
  const entry = directory ? resolve(directory, 'NagiMotorsport.dll')
    : join(root, 'src', 'Server', 'bin', 'Release', 'net10.0', 'NagiMotorsport.dll')
  const base = 'http://127.0.0.1:' + port
  const child = spawn('dotnet', [entry, '--config', join(data, 'config.json'), '--data', data,
    '--port', String(port), ...args], {
    cwd: root, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'], env: { ...process.env, NAGI_SAMPLE_HZ: '60' }
  })
  let errors = ''
  child.stderr.on('data', buf => { errors = (errors + buf).slice(-800) })
  const exited = once(child, 'exit')
  const get = async path => {
    const res = await fetch(base + path, { signal: AbortSignal.timeout(30000) })
    if (!res.ok) throw Error(path + ' HTTP ' + res.status)
    return res.json()
  }
  const post = (path, body) => fetch(base + path, { method: body ? 'PUT' : 'POST',
    headers: { ...marker, 'Content-Type': 'application/json' },
    body: body ? JSON.stringify(body) : undefined, signal: AbortSignal.timeout(60000) })
  const wait = async () => {
    const timer = setTimeout(() => child.kill(), 15000)
    try {
      const [code] = await exited
      if (code !== 0) throw Error('Unexpected server exit ' + code + ' ' + errors)
    } finally { clearTimeout(timer) }
  }
  async function stop() {
    if (child.exitCode != null || child.signalCode != null) return
    try {
      if ((await post('/api/control/stop')).status !== 202) throw Error('Stop rejected')
      await wait()
    } finally { if (child.exitCode == null && child.signalCode == null) child.kill() }
  }
  async function crash() {
    child.kill('SIGKILL')
    await exited
  }
  try {
    await until(async () => {
      if (child.exitCode != null) throw Error('Host failed: ' + errors)
      const state = await get('/api/live').catch(() => null)
      if (state?.phase === 'Error') throw Error('Capture ' + state.error)
      return state
    }, x => x?.ready, 60000)
    return { child, base, port, data, get, post, stop, crash, wait }
  } catch (e) {
    if (child.exitCode == null) child.kill()
    throw e
  }
}
