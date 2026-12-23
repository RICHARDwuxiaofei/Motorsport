// Exercise both shells with disposable Demo servers, never the working copy's service state.
import assert from 'node:assert/strict'
import { execFile } from 'node:child_process'
import { cp, mkdir, open, readFile, writeFile, readdir, rm } from 'node:fs/promises'
import { join, resolve, dirname, basename } from 'node:path'
import { promisify } from 'node:util'
import { root, workspace, freePort, marker } from './host.mjs'

if (process.platform !== 'win32') {
  console.log('SKIP Windows launcher scripts require Windows')
  process.exit(0)
}
const run = promisify(execFile)
const base = await workspace()
const copy = join(base, 'Nagi Motorsport')
const output = 'src/Server/bin/Release/net10.0'
const settings = join(copy, 'test settings.json')
const stateFile = join(copy, '.local/nagi-server.json')
const scripts = ['Start-NagiMotorsport.ps1', 'Stop-NagiMotorsport.ps1', 'scripts/ServerProcess.ps1']
await mkdir(copy, { recursive: true })
for (const path of [...scripts, 'src/Server/Api.cs', output]) {
  await cp(join(root, path), join(copy, path), { recursive: true, preserveTimestamps: true })
}
await writeFile(settings, JSON.stringify({ simHub: false }))

for (const shell of ['pwsh.exe', 'powershell.exe']) {
  const port = await freePort()
  const local = 'http://127.0.0.1:' + port
  const data = join(copy, 'test data ' + port)
  const invoke = (...args) => run(shell, ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', ...args],
    { windowsHide: true, cwd: copy, timeout: 50000, env: { ...process.env, NAGI_TEST_SOURCE: root } })
  const script = (index, ...args) => invoke('-File', join(copy, scripts[index]), ...args)
  const save = state => writeFile(stateFile, JSON.stringify(state))
  const probe = async () => (await fetch(local + '/api/instance')).json()
  const stop = (id, args = []) => script(1, '-Port', String(port), '-ExpectedInstance', id, ...args)
  await invoke('-Command', `
    $ErrorActionPreference='Stop'
    Set-Location -LiteralPath $env:NAGI_TEST_SOURCE
    Get-ChildItem -File -Path '*.ps1','scripts/*.ps1' | ForEach-Object {
      $e=$null; $t=$null
      $null=[System.Management.Automation.Language.Parser]::ParseFile($_.FullName,[ref]$t,[ref]$e)
      if ($e) {throw $e[0].Message}
    }`)
  // The original source is only used by the parser above.
  const launch = () => script(0, '-Demo', '-NoBrowser', '-Port', String(port), '-Config', settings, '-Data', data)
  let state
  try {
    await launch()
    state = JSON.parse(await readFile(stateFile, 'utf8'))
    const identity = await probe()
    assert.equal(identity.product, 'Nagi Motorsport')
    assert.equal(identity.mode, 'Demo')
    assert.equal(identity.pid, state.pid)
    assert.equal(identity.instance, state.instance)
    assert.equal(identity.port, port)
    assert.equal(identity.ready, true)
    assert.ok((await readdir(data)).includes('demo'))
    const wrong = '0'.repeat(32)
    const mismatch = await fetch(local + '/api/control/stop', {
      method: 'POST', headers: { ...marker, 'X-Nagi-Instance': wrong }
    })
    assert.equal(mismatch.status, 409)
    await assert.rejects(stop(wrong, ['-Force']), /changed/)
    await assert.rejects(script(1, '-Port', String(port === 65535 ? port - 1 : port + 1), '-Force'), /Port differs/)
    await save({ ...state, startFileTime: '1' })
    const otherPort = await freePort()
    await assert.rejects(script(0, '-Demo', '-NoBrowser', '-Port', String(otherPort)), /already running/)
    await assert.rejects(stop(state.instance, ['-Force']), /unverifiable/)
    await save({ ...state, executable: 'other' })
    await assert.rejects(stop(state.instance, ['-Force']), /unverifiable/)
    await save(state)
    await assert.rejects(script(0, '-Demo', '-NoBrowser', '-Port', String(port)), /already running/)
    assert.equal((await probe()).instance, state.instance)
    await stop(state.instance)
    await assert.rejects(readFile(stateFile), { code: 'ENOENT' })
    // Simulate a crash record whose PID now belongs to this Node process.
    const stale = { ...state, pid: process.pid }
    state = null
    await save(stale)
    const lock = await open(join(copy, '.local/nagi-start.lock'), 'a')
    try {
      await assert.rejects(launch(), /startup lock/)
      assert.deepEqual(JSON.parse(await readFile(stateFile, 'utf8')), stale)
    } finally { await lock.close() }
    // Deny replacement after the new child becomes ready. The child must not be orphaned.
    await invoke('-Command', `
      $ErrorActionPreference = 'Stop'
      $file = Join-Path $PWD '.local/nagi-server.json'
      $held = [IO.File]::Open($file, 'Open', 'Read', 'Read')
      try {
        try {
          & ./Start-NagiMotorsport.ps1 -Demo -NoBrowser -Port ${port} -Config './test settings.json' -Data './locked data'
          throw 'Unexpected start'
        } catch { if ($_.Exception.Message -notlike 'Could not save service state*') { throw } }
      } finally { $held.Dispose() }`)
    assert.deepEqual(JSON.parse(await readFile(stateFile, 'utf8')), stale)
    await assert.rejects(probe())
    assert.equal((await readdir(join(copy, '.local'))).some(name => name.endsWith('.tmp')), false)
    await launch()
    state = JSON.parse(await readFile(stateFile, 'utf8'))
    assert.notEqual(state.instance, stale.instance)
    assert.equal((await probe()).instance, state.instance)
    await stop(state.instance)
    await assert.rejects(readFile(stateFile), { code: 'ENOENT' })
    state = null
    console.log('PASS ' + shell + ' verifies identity, serialized startup, stale recovery and rollback of a failed state save')
  } finally {
    if (state) {
      await save(state)
      await stop(state.instance).catch(() => {})
    }
  }
}
if (dirname(resolve(base)) === resolve(root, '.local', 'tests') && basename(base).startsWith('isolated-')) {
  await rm(base, { recursive: true })
}
