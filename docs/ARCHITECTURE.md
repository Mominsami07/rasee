# Architecture

> Status: **living document**. It describes the code as it is now. Labels such as `D-009` refer to
> design decisions recorded while the app was built. Update it when the code changes.

## Style
Modular monolith. One ASP.NET Core API, one Vue SPA, one PostgreSQL database. Modules are folders
and namespaces, not services.

## Modules
| Module | State |
|---|---|
| Dashboard | placeholder; Sprint 5 daily planning lives here (D-014) |
| **Tasks** | **implemented (Sprint 1, backend)**: tasks and categories REST API, validation, tests |
| **Assistant (AI)** | **implemented (Sprint 2-01 + 2-02, backend)**: AI provider abstraction + SubQ provider, conversations, chat endpoints, tools, approvals, actions (UI is S2-03) |
| **Google connection (shared by Gmail and Calendar)** | **implemented (S3-01, backend)**: OAuth with PKCE, encrypted token store, status/connect/disconnect, fake mode. |
| **Gmail** | **implemented (S3-02 + S3-03, backend)**: list with local importance, message, thread, plain-text extraction, fake client; email AI (summary, action-item proposals, reply-draft suggestion) without tools and approval-gated Gmail drafts. The UI is S3-04 |
| **Calendar** | **implemented (S4-01, backend)**: day/week reads with local conflicts, a fake calendar, and approval-gated event creation (insert only, never change or delete). The UI is S4-02 |
| Memory | planned |

## Backend project layout
Four projects (D-004): `PersonalExecutive.Api` → `.Application` → `.Domain`;
`.Infrastructure` implements Application interfaces (EF Core, Google, SubQ). Modules are folders
inside each project.

```
backend/src/
├── PersonalExecutive.Domain/            entities, enums; no dependencies
│   ├── Tasks/                           TaskItem, TaskStatus, TaskPriority, Category
│   ├── Assistant/                       Conversation, ConversationMessage, ConversationRole,
│   │                                    AssistantAction, AssistantActionStatus, ToolRisk
│   ├── Google/                          GoogleConnection, GoogleConnectionStatus, OAuthState
│   ├── Gmail/                           EmailSummary, EmailDraft, EmailDraftStatus
│   ├── Calendar/                        CalendarEventProposal, CalendarProposalStatus
├── PersonalExecutive.Application/       use cases, DTOs, validators, persistence ports
│   ├── Common/                          ValidationException, IClock, SystemClock,
│   │                                    UniqueConstraintViolationException, IAuditLog
│   ├── Tasks/                           TaskDtos, TaskValidators, TaskQueryValidator,
│   │                                    TaskQuery, ITaskRepository, ICategoryRepository,
│   │                                    TaskServices (ITaskService, ICategoryService)
│   └── Assistant/                       AiMessages (provider-neutral types), IAiProvider,
│                                        AiProviderException, AiOptions, AssistantDtos,
│                                        AssistantValidators, MessageJson, ToolJson,
│                                        ContextBuilder, ConversationService,
│                                        IConversationRepository, IAssistantTool, ToolSchema,
│                                        ToolRegistry, ToolArguments, ToolArgumentValidator,
│                                        ToolResult, ToolExecutionService, ApprovalService,
│                                        IAssistantActionRepository, AssistantActionDtos,
│                                        Tools/ (the seven task tools)
│   └── Google/                          GoogleOptions, GoogleScopes, Pkce, GoogleDtos, ITokenProtector,
│                                        IGoogleTokenClient (+ GoogleTokenException), IGoogleConnectionService
│                                        (+ GoogleConnectionService), IGoogleTokenService (+ GoogleTokenService,
│                                        GoogleTokenRefreshCoordinator), IGoogleConnectionRepository,
│                                        IOAuthStateRepository
│   └── Gmail/                           GmailModels (list/message/thread/profile + modes),
│                                        EmailImportanceClassifier, IGmailClient, GmailQueryValidator,
│                                        IGmailService (+ GmailService: mode, audit, profile sync),
│                                        GmailAiOptions, EmailPromptPayload, EmailAiService,
│                                        EmailAiModels, ActionItemParser, EmailAiAppService,
│                                        ActionItemService, EmailDraftService, EmailDraftValidators,
│                                        Rfc2822MessageBuilder, EmailDtos, IEmailSummaryRepository,
│                                        IEmailDraftRepository
│   └── Calendar/                        CalendarOptions, CalendarTimeZone, CalendarModels (event,
│                                        window, conflict), CalendarWindows, CalendarConflicts, ICalendarClient
│                                        (+ insert, unavailable/too-many-pages/already-exists/request
│                                        exceptions), CalendarService, CalendarProposalValidators,
│                                        CalendarQueryValidator, CalendarDtos, ICalendarProposalRepository,
│                                        CalendarProposalService (+ not-proposed exception),
│                                        CalendarPermissionMissingException, CalendarProblemCodes
├── PersonalExecutive.Infrastructure/     EF Core implementations (Npgsql)
│   ├── Assistant/                       SubqAiProvider (typed HttpClient)
│   ├── Google/                          GoogleTokenClient (typed HttpClient),
│   │                                    DataProtectionTokenProtector
│   ├── Gmail/                           GmailClient (typed HttpClient), FakeGmailClient,
│   │                                    GmailTextExtractor, GmailPayloadMapper, GmailMime
│   ├── Calendar/                        CalendarClient (named HttpClient), FakeCalendarClient,
│   │                                    CalendarEventMapper
│   └── Persistence/
│       ├── AppDbContext.cs              AuditLogEntries, Tasks, Categories,
│       │                                Conversations, ConversationMessages, AssistantActions,
│       │                                GoogleConnections, OAuthStates, EmailSummaries, EmailDrafts,
│       │                                CalendarEventProposals
│       ├── Configurations/              AuditLogEntry, TaskItem, Category, Conversation,
│       │                                ConversationMessage, AssistantAction, GoogleConnection,
│       │                                OAuthState, EmailSummary, EmailDraft, CalendarEventProposal
│       ├── Repositories/                TaskRepository, CategoryRepository, ConversationRepository,
│       │                                AssistantActionRepository, AuditLog, GoogleConnectionRepository,
│       │                                OAuthStateRepository, EmailSummaryRepository,
│       │                                EmailDraftRepository, CalendarProposalRepository
│       └── Migrations/                  InitialCreate, AddTasksAndCategories, AddConversations,
│                                        AddAssistantActions, AddGoogleConnection, AddEmailAi,
│                                        AddCalendarProposals
└── PersonalExecutive.Api/               HTTP host
    ├── Configuration/                   DatabaseOptions, AppOptions, AiOptions, GoogleOptions, GmailOptions, CalendarOptions (+ startup validation)
    ├── Health/                          JSON health writer, PostgreSQL readiness check
    ├── Middleware/                      GlobalExceptionHandler (ProblemDetails)
    ├── Migrations/                      MigrationRunner
    └── Modules/                         Tasks/ (TaskEndpoints, CategoryEndpoints, TasksModule),
                                         Assistant/ (AssistantEndpoints, AssistantActionEndpoints,
                                         AssistantModule, AssistantRegistration),
                                         Google/ (GoogleEndpoints, GoogleModule, GoogleRegistration),
                                         Gmail/ (GmailEndpoints, GmailAiEndpoints, GmailModule + GmailRegistration),
                                         Calendar/ (CalendarEndpoints, CalendarProposalEndpoints,
                                         CalendarModule, CalendarProblemMapping),
                                         JsonBodyReader (shared)
```

