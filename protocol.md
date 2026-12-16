# uchat protocol

This describes what the server and client do on the `feature/server-text-messages` code (Day 4). Change this file first when the protocol changes.

## Transport

- One TCP connection per client, wrapped in TLS 1.2 or 1.3 (`SslStream`) before any frame is sent.
- The server creates a self-signed certificate on first run and saves `uchat-server.pfx` and `uchat-server.cer` next to the server binary. The client pins it: it loads `uchat-server.cer` from next to the client binary and accepts only that exact certificate.
- Each frame is a 4-byte big-endian length, then that many bytes of UTF-8 JSON. Max 64 KB.
- Every frame is an envelope: `{ "type": "...", "requestId": "...", "payload": ... }`.
- JSON names are camelCase. Times are Unix seconds (UTC).

## Rules

- Every request except `register` and `login` needs a logged-in connection, otherwise `error` `{ "code": "unauthorized" }`.
- A reply has the same `requestId` as its request, with type `ok` or `error`. An `error` payload is `{ "code": "..." }`.
- A **push** is a frame the server sends without being asked. Its `requestId` is `""`.
- `sequence` is one global counter. Every change gets the next number: create, edit or delete. History "after N" returns every change with `sequence > N`.

## Requests

| `type` | `payload` | `ok` payload |
|---|---|---|
| `register` | `{ "username", "password" }` (password 6+) | `{ "userId" }` |
| `login` | `{ "username", "password" }` | `{ "userId" }` |
| `search_users` | `{ "query" }` | `{ "users": [ { "userId", "username" } ] }` (leaves out yourself) |
| `list_conversations` | `null` | `{ "conversations": [ { "conversationId", "title" } ] }`, newest first |
| `open_conversation` | `{ "userId" }` | `{ "conversationId", "title" }`. Finds or creates the 1:1 conversation. |
| `send_message` | `{ "conversationId", "text" }` | Message |
| `edit_message` | `{ "conversationId", "messageId", "text" }` | Change |
| `delete_message` | `{ "conversationId", "messageId" }` | Change |
| `history` | `{ "conversationId", "afterSequence" }` | `{ "changes": [ Change, ... ] }`, sorted by `sequence` |

Only the author can edit or delete (`unauthorized` otherwise).

**Message**

```json
{ "id": 1, "sequence": 1, "conversationId": 1, "senderId": 1, "text": "hi", "createdAt": 1797432443 }
```

**Change**

```json
{ "id": 2, "sequence": 2, "conversationId": 1, "messageId": 1,
  "changeType": "edit", "actorId": 1, "text": "hi (edited)", "createdAt": 1797432450 }
```

`changeType` is `create`, `edit` or `delete`. `text` is `null` for `delete`. To rebuild a chat, apply the changes in order: `create` adds a message, `edit` replaces its text, `delete` marks it deleted.

## Pushes

| `type` | `payload` | Sent to |
|---|---|---|
| `new_message` | Message | Every online member except the sender, who gets the `ok` reply instead |
| `message_changed` | Change | Every online member, including the author's own connections |

The client skips any change whose `sequence` it has already applied, so an `ok` reply and a push for the same change show only once.

## Reconnect (client)

When the connection drops after login, the client shows a banner and retries after 1, 2, 4, 8, 16, then every 30 s. Once connected it sends `login` again, then `history` with the last `sequence` it has for the open chat (or `list_conversations` on the chat list). The server needs nothing extra.

## Error codes

`unauthorized`, `bad_request`, `invalid_credentials`, `username_taken`, `message_not_found`, `message_already_deleted`, `unknown_type`.
