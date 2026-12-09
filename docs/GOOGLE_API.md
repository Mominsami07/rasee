# Google OAuth and Gmail API: facts for this project

Source: official Google documentation, read on 2026-12-08 (URLs per section). **Status: docs-verified, NOT live-verified.**
Live verification needs your own OAuth client. Anything not listed here is unknown: do not guess it.
Tests and fixtures are **synthetic**: never use a real mailbox for test data or response shapes.

## OAuth client and flow (Desktop app client, PKCE)
Source: https://developers.google.com/identity/protocols/oauth2/native-app
- Client type: **Desktop app**. "Desktop apps are public clients and cannot keep secrets confidential." `client_secret`
  is "Optional" in the token request. We still keep it in user-secrets, never in the repo.
- Redirect: a loopback address, `http://127.0.0.1:port` (or `[::1]`). "It is also possible to use localhost in place of
  the loopback IP, but this configuration may cause issues with client firewalls." **Ours:**
  `http://127.0.0.1:5080/api/google/oauth/callback` (the API itself; Kestrel binds 127.0.0.1 only).
  Whether the port must be registered for desktop clients is **not stated**; confirm during D-005 setup.
- PKCE: "Always use PKCE." Use `code_challenge_method=S256`, where the challenge is
  `BASE64URL-ENCODE(SHA256(ASCII(code_verifier)))`. Plain is the default if omitted, so always send S256.
- Also send a random `state`, store it server-side with the verifier, accept it once, and let it expire after 10 minutes.
- Authorization endpoint: `https://accounts.google.com/o/oauth2/v2/auth`. Token endpoint: `https://oauth2.googleapis.com/token`.
- `access_type=offline` and `prompt=consent`: request them so a refresh token is issued. "Refresh tokens are always
  returned for installed applications" per the native-app page; offline and consent are defined on the web-server page.
- Revocation: `https://oauth2.googleapis.com/revoke` with the token as a parameter (POST). 200 means success, 400 an
  error. Revocation removes the project's grants for that user.

## Refresh token lifetime (affects the UI)
Source: https://developers.google.com/identity/protocols/oauth2
- A consent screen in **"Testing"** status with an external user type gets refresh tokens that **expire in 7 days**.
  Ours will be in Testing, so **"Reconnect needed" is a normal, routine state**, not an error.
- Other causes of an invalid refresh token: revoked by the user; unused for 6 months; a password change (for tokens with
  Gmail scopes); more than 100 refresh tokens per account per client; admin policy.
- An invalid refresh token (token endpoint `invalid_grant`) means: mark the connection "reconnect needed" and keep the
  stored metadata. Never return a 500 for it.

## Scopes (the minimum for our features)
Source: https://developers.google.com/workspace/gmail/api/auth/scopes and the method pages below.
| Scope | Description (quoted) | Class | Why we need it |
|---|---|---|---|
| `https://www.googleapis.com/auth/gmail.readonly` | "View your email messages and settings." | Restricted | list/get messages and threads |
| `https://www.googleapis.com/auth/gmail.compose` | "Manage drafts and send emails." | Restricted | drafts.create |
- **`gmail.compose` also permits sending.** `users.messages.send` and `users.drafts.send` both list it. The scope
  cannot prevent sending, so **our code is the only guard**: no send endpoint may exist anywhere in the code, and a
  guard test enforces that.
- Request the scopes incrementally if practical (readonly at connect, compose when the first draft is approved). Otherwise
  request both at connect; that is acceptable for one user.

## Gmail REST endpoints we use (base `https://gmail.googleapis.com/gmail/v1/users/me`)
- `GET /messages`: params `q` (Gmail search syntax), `labelIds` (must match all), `maxResults` (default 100, max 500),
  `pageToken`, `includeSpamTrash`. Response: `messages[]` with **only `id` and `threadId`**, plus `nextPageToken` and
  `resultSizeEstimate`. Source: .../users.messages/list
- `GET /messages/{id}?format=metadata&metadataHeaders=From&metadataHeaders=Subject&metadataHeaders=Date`: the list
  view. `format` values: `minimal` (ids and labels), `metadata` (ids, labels and headers), `full` (parsed `payload`),
  `raw` (whole message, base64url). Source: .../rest/v1/Format
- `GET /threads/{id}?format=full`: a thread with its messages. Source: .../users.threads/get
- `POST /drafts` with body `{ "message": { "raw": "<base64url RFC 2822>" } }` (optionally `threadId` on the message
  for a reply). Requires `gmail.compose` or `gmail.modify` or `mail.google.com`. Source: .../users.drafts/create and
  .../users.messages (Message.raw: "The entire email message in an RFC 2822 formatted and base64url encoded string").