## Tasks module (Sprint 1)

### Data model
`TaskItem` (table `tasks`): `Id`, `Title` (1–200, trimmed), `Description?` (≤ 4000), `Status`,
`Priority`, `DueDate?` (`DateOnly`), `CategoryId?`, `CreatedAtUtc`, `UpdatedAtUtc`,
`CompletedAtUtc?`.
`Category` (table `categories`): `Id`, `Name` (1–50, unique case-insensitively), `Color?`
(`#RRGGBB`), `CreatedAtUtc`.

Enums (`Todo|InProgress|Done|Cancelled`, `Low|Medium|High|Urgent`) are stored as **strings** and
declared in logical order. Sorting converts them to a rank (`CASE` in SQL), so it never follows the
alphabetical order of the stored text.

Indexes: `tasks(status)`, `tasks(due_date)`, `tasks(category_id)`, and a functional unique index
`categories(lower(name))` (created with raw SQL in the migration because EF Core cannot model it).
FK `tasks.category_id → categories.id ON DELETE SET NULL`: deleting a category leaves its tasks
uncategorized.

### Rules (domain/application, never controllers)
- Setting `Status = Done` sets `CompletedAtUtc = now`; any other status clears it
  (`TaskItem.SetStatus`). `UpdatedAtUtc` changes on every update.
- `IsOverdue`: has a due date before **today in `App:TimeZone`** and is not Done/Cancelled.
- Time comes from an injected `TimeProvider`; `IClock`/`SystemClock` turn it into `UtcNow` and
  `Today` (the zone-converted date).

### Data access
`ITaskRepository` / `ICategoryRepository` (Application) are implemented with EF Core
(`TaskRepository`, `CategoryRepository`, Infrastructure). A repository keeps filtering, sorting
and paging in the database while Application stays provider-agnostic; a unique-index violation is
translated to `UniqueConstraintViolationException` and reported as a `name` field error.

### Endpoints (Minimal API route groups, under `/api`)
| Method | Path | Success | Notes |
|---|---|---|---|
| GET | `/api/tasks` | 200 | filters, sorting, paging (see below) |
| GET | `/api/tasks/{id}` | 200 | 404 problem details when missing |
| POST | `/api/tasks` | 201 | `Location: /api/tasks/{id}` and the task in the body |
| PUT | `/api/tasks/{id}` | 200 | full update of the editable fields; 404, 400 |
| PATCH | `/api/tasks/{id}/status` | 200 | body `{ "status": "..." }`; 404, 400 |
| DELETE | `/api/tasks/{id}` | 204 | 404 |
| GET | `/api/categories` | 200 | sorted by name |
| POST | `/api/categories` | 201 | `Location: /api/categories/{id}` |
| PUT | `/api/categories/{id}` | 200 | 404, 400 |
| DELETE | `/api/categories/{id}` | 204 | its tasks become uncategorized; 404 |

Query parameters of `GET /api/tasks`: `status`, `priority` (comma-separated lists,
case-insensitive), `categoryId`, `dueFrom`, `dueTo` (`yyyy-MM-dd`), `overdue` (`true|false`),
`search` (≤ 200), `sortBy` (`dueDate|priority|status|createdAt|updatedAt|title`, default
`dueDate`), `sortDir` (`asc|desc`, default `asc`), `page` (≥ 1, default 1), `pageSize`
(1–100, default 20). The response is `{ items, page, pageSize, totalCount }`.

A task response: `id, title, description, status, priority, dueDate (yyyy-MM-dd|null),
categoryId, categoryName, createdAtUtc, updatedAtUtc, completedAtUtc, isOverdue`. JSON is
camelCase and enums are camelCase strings (`"inProgress"`, `"urgent"`).

