import { readFile, writeFile } from 'node:fs/promises'

const json = async file => JSON.parse(await readFile(file, 'utf8'))
const pkg = await json('package.json')
const lock = await json('package-lock.json')
const queue = new Set(Object.keys(pkg.dependencies))
const parts = []
for (const name of queue) {
  const path = 'node_modules/' + name
  const entry = lock.packages[path]
  if (!entry || !entry.license || !entry.integrity) throw Error('Verify the locked package ' + name)
  const notice = await readFile(path + '/LICENSE', 'utf8')
  if (!notice.trim()) throw Error('Empty license for ' + name)
  parts.push(name + ' ' + entry.version + ' (' + entry.license + ')\n\n' + notice.trim())
  for (const dependency of Object.keys(entry.dependencies ?? {})) queue.add(dependency)
}
await writeFile('dist/web-notices.txt', parts.join('\n\n------------------------\n\n') + '\n')