- **Forbidden in this project:** `POST /messages/send`, `POST /drafts/send`, and any modify, trash or delete endpoint.

## Message resource (fields we read)
Source: https://developers.google.com/workspace/gmail/api/reference/rest/v1/users.messages
- `id`, `threadId`, `labelIds[]` (system labels such as `INBOX`, `UNREAD`, `IMPORTANT`, `STARRED`), `snippet`,
  `internalDate` (string, epoch ms), `sizeEstimate`, `payload` (MessagePart).
- MessagePart: `partId`, `mimeType`, `filename` (only for attachments), `headers[]` (`name`/`value`), `body`,
  `parts[]` (child parts, nested multipart).
- `body` fields (`size`, `data`, `attachmentId`) and the encoding of `body.data` are **not stated on the pages read**.
  Treat `data` as base64url (the encoding Gmail uses for `raw`), decode defensively (accept padding or none), and
  verify live at D-005.

## Google Calendar API v3 (Sprint 4; pages read 2026-12-08: events/list, events/insert, events resource, auth)
Base `https://www.googleapis.com/calendar/v3`. We use the primary calendar only (`calendarId` = `primary`).

**Scope:** `https://www.googleapis.com/auth/calendar.events.owned`: "See, create, change, and delete events on Google
calendars you own." It is the narrowest scope accepted by both events.list and events.insert (list also accepts the
read-only scopes; insert accepts only `calendar`, `calendar.events`, `calendar.app.created`, `calendar.events.owned`).
Checked on 2026-12-08: an authorization URL with gmail.readonly + gmail.compose + calendar.events.owned for our client
goes to the Google sign-in page (a made-up scope goes to an `invalid_scope` error), so the scope is accepted. Verified live the same day: consent granted it and events.list on primary returned 200. The scope
itself also allows change and delete: our code never does either (guard test).

**events.list:** `GET /calendars/primary/events`. Params: `timeMin` = lower bound (exclusive) for an event's END time;
`timeMax` = upper bound (exclusive) for an event's START time; both RFC3339 with a mandatory offset (`...Z` or
`+01:00`), `timeMin` < `timeMax`. So [timeMin, timeMax] is already an overlap query. `singleEvents=true` expands
recurring events into instances; `orderBy=startTime` is only allowed with `singleEvents=true`. `maxResults` default
250, max 2500. `pageToken`; response `nextPageToken` is omitted on the last page. `timeZone` sets the response time
zone (default: the calendar's). `showDeleted` default false. Response: `timeZone`, `items[]`, `nextPageToken`.

**events.insert:** `POST /calendars/primary/events`. Required body properties: `start`, `end`. Query
`sendUpdates`: `all` | `externalOnly` (default) | `none`; we always send `none` and never add attendees, so no one is
notified. `conferenceDataVersion` 0 (default) ignores conference data; we send 0. Optional client-chosen `id`: 5 to
1024 characters from base32hex (0-9, a-v). A Guid in "N" format (32 lowercase hex) fits, which makes the insert
idempotent: a retry with the same id cannot create a second event (expected 409; not verified live).

**Event resource (fields we read):** `id`, `status` (`confirmed` default, `tentative`, `cancelled`), `summary`,
`description` (may contain HTML), `location`, `start`/`end` (`date` "yyyy-mm-dd" for all-day, end exclusive; or
`dateTime` RFC3339, offset required unless `timeZone` is given), `attendees[]` (`email`, `responseStatus`:
`needsAction`|`declined`|`tentative`|`accepted`, `self`), `organizer` (`email`, `self`), `htmlLink`,
`transparency` (`opaque` default = busy, `transparent` = available), `eventType` (`default`, `outOfOffice`,
`focusTime`, `workingLocation`, `birthday`, `fromGmail`).

**Errors:** only `410 GONE` (expired syncToken; we do not use sync tokens) is documented on these pages. Rate-limit
and bad-range error bodies are not documented there: map them like Gmail (429/5xx -> 503, 401 -> one refresh then retry,
403 -> problem with the reason code only).

## Not verified (must be checked live)
Quotas and rate limits (not on the pages read); the exact `invalid_grant` body; port handling for desktop loopback
redirects; the `body.data` encoding; error body shapes from gmail.googleapis.com.
Calendar: the 409 on a duplicate client-chosen event id; error bodies; whether the Calendar API is enabled in the
user's Cloud project (a 403 accessNotConfigured until it is).