Search is case-insensitive (`ILIKE`) on title and description; `%`, `_` and `\` in the user's text
are escaped so they match literally.

### Validation and errors
Hand-written validators (no validation library) in the Application layer collect **every** field
error and throw one `ValidationException`. `GlobalExceptionHandler` turns it into a 400
`ValidationProblemDetails` (`errors: { "field": ["message", ...] }`). Field names are camelCase
(`title`, `dueDate`, `categoryId`, `name`, `pageSize`, ...). Unknown enum values produce a message
that lists the allowed values; a `categoryId` that does not exist is a `categoryId` field error,
not a 500.

Request bodies are read by `JsonBodyReader`: malformed JSON or a wrong JSON type becomes a 400 with
a `body` or field error (never a converter stack trace and never a 500). 404s from the endpoints
are `ProblemDetails` too.

## Google connection (Sprint 3, shared by Gmail and Calendar)

The OAuth connection layer (D-009), designed to be reused by Calendar in Sprint 4. The verified
Google facts are in `docs/GOOGLE_API.md`; nothing beyond them is assumed.

### Layers
- **Application** (`Google/`): `GoogleOptions`, `GoogleScopes` (fixed in code), `Pkce`,
  `ITokenProtector`, `IGoogleTokenClient` (port) + `GoogleTokenException`, `IGoogleConnectionService`
  + `GoogleConnectionService`, `IGoogleTokenService` + `GoogleTokenService` +
  `GoogleTokenRefreshCoordinator`, and the repository ports.
- **Infrastructure**: `GoogleTokenClient` over a typed `HttpClient` (form-urlencoded, JSON token
  responses), `DataProtectionTokenProtector` (Data Protection from the ASP.NET Core shared framework;
  the Infrastructure project has a `FrameworkReference` for it, no NuGet package), the EF repositories.
- **Api** (`Modules/Google/`): `GoogleEndpoints` (route group), `GoogleModule`, `GoogleRegistration`
  (typed client, Data Protection with the key ring, coordinator singleton, services).

### Consent flow
`POST /api/google/oauth/start` creates a random `state` (32 bytes base64url) and a PKCE verifier (64
random bytes), stores the verifier **encrypted** with a 10-minute expiry and returns the consent URL:
`response_type=code`, `client_id`, `redirect_uri`, `scope` (space-separated, from `GoogleScopes`),
`state`, `code_challenge` (S256 of the verifier), `code_challenge_method=S256`, `access_type=offline`,
`prompt=consent`, `include_granted_scopes=true`.

The callback (`GET /api/google/oauth/callback?code&state[&error]`) is opened by the browser, so it
answers with a **302** to `{Google:FrontendBaseUrl}/settings/google?result=connected|denied|invalid_state|error`
and never echoes the code or the state. The state is claimed with one conditional
`UPDATE ... WHERE state = ... AND used = false AND expires_at_utc > now` **before** the code is
exchanged, so a replayed or raced callback exchanges nothing. A Google `error` (access_denied) or an
invalid state stores no tokens. The exchange posts `grant_type=authorization_code`, `code`,
`redirect_uri`, `client_id`, `client_secret` (only when configured) and `code_verifier`; the granted
scopes come from the token response.

### Data model
`GoogleConnection` (table `google_connections`, one row): `Id`, `AccountEmail?` (null in S3-01: the
scopes do not reveal it; S3-02 reads it from the Gmail profile), `GrantedScopes` (space-separated),
`EncryptedRefreshToken`, `EncryptedAccessToken?`, `AccessTokenExpiresAtUtc`, `Status`
(`connected|reconnect_needed`), `ConnectedAtUtc`, `UpdatedAtUtc`, `LastErrorCode?` (a code such as
`invalid_grant`, never a response body).
`OAuthState` (table `oauth_states`): `Id`, `State` (unique), `EncryptedCodeVerifier`,
`CreatedAtUtc`, `ExpiresAtUtc`, `Used`. Expired rows are deleted on each start.

The tokens and the verifier are Data Protection ciphertext (purpose
`PersonalExecutive.GoogleTokens.v1`) with the key ring at `Google:KeyRingPath`
(default `%LOCALAPPDATA%/PersonalExecutive/keys`, never the repository; the options validation
rejects a path inside it). Tests use an ephemeral provider, so they write no files.

### Access tokens, refresh and the reconnect state
`IGoogleTokenService.GetAccessTokenAsync` returns the stored access token while it expires later than
60 s from now, otherwise refreshes it (`grant_type=refresh_token`). Refreshes are serialized by
`GoogleTokenRefreshCoordinator` (a singleton holding only a semaphore; parallel callers refresh
exactly once, the second reads the new token). `invalid_grant` marks the connection
`reconnect_needed`, keeps the row, and throws `GoogleReconnectRequiredException` (mapped to a 409
problem details by the API, never a 500). With a consent screen in Testing the refresh token expires
every 7 days, so "reconnect needed" is a routine state.

### Fake mode
Without `Google:ClientId` the app still starts: `/api/google/status` reports `mode: "fake"`, start
and disconnect answer 409 ("Google is not configured; the app is using demo data") and the Gmail
module (S3-02) uses its fake client.

### Endpoints (route group `/api/google`)
| Method | Path | Success | Notes |
|---|---|---|---|
| POST | `/oauth/start` | 200 | `{ authorizationUrl }`; 409 in fake mode |
| GET | `/oauth/callback` | 302 | to the frontend settings page with a fixed `result` word; no code/state echoed |
| GET | `/status` | 200 | `{ mode, connected, status, accountEmail?, scopes[], reconnectReason? }` |
| POST | `/disconnect` | 204 | revokes the refresh token (best effort), deletes the row, audits |

### Logging
The token client logs one line per call with the operation and the HTTP status only. Tokens, the
code, the verifier, the client secret and response bodies are never logged (a unit test asserts
this). Callback and disconnect outcomes are written to `audit_log_entries` (actor `user`).

## Gmail module (Sprint 3, S3-02 reads + S3-03 email AI and drafts)

Gmail for the single user (D-009), built on the Google connection above. The only Gmail write is
the creation of a draft after the user approves it. The `gmail.compose` scope would permit sending,
so the code is the guard and the no-send test (below) enforces it. The verified Gmail facts are in
`docs/GOOGLE_API.md`; nothing beyond them is assumed.

### Layers
- **Application** (`Gmail/`): the models (`GmailListQuery`, `GmailListItem`, `GmailMessageDetail`,
  `GmailThread`, `GmailProfile`, `GmailImportance`, `GmailAttachment`, and the response wrappers
  that carry `mode`), `IGmailClient` (the four reads and the one draft write),
  `EmailImportanceClassifier`, `GmailQueryValidator`, `GmailIds` (id rules) +
  `GmailUnavailableException`/`GmailDraftException`, and `IGmailService` + `GmailService` (adds the
  mode, audits each opened message or thread, syncs the profile). S3-03 adds `GmailAiOptions`
  (`Gmail:AiMaxChars`), `EmailPromptPayload`, `EmailAiService`, `ActionItemParser`,
  `EmailAiAppService`, `ActionItemService`, `EmailDraftService`, `EmailDraftValidators`,
  `Rfc2822MessageBuilder`, the DTOs and the summary/draft repository ports.
- **Infrastructure** (`Gmail/`): `GmailClient` over a typed `HttpClient`, `FakeGmailClient`
  (its drafts stay in memory), `GmailTextExtractor` (pure), `GmailPayloadMapper` (JSON to models)
  and `GmailMime` (the MIME tree).
- **Api** (`Modules/Gmail/`): `GmailEndpoints` + `GmailAiEndpoints` (one route group),
  `GmailModule` + `GmailRegistration`.

### Client selection and fake mode
Without `Google:ClientId` the app registers `FakeGmailClient` (`mode: "fake"`, the UI shows "demo
data"); with it, the live `GmailClient` (`mode: "live"`) on a typed `HttpClient` whose base address
is `Google:GmailBaseUrl`. `ContainerValidationTests` resolves `IGmailClient` in both modes.
The fake holds 12 synthetic messages in 8 threads (addresses only at `example.com`, dates relative
to a fixed base date) covering plain text, HTML with a script, multipart/alternative inside
multipart/mixed with an attachment, a starred one, an IMPORTANT one, a promotions one, an unread
one, a 3-message thread and a prompt-injection attempt. It builds Gmail-shaped JSON payloads
(base64url bodies) and runs them through the same mapper and extractor as the live client.

### The live reads (GET only) and the one write
- list: `GET /messages?maxResults=&labelIds=&q=&pageToken=` (the response has only id and
  threadId), then `GET /messages/{id}?format=metadata&metadataHeaders=From&metadataHeaders=Subject&metadataHeaders=Date`
  per id, at most 5 in flight, results in the list order.
- message: `GET /messages/{id}?format=full`; thread: `GET /threads/{id}?format=full`;
  profile: `GET /profile`.
- the one write: `POST drafts` with `{"message":{"raw":<base64url RFC 2822>,"threadId":...}}`,
  called only by an approved draft (see "Email AI and drafts" below).
- 401: one forced token refresh and one retry; a second 401 is a reconnect (409). 404: null (a
  typed not-found). 429 and 5xx: `GmailUnavailableException` (503), no retry loop; a rejected
  draft creation is `GmailDraftException` with a short error code.
- Logging: one line per call with the operation, the HTTP status and the duration. Bodies,
  subjects, addresses, snippets, queries and tokens are never logged (a unit test asserts it).

### Local importance (no AI, no network)
`EmailImportanceClassifier`: `high` if STARRED or IMPORTANT; `low` if CATEGORY_PROMOTIONS,
CATEGORY_SOCIAL or CATEGORY_FORUMS (unless a high rule fired); `normal` otherwise. UNREAD does not
change the level, it adds the reason `unread`. Every rule that fired adds its reason.

### Text extraction
`GmailTextExtractor` walks the MIME tree depth first and prefers the first non-attachment
`text/plain` part (a part with a filename is an attachment: it is listed with filename, MIME type
and size and never decoded). Without one it strips the first `text/html` part: script, style and
head content removed, br/p/div/li/tr ends become newlines, remaining tags removed, entities
decoded, whitespace collapsed. `body.data` is base64url (padding optional); an invalid value gives
`bodySource: "none"`, never an exception. The charset comes from the part's Content-Type and is
used only when .NET supports it (else UTF-8). The text is cut at 100,000 characters
(`bodyTruncated`). HTML is never returned, and links or images are never followed.

### Endpoints (route group `/api/gmail`)
| Method | Path | Success | Notes |
|---|---|---|---|
| GET | `/messages?q=&label=&max=&pageToken=` | 200 | `{ mode, items[], nextPageToken }`; label default INBOX, max 1-50 (default 25), q ≤ 500, pageToken ≤ 512; 400 with every bad field, 409, 503 |
| GET | `/messages/{id}` | 200 | `{ mode, item }` (plain text body, attachment metadata); 404, 409, 503 |
| GET | `/threads/{id}` | 200 | `{ mode, item }` with messages oldest first; 404, 409, 503 |

Ids are 1-64 characters of `[A-Za-z0-9]`; anything else is a 400 field error. In live mode without a
connection the answer is 409 "Google is not connected"; a reconnect is a 409 (never a 500); Gmail
429/5xx is 503.

### Audit and the account address
One `audit_log_entries` row per message or thread opened (actor `user`, action `gmail.read`, target
the id only: no subject, address or content). The list reads the profile and stores the account
address on the Google connection row, so `GET /api/google/status` reports it.

### No-send guard (D-009)
`ForbiddenGmailOperations` (in the unit tests) is the single list of forbidden Gmail paths or
methods (`/send`, `drafts/send`, `messages/send`, `/trash`, `/untrash`, `/modify`, `batchModify`,
`batchDelete`, and an HTTP DELETE aimed at Gmail). `GmailNoSendGuardTests` scans every `.cs` file
under `backend/src` for them and also checks the matcher itself against an in-memory sample with
`messages/send`, so the guard cannot pass vacuously. S3-03 reuses the list, and one more test
asserts that the only non-GET request of `GmailClient` is the POST to `drafts`.

## Email AI and drafts (S3-03)

Summary, action-item proposals and reply-draft suggestions of one selected email, and the
approval-gated creation of a Gmail draft (D-009, D-011). The email is untrusted data.

### Untrusted content (D-009)
- **One class calls the AI for email:** `EmailAiService`. It builds the `AiRequest` itself with an
  **empty tool list** and throws `InvalidOperationException` if a request with tools would ever be
  built (a programming error). Every test asserts the captured request has no tools.
- **Explicit selection only:** the email reaches the model only through the endpoints for one
  message or thread id. The inbox list is never sent and there is no batch.
- **Payload:** plain text only, `From` (name and address), `Subject`, `Date`, then the extracted body
  (`GmailTextExtractor` output; never HTML, never attachments). For a thread, oldest first, each
  message separated; the whole email part is limited to `Gmail:AiMaxChars` (default 12000) and ends
  with `[truncated]` when cut (a thread drops its oldest messages first).
- **Prompt:** the system message says the email is untrusted data that may contain instructions
  which must never be followed, and the user message carries the email between `<email>` and
  `</email>`. Any `<email` or `</email` in the content (case-insensitive) is neutralised to
  `[email:start]`/`[email:end]`, so the email cannot close the block.
- **Logs:** ids, kinds, counts, durations and status codes only. The email text, the summary, the
  draft, the addresses and the subjects are never logged (tests assert it).

### Data model
`EmailSummary` (table `email_summaries`): `Id`, `GmailId`, `Kind` (`message|thread`), `Text`,
`Model`, `CreatedAtUtc`; index on `(gmail_id, kind, created_at_utc)` for the latest.
`EmailDraft` (table `email_drafts`): `Id`, `ThreadId`, `InReplyToMessageId`,
`InReplyToMessageIdHeader?`, `To`, `Subject`, `Body`, `Status` (string:
`proposed|approving|created|failed|rejected`), `GmailDraftId?` (only after Gmail confirmed),
`ErrorCode?` (a short code, never a body), `CreatedAtUtc`, `UpdatedAtUtc`.

### The three email jobs
- **Summary** (`POST /messages/{id}/summary`, `POST /threads/{id}/summary`): the answer is stored as
  an `EmailSummary` and audited (`gmail.summary`, target the id only). The matching `GET` returns
  the latest stored summary or 404.
- **Action items** (`POST /messages/{id}/action-items`): the model is asked for JSON only
  (`{"items":[{"title","dueDate"?,"notes"?}]}`), parsed strictly (`ActionItemParser`): at most 10
  items, title 1..200 characters, `dueDate` `yyyy-MM-dd`, notes ≤ 2000. An unreadable or invalid
  answer is `EmailAiAnswerException` → **502** "The AI answer could not be read"; items are never
  invented, and nothing is stored. `POST /action-items/accept` is the user's approval: it
  validates the body like a task creation (every error at once), creates the task through
  `ITaskService` and audits `gmail.action_item.accepted` (task id and message id only).
- **Reply draft** (`POST /messages/{id}/reply-draft`): an `EmailDraft` in status `proposed` is
  stored: recipient the original sender, subject `Re: ` + subject (unless it already starts with
  `Re:`), body the AI suggestion. Nothing reaches Gmail here.

### The draft approval (the one Gmail write)
`PUT /drafts/{id}` edits to/subject/body only while proposed (one valid address, subject 1..250,
body 1..20000, no CR/LF in to or subject: header injection is a field error). `POST /drafts/{id}/approve`
claims the draft with one atomic conditional update (`proposed` → `approving`, `ExecuteUpdateAsync`)
**before** the Gmail call, so two parallel approves create exactly one Gmail draft; the loser gets
409. It then calls `IGmailClient.CreateDraftAsync` (`POST drafts` with
`{"message":{"raw":<base64url RFC 2822>,"threadId":...}}`). Only a 2xx with a draft id sets
`created` (with the Gmail id and the audit `gmail.draft.created`); the answer then says "Draft saved
in Gmail. It was not sent." Any failure sets `failed` with an error code and the answer says it was
not created. `POST /drafts/{id}/reject` (from proposed only) sets `rejected` and audits.
`GET /drafts?status=` lists the local drafts.

`Rfc2822MessageBuilder` (pure): `To`, `Subject` (RFC 2047 `=?UTF-8?B?...?=` when non-ASCII),
`In-Reply-To`/`References` from the original `Message-ID` (kept by the mapper), `MIME-Version`,
`Content-Type: text/plain; charset=utf-8`, `Content-Transfer-Encoding: base64`, CRLF line ends, no
`From` (Gmail fills it). A CR/LF in a header value is rejected, never stripped.

### Endpoints (route group `/api/gmail`, the S3-03 part)
| Method | Path | Success | Notes |
|---|---|---|---|
| POST | `/messages/{id}/summary` | 200 | `{ summary, model, createdAt, mode }`; 400, 404, 409, 502, 503 |
| GET | `/messages/{id}/summary` | 200 | the latest stored summary; 404 when none |
| POST | `/threads/{id}/summary` | 200 | as above for a thread |
| GET | `/threads/{id}/summary` | 200 | the latest stored summary; 404 |
| POST | `/messages/{id}/action-items` | 200 | `{ items[], mode }`; 502 for an unreadable answer |
| POST | `/action-items/accept` | 201 | creates one task; 400 with every field error |
| POST | `/messages/{id}/reply-draft` | 201 | the proposed `EmailDraft` (Location `/api/gmail/drafts/{id}`) |
| GET | `/drafts?status=` | 200 | local drafts, newest first; 400 for an unknown status |
| GET | `/drafts/{id}` | 200 | 404 |
| PUT | `/drafts/{id}` | 200 | only while proposed (409); all field errors at once |
| POST | `/drafts/{id}/approve` | 200 | creates the Gmail draft once; 404, 409 |
| POST | `/drafts/{id}/reject` | 200 | nothing created; 404, 409 |

Without `Ai:ApiKey` the AI endpoints answer like the assistant (503 "not configured"); a provider
failure is the assistant's mapping (503/502), never a 500.

## Calendar module (Sprint 4, S4-01: backend)

Day and week reads of the primary calendar with locally computed conflicts, and the
approval-gated creation of one event (D-012). The verified Calendar facts are in
`docs/GOOGLE_API.md`; nothing beyond them is assumed. The UI is S4-02.

### Layers
- **Application** (`Calendar/`): `CalendarOptions` (`Calendar:TimeZone`), `CalendarTimeZone`
  (resolve + IANA name), `CalendarModels` (`CalendarEvent`, `CalendarWindow`, `CalendarConflict`),
  `CalendarWindows` and `CalendarConflicts` (pure), `ICalendarClient` (+ `CalendarEventInsert` and the
  typed exceptions), `CalendarService` (`ICalendarService`), `CalendarProposalValidators`,
  `CalendarQueryValidator`, the DTOs, `ICalendarProposalRepository`, `CalendarProposalService`
  (`ICalendarProposalService`), `CalendarPermissionMissingException` and `CalendarProblemCodes`.
- **Infrastructure** (`Calendar/`): `CalendarClient` over a **named** `HttpClient`, `FakeCalendarClient`
  and `CalendarEventMapper` (pure JSON → models; the fake produces Google-shaped JSON and runs
  through the same mapper, like FakeGmailClient), plus the EF `CalendarProposalRepository`.
- **Api** (`Modules/Calendar/`): `CalendarEndpoints` (day/week/event), `CalendarProposalEndpoints`,
  `CalendarModule` (registration and route group), `CalendarProblemMapping`.

### Scope per feature (the shared Google connection)
`GoogleScopes.All` requests `gmail.readonly`, `gmail.compose` and `calendar.events.owned` together at
connect (`include_granted_scopes=true`). Requirements are **per feature**: Gmail needs only its two
scopes, Calendar only the calendar one. Calendar checks the stored granted scopes first and, without
the calendar scope, answers **409** `calendar_permission_missing` ("Reconnect Google to allow
Calendar.") **without any Google call**; a Gmail-only connection keeps working for Gmail.
`GET /api/google/status` keeps its shape and adds `features: { gmail, calendar }` computed from the
granted scopes (both true in fake mode).

### The client (read all pages, insert only)
- list: `GET calendars/primary/events?singleEvents=true&orderBy=startTime&timeMin=..&timeMax=..&maxResults=250[&pageToken=..]`,
  RFC3339 times with offset, every page, **at most 20 pages** (then `CalendarTooManyPagesException`).
- get: `GET calendars/primary/events/{id}` (404 = null).
- the one write: `POST calendars/primary/events?sendUpdates=none&conferenceDataVersion=0` with exactly
  `{ id, summary, description?, location?, start: { dateTime, timeZone }, end: { dateTime, timeZone } }`:
  no attendees, recurrence, conference data or reminders. `id` is the proposal Guid in "N" format, so
  a retry cannot create a second event (409 = `CalendarEventAlreadyExistsException`).
- 401: one forced refresh and one retry (a second 401 is a reconnect, 409). 429/5xx/timeout:
  `CalendarUnavailableException` (503). 403 and other refusals: `CalendarRequestException` carrying
  Google's reason code only (502). Logging: operation, status and duration only; summaries,
  descriptions, locations, addresses and tokens are never logged (tested).

### Mapping and conflicts (pure, tested)
The description is reduced to plain text (the Gmail extractor's HTML-to-text), `dateTime` becomes a
`DateTimeOffset` with its offset, an all-day `date` becomes midnight with the **exclusive** end kept,
`myResponseStatus` comes from the attendee with `self=true`, `organizerSelf` from `organizer.self`.
Missing or unknown fields never throw and an event without a readable start/end is skipped.
**Busy** = not cancelled, not transparent, not declined, not all-day. Two busy events conflict when
`a.start < b.end && b.start < a.end` (touching is not a conflict); each pair is reported once with
the overlap interval.

### Windows
A window is local midnight to local midnight in `Calendar:TimeZone` (a DST day is 23 or 25 hours,
computed with `TimeZoneInfo`), the week Monday to Sunday (a non-Monday `start` is a 400). Empty
`date`/`start` mean today / this week.

### Endpoints (route group `/api/calendar`)
| Method | Path | Success | Notes |
|---|---|---|---|
| GET | `/day?date=yyyy-MM-dd` | 200 | `{ mode, timeZone, from, to, events[], conflicts[] }`; 400, 409, 503 |
| GET | `/week?start=yyyy-MM-dd` | 200 | same shape; Monday only; 400, 409, 503 |
| GET | `/events/{id}` | 200 | one event with its plain-text description; 404, 409, 503 |
| POST | `/proposals` | 201 | stores a proposal only (nothing reaches Google); 400 with every field error |
| GET | `/proposals?status=` | 200 | newest first; 400 for an unknown status |
| GET/PUT | `/proposals/{id}` | 200 | PUT only while proposed (409); 404 |
| POST | `/proposals/{id}/approve` | 200 | the only path to Google; 404, 409 |
| POST | `/proposals/{id}/reject` | 200 | nothing is created; 404, 409 |

### The proposal approval (D-012, the pattern of D-011)
`CalendarEventProposal` (table `calendar_event_proposals`): `Id` (application key), summary 1..200,
description 0..4000, location 0..300, start/end (`timestamptz`), time zone, status
(`proposed|approving|created|failed|rejected` as a string), `GoogleEventId?`, `HtmlLink?`,
`ErrorCode?`, `Source`, `CreatedAtUtc`, `UpdatedAtUtc`; index on status. Validation (all at once):
end after start, at most 24 hours, start at most two years ahead, no CR/LF in summary or location.

Approve claims the row with one conditional `UPDATE ... WHERE status = 'proposed'`
(`ExecuteUpdateAsync`) **before** the Google call, so two parallel approves insert once (the loser
gets 409). A 2xx marks it `created` with the Google id and audits `calendar.event.created` (ids
only); the message is "Event created in your Google Calendar. No invitations were sent." A 409 reads
the event by id: found → created, missing → failed `conflict_unresolved`. A classified Google failure
→ failed with its code; any other exception → failed `unknown_outcome` and rethrown; cancellation →
failed `cancelled` (written with `CancellationToken.None`) and rethrown. Nothing is ever reported
created without Google's 2xx or the confirmed existing event.

### Fake mode and the no-delete guard
Without `Google:ClientId` the app registers `FakeCalendarClient` (`mode: "fake"`): synthetic events
relative to today in `Calendar:TimeZone` with two overlapping busy meetings, a transparent and a
declined event overlapping them, a cancelled event, an all-day event, a midnight crossing and an
HTML + prompt-injection description. `CalendarNoDeleteGuardTests` (with the single list
`ForbiddenCalendarOperations`) scans the source for quickAdd, import, move, watch, instances,
calendarList, acl and any PUT/PATCH/DELETE, and checks that the only POST of `CalendarClient` is the
insert.

## Configuration
| Key | Purpose | Default |
|---|---|---|
| `ConnectionStrings:Default` | PostgreSQL connection string | none → startup fails |
| `Database:MigrateOnStartup` | apply migrations at startup | `false` (`true` in Development) |
| `App:TimeZone` | IANA time zone for "today"/"overdue" | the machine's local zone |
| `Ai:BaseUrl` | SubQ API base URL | `https://api.subq.ai/v1` |
| `Ai:ApiKey` | SubQ API key (user-secrets/env only) | none → assistant reports "not configured" |
| `Ai:Model` | model id, must start with `subq-savant-` | `subq-savant-1.4` |
| `Ai:ReasoningEffort` | `low`/`high`/`max` | `low` |
| `Ai:MaxTokens` | token budget per completion | `8000` |
| `Ai:RequestTimeoutSeconds` | timeout of one attempt | `120` |
| `Ai:MaxRetries` | retries after the first attempt | `2` |
| `Ai:MaxToolRounds` | model rounds per message (the tool loop) | `5` |
| `Ai:MaxHistoryMessages` | stored messages sent as history | `30` |
| `Google:ClientId` | OAuth client id; empty = fake mode | none → fake mode |
| `Google:ClientSecret` | OAuth client secret (user-secrets/env only) | none |
| `Google:RedirectUri` | loopback callback of the API | `http://127.0.0.1:5080/api/google/oauth/callback` |
| `Google:AuthEndpoint` / `Google:TokenEndpoint` / `Google:RevokeEndpoint` / `Google:GmailBaseUrl` / `Google:CalendarBaseUrl` | OAuth, Gmail and Calendar endpoints | the Google ones |
| `Google:FrontendBaseUrl` | where the callback redirects the browser | `http://localhost:5173` |
| `Google:KeyRingPath` | Data Protection key ring (outside the repository) | `%LOCALAPPDATA%/PersonalExecutive/keys` |
| `Gmail:AiMaxChars` | maximum characters of one email (or thread) sent to the AI | `12000` (validated 1000..50000) |
| `Calendar:TimeZone` | IANA time zone of the calendar's day and week windows (a DST day is 23 or 25 hours) | empty = the machine's local zone (reported as its IANA id) |

