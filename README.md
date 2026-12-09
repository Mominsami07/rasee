# Rasee: a private AI personal assistant

Rasee is a personal assistant that runs on your own computer. It keeps your tasks, reads your Gmail and
Google Calendar, plans your day with AI, and remembers what you tell it. It never sends, books or changes
anything without your approval.

![Rasee dashboard](docs/screenshots/dashboard.png)

## What it does

- **Tasks:** quick capture, categories, due dates, overdue and in-progress views.
- **AI assistant:** ask in plain words. It finds and creates tasks, and every change waits for your approval.
- **Daily plan:** turns your tasks and free time into a plan, and shows the assumptions behind it.
- **Gmail:** inbox sorted by importance; summaries, action items and reply drafts only when you ask.
  Drafts are saved to Gmail and never sent automatically.
- **Google Calendar:** day and week views, conflicts, and new events only after you confirm.
- **Memory:** it remembers facts you ask it to keep, and you can see and delete them.
- **Safety:** email and calendar text is treated as data, never as instructions to the AI.
- **Three themes:** Periwinkle, Warm and Dark.

| | |
|---|---|
| ![AI daily plan](docs/screenshots/ai-daily-plan.png) | ![Assistant change waiting for approval](docs/screenshots/assistant-approval.png) |
| ![Inbox: a suspicious email shown safely](docs/screenshots/inbox-injection-shown-safely.png) | ![Reply draft](docs/screenshots/email-reply-draft.png) |
| ![Calendar week view](docs/screenshots/calendar-week.png) | ![Dark theme](docs/screenshots/theme-dark.png) |

## How it is built

- **Backend:** ASP.NET Core on .NET 10, EF Core, PostgreSQL.
- **Frontend:** Vue 3, TypeScript, Vite, Tailwind CSS.
- **AI:** any OpenAI-compatible chat completions API; SubQ by default.
- **Tests:** 709 backend unit tests, 120 database tests and 892 frontend tests.

Read more: [Architecture](docs/ARCHITECTURE.md) · [Security](docs/SECURITY.md) ·
[Google API notes](docs/GOOGLE_API.md) · [SubQ API notes](docs/SUBQ_API.md)

## Quick start (demo mode, no keys)

