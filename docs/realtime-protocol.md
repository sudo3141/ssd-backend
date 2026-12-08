# Real-time protocol (`RoomHub`)

How a client takes part in a live room: presence, collaborative editing with **Yjs**, cursors, and live
file-tree changes. The server side is `src/CodeRoom.Api/Hubs/RoomHub.cs` and
`src/CodeRoom.Infrastructure/Collaboration/CollaborativeDocumentStore.cs`.

## Connecting

```ts
import * as signalR from '@microsoft/signalr'

const connection = new signalR.HubConnectionBuilder()
  .withUrl('/hubs/room', { accessTokenFactory: () => auth.getAccessToken() })
  .withAutomaticReconnect()
  .build()
await connection.start()
```

- **Auth:** the access token goes in the `access_token` query string, because browsers cannot set headers on
  WebSockets. `accessTokenFactory` is called on every (re)connect, so an expired token is refreshed then.
  A connection stays authenticated for its whole lifetime.
- **Protocol:** JSON with camelCase names and enums as strings (`"owner"`, `"viewer"`), like the REST API.
  **Binary data (`byte[]`) is base64**: encode a `Uint8Array` before sending, decode what you receive.
- **Errors:** a refused call rejects with a message ending in `HubException: <reason>`, for example
  `Only the room's Owner and Editors can change files.` or `Room '…' was not found.`
- **After a reconnect** the server has forgotten the connection: call `JoinRoom` and `OpenFile` again.

## Client methods (client → server)

| Method | Returns | Who | Notes |
|---|---|---|---|
| `JoinRoom(roomId)` | `{ roomId, role, participants }` | anyone with access | Leaves the previous room. Private rooms: members only. Public rooms: non-members join as `viewer`. |
| `LeaveRoom()` | – | | |
| `OpenFile(fileId)` | `{ fileId, generation, content, updates[], lastSeq }` | joined | Subscribes to the file's edits and cursors; marks it as your active file. |
| `CloseFile(fileId)` | – | joined | |
| `SetActiveFile(fileId \| null)` | – | joined | Which open tab you are looking at (shown in presence). |
| `SendDocUpdate(fileId, generation, update)` | `seq` or `null` | Owner, Editor | `null` means your generation is stale: reopen the file. |
| `SendAwareness(fileId, update)` | – | anyone joined | Yjs awareness (cursor, selection, name, colour). Viewers too. |
| `CompactDoc(fileId, generation, upToSeq, state, text)` | `bool` | Owner, Editor | Answer to `RequestCompaction`. |

## Server events (server → client)

| Event | Arguments | Meaning |
|---|---|---|
| `PresenceChanged` | `participants[]` | Full list: `{ connectionId, userId, displayName, role, activeFileId }`. One entry per connection (a user with two tabs appears twice). |
| `DocUpdate` | `fileId, generation, seq, update` | Someone else's Yjs update. Apply only if `generation` equals yours. |
| `Awareness` | `fileId, connectionId, update` | Someone else's awareness update. |
| `RequestCompaction` | `fileId, generation` | Please call `CompactDoc` (see below). |
| `DocReset` | `fileId, generation` | The file was replaced from outside the editor (REST save, snapshot restore). Drop your `Y.Doc` and call `OpenFile` again. |
| `FileCreated` / `FileUpdated` | `file` | Same shape as the files in `GET /api/rooms/{id}/tree`. `FileUpdated` covers rename, move and save. |
| `FileDeleted` | `fileId` | Close the tab. |
| `FolderCreated` / `FolderUpdated` | `folder` | `FolderUpdated` covers rename and move; recompute the paths of everything inside from the parent ids. |
| `FolderDeleted` | `folderId` | The folder and everything inside it are gone. |
| `RoomUpdated` | `{ id, name, description, visibility, language }` | The Owner changed the settings. |
| `RoomDeleted` | `roomId` | Leave the room page. |

## Editing a file with Yjs

Every file is its own `Y.Doc`, with the text in `doc.getText('content')` (bind it with `y-monaco`).

```ts
const opened = await connection.invoke('OpenFile', fileId)
const doc = new Y.Doc()
const state = { generation: opened.generation, maxSeq: opened.lastSeq }

// 1. Rebuild the document from the log.
for (const u of opened.updates) Y.applyUpdate(doc, fromBase64(u), 'remote')

// 2. Send local changes (typing) to the server.
doc.on('update', async (update, origin) => {
  if (origin === 'remote') return
  const seq = await connection.invoke('SendDocUpdate', fileId, state.generation, toBase64(update))
  if (seq === null) return reopen(fileId)          // stale generation
  state.maxSeq = Math.max(state.maxSeq, seq)
})

// 3. First open of a file that has never been edited live: seed it from the stored text.
if (opened.updates.length === 0 && opened.content) {
  Y.applyUpdate(doc, seedUpdate(opened.content), 'seed')   // goes through the 'update' handler above
}

// 4. Apply the others' changes.
connection.on('DocUpdate', (id, generation, seq, update) => {
  if (id !== fileId || generation !== state.generation) return
  Y.applyUpdate(doc, fromBase64(update), 'remote')
  state.maxSeq = Math.max(state.maxSeq, seq)
})
```

### Seeding must be deterministic

Two people can open a never-edited file at the same moment and both see an empty log. If each inserted the text
normally, it would appear twice. Instead every client builds the **same** seed update: a throw-away document with
the fixed client id `0`. Yjs recognises identical updates and applies them once.

```ts
function seedUpdate(text: string): Uint8Array {
  const seed = new Y.Doc()
  seed.clientID = 0
  seed.getText('content').insert(0, text)
  return Y.encodeStateAsUpdate(seed)
}
```

### Compaction

The server stores every update. When the log gets long (200 entries), or every minute while the file is being
edited, it sends `RequestCompaction` to one editor. That client answers with its merged state and its text:

```ts
connection.on('RequestCompaction', (id, generation) => {
  if (id !== fileId || generation !== state.generation) return
  connection.invoke('CompactDoc', fileId, generation, state.maxSeq,
    toBase64(Y.encodeStateAsUpdate(doc)), doc.getText('content').toString())
})
```

`upToSeq` must be the highest seq whose update the client has applied; updates after it are kept. The server
also saves `text` as the file's content, which is what the REST API, snapshots and export read. So the stored
text lags the live document by at most about a minute while someone is typing.

### Generations

`generation` changes when a file is replaced from outside the editor (`PUT /api/rooms/{id}/files/{fileId}/content`,
and later snapshot restores). Updates carrying an old generation are refused (`SendDocUpdate` returns `null`) and
`DocReset` tells everyone to reopen, so a stale tab can never mix old edits into the new text.

## Cursors (awareness)

Use `y-protocols/awareness` per file. Put `connectionId`, `displayName` and a colour (derived from `userId`) in the
local state, send `encodeAwarenessUpdate(...)` with `SendAwareness`, and apply incoming `Awareness` events with
`applyAwarenessUpdate`. When a participant disappears from `PresenceChanged`, remove their awareness state.