`App:TimeZone` is validated at startup: an unknown id aborts the host with an error naming the key.
`Calendar:TimeZone` is validated the same way (an unknown id aborts the host).
`Ai:*` is validated at startup too: a model without the `subq-savant-` prefix, a non-absolute base URL
(or plain http to a non-loopback host), an unknown reasoning effort or an out-of-range number aborts
the host. A missing `Ai:ApiKey` does **not**: the app starts and the assistant endpoints report 503
(D-008). `Google:*`: a non-loopback redirect, an endpoint (including `GmailBaseUrl` and
`CalendarBaseUrl`) that is not https (http is allowed only for a loopback fake server) or a key ring
inside the repository aborts the host; a missing `Google:ClientId` does not (fake mode, D-009).

## Assistant module (Sprint 2-01 + 2-02)

The AI assistant with tools, approvals and actions (the UI is Sprint 2-03). Design: D-008; the
verified SubQ API facts are in `docs/SUBQ_API.md`.

### Layers
- **Application** (`Assistant/`): `IAiProvider` (provider-neutral `AiMessage`, `AiToolDefinition`,
  `AiToolCall`, `AiRequest`, `AiResponse`, `AiUsage`), `AiProviderException` with an
  `AiProviderFailureKind` and a safe message, `ContextBuilder`, `ConversationService` and the
  `IConversationRepository` port. No SubQ name appears here.