This is the shortest path to a running app. It needs no Google client id and no AI key: mail and
calendar show synthetic demo data, and the AI features stay disabled until you add a key (see
[Add your AI key](#add-your-ai-key)).

1. **Create `.env` and set a password:**
   ```bash
   cp .env.example .env
   ```
   Edit `.env` and change `POSTGRES_PASSWORD` to a real password (PowerShell users: see the
   [One-time setup](#one-time-setup) for `Copy-Item`).
2. **Start PostgreSQL:**
   ```bash
   docker compose up -d
   ```
3. **Give the API its connection string**, exactly as in step 4 of the
   [One-time setup](#one-time-setup) (the `dotnet user-secrets set "ConnectionStrings:Default" ...`
   command, with the same password as in `.env`).
4. **Run the API:**
   ```bash
   dotnet run --project backend/src/PersonalExecutive.Api
   ```
5. **Run the frontend** (in another terminal):
   ```bash
   cd frontend
   npm install
   npm run dev
   ```
6. Open **http://localhost:5173**.

Demo mode uses synthetic mail and calendar data. The AI features (assistant chat, email summaries,
daily planning) need an AI key: see [Add your AI key](#add-your-ai-key) below. To use your real
mail and calendar, see [Connect your own Google account](#connect-your-own-google-account).

## Add your AI key

The AI provider key is never committed. Set it with user-secrets:
```powershell
dotnet user-secrets set "Ai:ApiKey" "<your key>" --project backend/src/PersonalExecutive.Api
```
`Ai:BaseUrl` and `Ai:Model` can be changed the same way if you use another OpenAI-compatible
provider (defaults: `https://api.subq.ai/v1` and the SubQ model in
`backend/src/PersonalExecutive.Api/appsettings.json`).

> Tested with SubQ. Other OpenAI-compatible providers are untested.

## Connect your own Google account

Each user brings their own Google Cloud project, so no shared credentials exist and nothing is
sent without approval. In demo mode (no client id) the Gmail and Calendar screens show synthetic
data instead.

1. Create your own project in the [Google Cloud console](https://console.cloud.google.com/).
2. Enable the **Gmail API** and the **Google Calendar API** for that project.
3. Create an OAuth consent screen (External, testing) and add yourself as a **test user**.
4. Create an OAuth client of type **Desktop app**, then set the credentials with user-secrets:
   ```powershell
   dotnet user-secrets set "Google:ClientId" "<your client id>" --project backend/src/PersonalExecutive.Api
   dotnet user-secrets set "Google:ClientSecret" "<your client secret>" --project backend/src/PersonalExecutive.Api
   ```
5. Restart the API and connect from the Google settings page in the app (`/settings/google`).

The remaining Google settings (redirect URI, frontend base URL, key ring path, endpoints) are
listed in [Configuration](#configuration); the OAuth flow is described in
[docs/GOOGLE_API.md](docs/GOOGLE_API.md).

## Prerequisites
| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0 | All backend projects target `net10.0` (`backend/Directory.Build.props`). |
| Node.js | 22.14+ or 24+ | Required by the locked frontend dependencies (`frontend/package-lock.json`). |
| npm | Ships with Node.js | Only `npm install` / `npm run` are used. |
| Docker + Docker Compose | Current Docker Desktop / Compose v2 | Runs PostgreSQL 17. |
| PostgreSQL | — | Not installed directly: it runs in Docker (`docker-compose.yml`). |

## One-time setup
Run everything from the repository root unless a step says otherwise.

1. **Create `.env`** (read by `docker-compose.yml`) from the committed example, and set a real
   password.

   PowerShell:
   ```powershell
   Copy-Item .env.example .env
   ```

   bash:
   ```bash
   cp .env.example .env
   ```

   Then edit `.env` and change `POSTGRES_PASSWORD=change-me` to a real password. Keep
   `POSTGRES_USER`, `POSTGRES_DB` and `POSTGRES_PORT` (defaults: `personal_executive`,
   `personal_executive`, `5432`) unless you need a different port.

2. **Start PostgreSQL** (loopback only, `127.0.0.1:${POSTGRES_PORT}`):
   ```powershell
   docker compose up -d
   ```
   Check it is healthy with `docker compose ps` (the container has a `pg_isready` healthcheck).

3. **Restore the local .NET tools** (the repo pins `dotnet-ef` 10.x in
   `.config/dotnet-tools.json`):
   ```powershell
   dotnet tool restore
   ```

4. **Give the API its connection string** with user-secrets (the Api project has a
   `UserSecretsId`). Use the same host, port, database, user and password as `.env`:
   ```powershell
   dotnet user-secrets set "ConnectionStrings:Default" "Host=127.0.0.1;Port=5432;Database=personal_executive;Username=personal_executive;Password=<the password from .env>" --project backend/src/PersonalExecutive.Api
   ```
   (If you changed `POSTGRES_PORT`, `POSTGRES_USER`, `POSTGRES_DB` or the password in `.env`, put
   the same values here.)

5. **Install the frontend packages**:
   ```powershell
   cd frontend
   npm install
   ```

## Run

### API
```powershell
dotnet run --project backend/src/PersonalExecutive.Api
```
- Runs in `Development` (the `http` launch profile in
  `backend/src/PersonalExecutive.Api/Properties/launchSettings.json`).
- URL: **http://127.0.0.1:5080** (loopback only; the API never binds to `0.0.0.0`).
- In Development, `Database:MigrateOnStartup` is `true` (`appsettings.Development.json`), so
  pending EF Core migrations are applied at startup and the log says which ones. Outside
  Development the default is `false` and migrations are not applied automatically.
- Swagger UI: **http://127.0.0.1:5080/swagger** (Development only) · OpenAPI document:
  `http://127.0.0.1:5080/swagger/v1/swagger.json`.
- Health:
  - `GET http://127.0.0.1:5080/health/live` → `200` while the process is up (no database access).
  - `GET http://127.0.0.1:5080/health/ready` → `200` when PostgreSQL is reachable, `503` when it
    is not (JSON body with a `postgres` check).
  - Other HTTP methods get `405`; only GET and HEAD are allowed.

### Frontend
```powershell
cd frontend
npm run dev
```
- URL: **http://localhost:5173** (Vite, `strictPort`).
- Vite proxies `/api` and `/health` to the API at `http://127.0.0.1:5080`
  (`frontend/vite.config.ts`), so start the API too if you want the status page to show
  "Healthy".

## Applying migrations manually
`MigrateOnStartup` is `false` outside Development (and can be forced off with
`Database__MigrateOnStartup=false`). Apply migrations with the local `dotnet-ef` tool:
```powershell
dotnet ef database update --project backend/src/PersonalExecutive.Infrastructure --startup-project backend/src/PersonalExecutive.Api
```
Useful variants (same `--project`/`--startup-project`):
```powershell
dotnet ef migrations list --project backend/src/PersonalExecutive.Infrastructure --startup-project backend/src/PersonalExecutive.Api
dotnet ef migrations add <Name> --project backend/src/PersonalExecutive.Infrastructure --startup-project backend/src/PersonalExecutive.Api
```
`dotnet ef` uses the design-time factory in
`backend/src/PersonalExecutive.Infrastructure/Persistence/DesignTimeDbContextFactory.cs`, so
listing/adding migrations needs no running database; `database update` needs the database and
`ConnectionStrings:Default` (at design time it is read from the `ConnectionStrings__Default`
environment variable first, then from the API project's user-secrets, otherwise a local placeholder
is used).

## Tests

### Backend
```powershell
dotnet test backend/PersonalExecutive.sln
```
Database-dependent integration tests are skipped unless `TEST_DATABASE_CONNECTION` is set. To
run them, point it at the Compose PostgreSQL (any database on that server works, e.g.
`postgres`) and run the tests again:

PowerShell:
```powershell
$env:TEST_DATABASE_CONNECTION = "Host=127.0.0.1;Port=5432;Database=postgres;Username=personal_executive;Password=<password>"
dotnet test backend/PersonalExecutive.sln
```

bash:
```bash
TEST_DATABASE_CONNECTION="Host=127.0.0.1;Port=5432;Database=postgres;Username=personal_executive;Password=<password>" dotnet test backend/PersonalExecutive.sln
```

What the tests do with it (`TestDatabase`): they connect to the **`postgres` maintenance
database** of that server, create a throwaway database per test
(`personal_executive_test_<guid>`), run against it, and drop it afterwards
(`DROP DATABASE ... WITH (FORCE)`). The configured `Database` is ignored, so the user in the
connection string needs **CREATE DATABASE** rights. The Compose superuser has them.

### Frontend
```powershell
cd frontend
npm test
npm run build
```
`npm test` runs Vitest once; `npm run build` type-checks with `vue-tsc` and bundles with Vite.

## Configuration
| Key | Purpose | Comes from | Default |
|---|---|---|---|
| `ConnectionStrings:Default` | PostgreSQL connection string used by the API | `dotnet user-secrets` (Development) or the `ConnectionStrings__Default` environment variable | none; startup fails with an error naming `ConnectionStrings:Default` |
| `Database:MigrateOnStartup` | Apply pending EF Core migrations at API startup | `appsettings.Development.json` (`true`), or `Database__MigrateOnStartup` | `false` |
| `Urls` / `ASPNETCORE_URLS` | Kestrel binding | `appsettings.Development.json`, `launchSettings.json` (`applicationUrl`), or env | `http://127.0.0.1:5080` |
| `AllowedHosts` | Host filtering | `appsettings.json` | `127.0.0.1;localhost` |
| `Logging:LogLevel:Default` | Base log level | `appsettings.json` | `Information` |
| `Logging:LogLevel:Microsoft.AspNetCore` | Framework log noise | `appsettings.json` | `Warning` |
| `Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command` | SQL log noise | `appsettings.Development.json` | `Warning` |
| `POSTGRES_USER` | PostgreSQL user created by Compose | `.env` (documented in `.env.example`) | `personal_executive` in the Compose file |
| `POSTGRES_PASSWORD` | PostgreSQL password | `.env` | none; Compose refuses to start without it |
| `POSTGRES_DB` | PostgreSQL database created by Compose | `.env` | `personal_executive` in the Compose file |
| `POSTGRES_PORT` | Host port for the database (loopback only) | `.env` | `5432` |
| `TEST_DATABASE_CONNECTION` | Connection string for database integration tests | environment variable | unset → those tests are skipped |
| `Google:ClientId` | Google OAuth client id (Desktop app). Empty = fake mode (demo data) | `dotnet user-secrets` or `Google__ClientId` | none → fake mode |
| `Google:ClientSecret` | Google OAuth client secret (optional for a desktop client) | `dotnet user-secrets` or `Google__ClientSecret` | none |
| `Google:RedirectUri` | Loopback callback handled by the API | `appsettings.json` / env | `http://127.0.0.1:5080/api/google/oauth/callback` |
| `Google:FrontendBaseUrl` | Where the OAuth callback redirects the browser | `appsettings.json` / env | `http://localhost:5173` |
| `Google:KeyRingPath` | Data Protection key ring for the encrypted token store; must be outside the repository | `appsettings.json` / env | `%LOCALAPPDATA%/PersonalExecutive/keys` |
| `Google:AuthEndpoint`, `Google:TokenEndpoint`, `Google:RevokeEndpoint` | Google OAuth endpoints (must be https; http only for a loopback fake server) | `appsettings.json` / env | the Google endpoints |
| `Google:GmailBaseUrl` | Gmail REST base for the single user (must be https; http only for a loopback fake server) | `appsettings.json` / env | `https://gmail.googleapis.com/gmail/v1/users/me` |
| `Google:CalendarBaseUrl` | Calendar REST base (must be https; http only for a loopback fake server) | `appsettings.json` / env | `https://www.googleapis.com/calendar/v3` |
| `Gmail:AiMaxChars` | Maximum characters of one email (or thread) sent to the AI for a summary, action items or a reply draft; longer text is cut and marked `[truncated]` (a thread drops its oldest messages first) | `appsettings.json` / `Gmail__AiMaxChars` | `12000` (startup validation: 1000..50000) |
| `Calendar:TimeZone` | IANA time zone of the calendar day and week windows (a DST day is 23 or 25 hours; the API reports the zone it used) | `appsettings.json` / `Calendar__TimeZone` | empty = the machine's local zone (reported as its IANA id) |
| `App:TimeZone` | IANA time zone of "today" and "overdue" for the clock (and of the daily planning) | `appsettings.json` / `App__TimeZone` | empty = the machine's local zone |
| `Dashboard:WorkdayStart`, `Dashboard:WorkdayEnd` | Working hours (HH:mm, end after start) used for the free slots of the daily briefing | `appsettings.json` / `Dashboard__WorkdayStart`, `Dashboard__WorkdayEnd` | `09:00` and `17:00` (startup validation: valid times, end after start) |

## Troubleshooting
- **Port 5432 already in use** (`docker compose up` fails, or an old PostgreSQL service is
  running): set another port in `.env`, e.g. `POSTGRES_PORT=5433`, run `docker compose up -d`
  again, and use the same port in the connection string
  (`Port=5433`) and in `TEST_DATABASE_CONNECTION`.
- **`/health/ready` returns `503`**: the API cannot reach PostgreSQL. Check
  `docker compose ps` (container healthy?), that the port in `ConnectionStrings:Default` matches
  `POSTGRES_PORT`, and the user/password/database names.
- **Startup error naming `ConnectionStrings:Default`**: the connection string is missing. Run the
  `dotnet user-secrets set ...` command above, or set the `ConnectionStrings__Default`
  environment variable. The same error appears if the value is empty.
- **Docker complains about `POSTGRES_PASSWORD`**: `.env` is missing or the password is empty.
  Copy `.env.example` to `.env` and set it.

## Security notes
- Secrets live only in `.env` (Compose) and `dotnet user-secrets` (the API), never in committed
  files. `.env` is ignored by `.gitignore`; only `.env.example` with placeholder values is
  committed.
- The API listens on `127.0.0.1` only, and the database port is published on `127.0.0.1` only.
- External actions (sending mail, creating calendar events) will always require explicit
  approval; see [docs/SECURITY.md](docs/SECURITY.md).

## License

MIT. See [LICENSE](LICENSE).

Built by Momin Abutaima, leading an AI coding agent.
