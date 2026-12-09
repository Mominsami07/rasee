# Security

## Principles
- Local-first. The API binds to 127.0.0.1 by default.
- Secrets only in `dotnet user-secrets` or environment variables. Never committed. `.gitignore`
  covers `.env*`, `client_secret*.json`, `*credentials*.json`, `secrets/`, `keys/`.
- The developer agent is also denied those files (`secrets.extraDenyGlobs`), because what it reads
  is sent to SubQ.
- Minimal Google scopes (planned): `gmail.readonly`, `gmail.compose` (drafts only),
  `calendar.readonly`, `calendar.events` (creation only after approval).
- OAuth tokens encrypted at rest (ASP.NET Data Protection, planned).
- Every external action needs explicit approval and is written to an audit log.
- No email is sent automatically. Calendar events are never deleted autonomously.
- Only the minimum necessary data is sent to the AI provider. API keys and OAuth credentials are
  never sent to it.
- Development uses synthetic email and calendar fixtures only. Real personal data never goes
  into the repository.

## Status
Nothing implemented yet. Each sprint updates this file with what is actually enforced.