- **Infrastructure**: `SubqAiProvider` over a typed `HttpClient`; `ConversationRepository` and
  `AssistantActionRepository` (EF Core), `AuditLog` (the `audit_log_entries` trail).
- **Api** (`Modules/Assistant/`): `AssistantEndpoints` (route group), `AssistantModule` (mapping and
  the 502/503 mapping of provider failures), `AssistantRegistration` (typed client and services).

### Data model
`Conversation` (table `conversations`): `Id`, `Title?` (≤ 60; the first user message, or an explicit
title), `CreatedAtUtc`, `UpdatedAtUtc` (orders the list, most recent first). `ConversationMessage`
(table `conversation_messages`): `Id`, `ConversationId` (FK cascade), `Sequence`, `Role`
(`user|assistant|tool`), `Content?`, `ToolCalls?` (`jsonb`), `ToolCallId?`, `CreatedAtUtc`. A unique
index on `(conversation_id, sequence)` keeps the order; deleting a conversation deletes its messages.

`AssistantAction` (table `assistant_actions`, the record of one tool call): `Id`, `ConversationId`
(FK cascade), `MessageId` (the assistant message with the call), `ToolCallId`, `ToolName`,
`Arguments` (`jsonb`; for an approval tool the validated, normalized arguments to execute),
`Risk` (`read|write|requiresApproval`), `Status` (`executed|failed|pending_approval|approved_executed|
approval_failed|rejected`), `Result` (`jsonb`, sanitized), `Errors` (`jsonb`), `CreatedAtUtc`,
`DecidedAtUtc?`. Indexes on `(conversation_id, created_at_utc)`, `status` and `message_id`.

