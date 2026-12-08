// End-to-end smoke test of the RoomHub with the real SignalR client and real Yjs documents.
//   npm install && BASE=https://coderoom.tomici.ro npm test     (or BASE=http://localhost:5112)
// It registers two throw-away accounts, creates a public room, exercises presence, editing,
// compaction, resets, tree events and access control, then deletes its rooms.
// WebSockets are required (no fallback), so it also proves the proxy upgrades /hubs connections.
import * as signalR from '@microsoft/signalr'
import * as Y from 'yjs'

const BASE = (process.env.BASE ?? 'http://localhost:5112').replace(/\/+$/, '')
const WS_ONLY = { transport: signalR.HttpTransportType.WebSockets }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms))
const b64 = (u8) => Buffer.from(u8).toString('base64')
const unb64 = (s) => new Uint8Array(Buffer.from(s, 'base64'))
let failures = 0
const check = (name, ok, extra = '') => { console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${extra ? '  — ' + extra : ''}`); if (!ok) failures++ }

async function api(method, path, token, body) {
  const res = await fetch(BASE + '/api' + path, {
    method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  })
  const text = await res.text()
  return { status: res.status, body: text ? JSON.parse(text) : null }
}
const register = async (email, name) =>
  (await api('POST', '/auth/register', null, { email, password: 'Secret123', displayName: name })).body.accessToken

// The client protocol the frontend will implement (docs/realtime-protocol.md).
const seedUpdate = (text) => { const d = new Y.Doc(); d.clientID = 0; d.getText('content').insert(0, text); return Y.encodeStateAsUpdate(d) }

class Client {
  constructor(name, token) {
    this.name = name; this.events = []; this.docs = new Map()
    this.conn = new signalR.HubConnectionBuilder()
      .withUrl(`${BASE}/hubs/room`, { ...WS_ONLY, accessTokenFactory: () => token })
      .configureLogging(signalR.LogLevel.None).build()
    for (const ev of ['PresenceChanged', 'Awareness', 'DocReset', 'FileCreated', 'FileUpdated', 'FileDeleted', 'FolderCreated', 'FolderUpdated', 'FolderDeleted', 'RoomUpdated', 'RoomDeleted', 'RequestCompaction'])
      this.conn.on(ev, (...args) => this.events.push({ ev, args }))
    this.conn.on('DocUpdate', (fileId, generation, seq, update) => {
      const f = this.docs.get(fileId)
      if (f && f.generation === generation) { Y.applyUpdate(f.doc, unb64(update), 'remote'); f.maxSeq = Math.max(f.maxSeq, seq) }
    })
    this.conn.on('RequestCompaction', async (fileId, generation) => { if (this.autoCompact) await this.compact(fileId) })
  }
  start() { return this.conn.start() }
  stop() { return this.conn.stop() }
  invoke(...a) { return this.conn.invoke(...a) }
  count(ev) { return this.events.filter((e) => e.ev === ev).length }
  last(ev) { return [...this.events].reverse().find((e) => e.ev === ev) }
  text(fileId) { return this.docs.get(fileId).doc.getText('content').toString() }
  async open(fileId) {
    const r = await this.invoke('OpenFile', fileId)
    const doc = new Y.Doc()
    const f = { doc, generation: r.generation, maxSeq: r.lastSeq, sent: [] }
    this.docs.set(fileId, f)
    for (const u of r.updates) Y.applyUpdate(doc, unb64(u), 'remote')
    doc.on('update', (update, origin) => {
      if (origin === 'remote') return
      f.sent.push(this.invoke('SendDocUpdate', fileId, f.generation, b64(update)).then((seq) => { if (seq != null) f.maxSeq = Math.max(f.maxSeq, seq); return seq }))
    })
    if (r.updates.length === 0 && r.content) Y.applyUpdate(doc, seedUpdate(r.content), 'seed')
    return r
  }
  async flushSends(fileId) { await Promise.all(this.docs.get(fileId).sent) }
  async compact(fileId) {
    const f = this.docs.get(fileId)
    return this.invoke('CompactDoc', fileId, f.generation, f.maxSeq, b64(Y.encodeStateAsUpdate(f.doc)), f.doc.getText('content').toString())
  }
}

// ---------------------------------------------------------------- setup
const owner = await register(`owner${Date.now()}@example.com`, 'Olivia Owner')
const viewerTok = await register(`viewer${Date.now()}@example.com`, 'Victor Viewer')
const room = (await api('POST', '/rooms', owner, { name: 'Live', visibility: 'public', templateId: 1 })).body
const tree = (await api('GET', `/rooms/${room.id}/tree`, owner)).body
const mainId = tree.files[0].id

const A = new Client('A', owner), B = new Client('B', owner), V = new Client('V', viewerTok)
await Promise.all([A.start(), B.start(), V.start()])

// ---------------------------------------------------------------- join / presence
const ja = await A.invoke('JoinRoom', room.id)
await B.invoke('JoinRoom', room.id)
const jv = await V.invoke('JoinRoom', room.id)
check('owner joins as owner', ja.role === 'owner')
check('non-member of public room joins as viewer', jv.role === 'viewer')
check('join result lists all 3 connections', jv.participants.length === 3)
await sleep(200)
check('presence broadcast to everyone', A.last('PresenceChanged')?.args[0].length === 3)

// ---------------------------------------------------------------- seeding (both tabs seed at once -> no duplication)
const [ra, rb] = await Promise.all([A.open(mainId), B.open(mainId)])
check('first open: empty log + template text', ra.updates.length === 0 && ra.content.startsWith('print('))
await A.flushSends(mainId); await B.flushSends(mainId); await sleep(300)
check('concurrent seeding is not duplicated', A.text(mainId) === ra.content && B.text(mainId) === ra.content, JSON.stringify(A.text(mainId)))

// ---------------------------------------------------------------- concurrent edits converge
A.docs.get(mainId).doc.getText('content').insert(0, '# by A\n')
B.docs.get(mainId).doc.getText('content').insert(B.text(mainId).length, '# by B\n')
await A.flushSends(mainId); await B.flushSends(mainId); await sleep(400)
check('concurrent edits converge', A.text(mainId) === B.text(mainId) && A.text(mainId).includes('# by A') && A.text(mainId).includes('# by B'))

// ---------------------------------------------------------------- viewer: can follow, cannot edit, can share cursor
const rv = await V.open(mainId)
const vdoc = new Y.Doc(); for (const u of rv.updates) Y.applyUpdate(vdoc, unb64(u))
check('viewer gets the current document on open', vdoc.getText('content').toString() === A.text(mainId))
let viewerErr = ''
try { await V.invoke('SendDocUpdate', mainId, rv.generation, b64(seedUpdate('x'))) } catch (e) { viewerErr = e.message }
check('viewer cannot send document updates', viewerErr.includes('Owner and Editors'), viewerErr)
await V.invoke('SendAwareness', mainId, b64(new Uint8Array([1, 2, 3])))
await sleep(200)
const aw = A.last('Awareness')
check('awareness relayed with sender connection id', aw && aw.args[1] === V.conn.connectionId)
await V.invoke('SetActiveFile', null); await sleep(150)
check('presence shows active file per connection', A.last('PresenceChanged').args[0].find((p) => p.connectionId === A.conn.connectionId)?.activeFileId === mainId)

// ---------------------------------------------------------------- compaction
A.autoCompact = true
const t = A.docs.get(mainId).doc.getText('content')
for (let i = 0; i < 210; i++) t.insert(t.length, String(i % 10))
await A.flushSends(mainId); await sleep(800)
check('server requests compaction after many updates', A.count('RequestCompaction') >= 1)
await sleep(2500) // flush interval
const fileAfter = (await api('GET', `/rooms/${room.id}/files/${mainId}`, owner)).body
check('compaction saved the text to the database', fileAfter.content === A.text(mainId))
const C = new Client('C', owner); await C.start(); await C.invoke('JoinRoom', room.id)
const rc = await C.open(mainId)
check('log is short after compaction', rc.updates.length < 20, `${rc.updates.length} entries`)
check('late joiner rebuilds the same text', C.text(mainId) === A.text(mainId))

// ---------------------------------------------------------------- REST save resets the document
const put = await api('PUT', `/rooms/${room.id}/files/${mainId}/content`, owner, { content: 'print("reset")\n' })
await sleep(300)
check('REST save returns new content', put.status === 200 && put.body.content === 'print("reset")\n')
check('DocReset broadcast with new generation', B.last('DocReset')?.args[1] === 1 && V.last('DocReset')?.args[1] === 1)
const stale = await A.invoke('SendDocUpdate', mainId, 0, b64(seedUpdate('stale')))
check('stale generation update is rejected (null)', stale === null)
const D = new Client('D', owner); await D.start(); await D.invoke('JoinRoom', room.id)
const rd = await D.open(mainId); await D.flushSends(mainId)
check('reopen after reset gets new text, empty log', rd.generation === 1 && rd.updates.length === 0 && D.text(mainId) === 'print("reset")\n')

// ---------------------------------------------------------------- tree events
const nf = await api('POST', `/rooms/${room.id}/files`, owner, { name: 'utils.py' })
const fo = await api('POST', `/rooms/${room.id}/folders`, owner, { name: 'lib' })
await api('POST', `/rooms/${room.id}/files/${nf.body.id}/move`, owner, { folderId: fo.body.id })
await api('PATCH', `/rooms/${room.id}/folders/${fo.body.id}`, owner, { name: 'pkg' })
await V.open(nf.body.id)
await api('DELETE', `/rooms/${room.id}/folders/${fo.body.id}`, owner)
await sleep(300)
check('FileCreated / FolderCreated broadcast', V.count('FileCreated') === 1 && V.count('FolderCreated') === 1)
check('FileUpdated (move) / FolderUpdated (rename) broadcast', V.count('FileUpdated') >= 2 && V.last('FolderUpdated')?.args[0].name === 'pkg')
check('FolderDeleted broadcast', V.last('FolderDeleted')?.args[0] === fo.body.id)
check('deleted file removed from presence', !V.last('PresenceChanged').args[0].some((p) => p.activeFileId === nf.body.id))
let delErr = ''; try { await A.invoke('OpenFile', nf.body.id) } catch (e) { delErr = e.message }
check('opening a deleted file fails', delErr.includes('was not found'), delErr)

// ---------------------------------------------------------------- access control
const priv = (await api('POST', '/rooms', owner, { name: 'Secret' })).body
let privErr = ''; try { await V.invoke('JoinRoom', priv.id) } catch (e) { privErr = e.message }
check('outsider cannot join a private room', privErr.includes('was not found'), privErr)
let noJoinErr = ''; const E = new Client('E', viewerTok); await E.start()
try { await E.invoke('OpenFile', mainId) } catch (e) { noJoinErr = e.message }
check('must join before opening files', noJoinErr.includes('Join a room first'))
const anon = new signalR.HubConnectionBuilder().withUrl(`${BASE}/hubs/room`, WS_ONLY).configureLogging(signalR.LogLevel.None).build()
let anonErr = ''; try { await anon.start() } catch (e) { anonErr = String(e.message ?? e) }
check('connection without token is refused', anonErr.includes('401'), anonErr)

// ---------------------------------------------------------------- settings / disconnect / delete
await api('PATCH', `/rooms/${room.id}`, owner, { name: 'Live (renamed)' }); await sleep(200)
check('RoomUpdated broadcast', V.last('RoomUpdated')?.args[0].name === 'Live (renamed)')
const before = A.last('PresenceChanged').args[0].length
await B.stop(); await sleep(300)
check('disconnect updates presence', A.last('PresenceChanged').args[0].length === before - 1)

// ---------------------------------------------------------------- persistence + cleanup
D.docs.get(mainId).doc.getText('content').insert(0, '# persisted\n'); await D.flushSends(mainId)
await sleep(3000) // background save every 2 s
const F = new Client('F', owner); await F.start(); await F.invoke('JoinRoom', room.id)
const rf = await F.invoke('OpenFile', mainId)
const fdoc = new Y.Doc(); for (const u of rf.updates) Y.applyUpdate(fdoc, unb64(u))
check('edits are kept by the server', fdoc.getText('content').toString() === D.text(mainId))

const del = await api('DELETE', `/rooms/${room.id}`, owner); await sleep(300)
check('room deleted, RoomDeleted broadcast', del.status === 204 && F.count('RoomDeleted') === 1)
await api('DELETE', `/rooms/${priv.id}`, owner)

await Promise.all([A.stop(), C.stop(), D.stop(), V.stop(), E.stop(), F.stop()])
console.log(failures === 0 ? '\nALL PASSED' : `\n${failures} FAILED`)
process.exit(failures === 0 ? 0 : 1)