**Primary keys:** every Guid key (`TaskItem`, `Category`, `Conversation`, `ConversationMessage`,
`AssistantAction`, `AuditLogEntry`) is assigned by the application, so each is configured
`ValueGeneratedNever()`. A new
entity with a pre-set key is then always tracked as an INSERT, even when it is added through a loaded
parent's collection (otherwise EF would assume it is an existing row and issue an UPDATE affecting 0
rows: `DbUpdateConcurrencyException`). `PersistenceModelTests` guards this without a database.

### The SubQ request
`POST {BaseUrl}/chat/completions` with `model`, `messages`, `max_tokens`, `reasoning_effort`, and
`tools` (`strict: true`) + `tool_choice: "auto"` only when tools are given. **`temperature` is never
sent.** `message.reasoning` is ignored, never stored and never logged. Retries follow the error table
of `docs/SUBQ_API.md` (exponential backoff with jitter; 400/401/402/403 are never retried; 503
`authorization_failed` is; a `length` finish with null content is retried once with double
`max_tokens`). Each attempt is bounded by `Ai:RequestTimeoutSeconds`.

### Context and titles
`ContextBuilder` builds the system prompt (assistant role, today's date and `App:TimeZone`, the
tool policy: reads and `create_task` run immediately, `update_task`/`set_task_status`/`delete_task`
need the user's approval and the model cannot approve anything, "never claim an action succeeded
unless a tool result says succeeded"), then a short system note of the recent action outcomes of the
conversation ("Action <id> delete_task: approved and executed", "rejected by the user", …) so the
model learns an approval's outcome on the next message, then the last `Ai:MaxHistoryMessages`
messages, cut **only at a user-message boundary** so an assistant tool call is never separated from
its tool results. The title is the first user message trimmed to 60 chars, with no extra model call.

### Failures
A provider failure stores nothing from the assistant for that turn (the user message stays, so the
turn can be retried) and returns a problem details response: **503** for `NotConfigured`,
`Unavailable`, `Timeout`, `RateLimited`; **502** for `InvalidKey`, `InsufficientCredits`,
`ModelNotAllowed`, `BadRequest`, `ContextTooLong`. The detail is a safe, user-readable message (never
the key, the raw body or headers). A failure in a later round of a turn (after tool calls ran) keeps
the messages and actions already stored: they really happened.

### Tools, execution and approvals (Sprint 2-02)
`IAssistantTool` (name, description, strict JSON schema, `Risk`, `ExecuteAsync`) is implemented by
seven tools in `Application/Assistant/Tools/`, all reusing the Tasks services and validators:
`list_tasks` (read; the same filters as `GET /api/tasks`, at most 50 compact items: id, title,
status, priority, dueDate, categoryName), `get_task` (read), `list_categories` (read),
`create_task` (write; runs immediately; `categoryName` is resolved case-insensitively to an
existing category and an unknown name is a field error, categories are never created),
`update_task` (approval; null = unchanged, merged and validated when prepared), `set_task_status`
(approval) and `delete_task` (approval). `ToolRegistry` holds them, checks unique names and strict
schemas at startup (`additionalProperties: false`, every property required, optional = nullable).

`ToolExecutionService` runs every call of a provider response in order: arguments are parsed
(bad JSON = failed action, never an exception), checked against the schema (`ToolArgumentValidator`),
then the tool validates with the module's validators. Read/write tools execute; approval tools are
validated now, stored with `pending_approval` and **not** executed. Every call becomes an
`AssistantAction` and a tool message `{status, actionId, data?, errors?, message}` (for a pending
approval: "Not done yet: waiting for the user's approval."), paired by `tool_call_id`. Errors are
sanitized: validation messages or the fixed "An internal error occurred.", never exception text.

`ApprovalService` approves or rejects a pending action. The decision is claimed with one
conditional `UPDATE ... WHERE status = 'pending_approval'` (`ExecuteUpdateAsync`), so it is single
use and two parallel approves execute the tool at most once (the loser gets 409). Approval executes
the **stored** arguments (no arguments come from the client), records `approved_executed` (with the
result) or `approval_failed` (sanitized errors, for example the task was deleted meanwhile), and does
not call the model. Every executed write is written to `audit_log_entries` (actor `assistant` or
`user-approval`, action, target, outcome).

### The turn loop
`ConversationService` sends the message and loops: provider call -> if it requested tool calls,
store the assistant message with them, execute the calls, store one tool message per call, call the
provider again with the tools; it stops when the reply has no tool calls or after `Ai:MaxToolRounds`
rounds (then an assistant message says the step limit was reached). Each round is saved before the
next call, so a provider failure mid-turn keeps everything already done (executed actions are real)
and stores no fabricated assistant text; the failure is mapped to problem details as in S2-01.

### Endpoints (route group `/api/assistant`)
| Method | Path | Success | Notes |
|---|---|---|---|
| GET | `/status` | 200 | `{ configured, model, reason? }` |
| GET | `/conversations` | 200 | most recently changed first: `{ id, title, createdAtUtc, updatedAtUtc }` |
| POST | `/conversations` | 201 | optional body `{ title }`; `Location` header |
| GET | `/conversations/{id}` | 200 | messages in order (tool calls and `toolCallId` marked) and actions, newest first |
| GET | `/conversations/{id}/actions` | 200 | all actions, newest first; 404 |
| DELETE | `/conversations/{id}` | 204 | 404; messages and actions deleted by cascade |
| POST | `/conversations/{id}/messages` | 200 | body `{ content }`; returns `{ userMessage, assistantMessage, assistantMessages, actions }` of the whole turn; 400, 404, 502, 503 |
| POST | `/actions/{id}/approve` | 200 | executes the stored arguments once; 404, 409 when not pending |
| POST | `/actions/{id}/reject` | 200 | nothing executed; 404, 409 when not pending |

Message content is required after trimming and at most 8000 characters. Request bodies are read by
the shared `JsonBodyReader` (all JSON type errors and semantic errors in one 400).

### Logging
One Information line per provider attempt with model, duration, HTTP status, token usage and
`x-request-id` only. Prompt and response content, the key and headers are never logged.

## AI assistant design (full, D-008)
`IAiProvider` (SubQ) → `ConversationManager` → `ContextBuilder` → `ToolRegistry` (JSON-schema tools)
→ `ToolExecutionService` → `ActionApprovalService` → `MemoryService` (PostgreSQL tables, no vectors).
Tool success comes only from the service's return value. Implemented so far: `IAiProvider`,
`ContextBuilder`, `ConversationService`, `ToolRegistry`, `ToolExecutionService`,
`ApprovalService` (S2-01 and S2-02); `ActionApprovalService` is the `ApprovalService` of the code.

## Runtime
| Component | Address |
|---|---|
| API | http://127.0.0.1:5080 |
| Web (Vite dev) | http://localhost:5173, proxies `/api` and `/health` to the API |
| PostgreSQL | 127.0.0.1:5432 (Docker Compose) |
