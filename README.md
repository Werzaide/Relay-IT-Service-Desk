# Relay — IT Service Desk

![CI](https://github.com/Werzaide/Relay-IT-Service-Desk/actions/workflows/ci.yml/badge.svg)

**Relay v1.0** is an educational IT service management platform built with C#, ASP.NET Core, React and TypeScript. It brings service requests, support teams, user access and ticket automation into a single responsive workspace.

## Quick start

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Node.js 22 LTS](https://nodejs.org/) (22.12+), and Git. On Windows run `Start.cmd` to install frontend dependencies, build the UI and start the application.

```sh
npm --prefix frontend install
npm --prefix frontend run build
dotnet run --project src/ServiceDesk.Web/ServiceDesk.Web.csproj --launch-profile Local
```

Open <http://localhost:5080>. The Local launch profile seeds fictional accounts, tickets, departments and teams. Only use these demo credentials locally.

| Role | Email |
|---|---|
| Admin | admin@desk.local |
| Agent | agent@desk.local |
| Requester | requester@desk.local |

Password for all three: `DemoOnly!2026`.

## Features

- Modern responsive React interface, persistent light/dark theme, accessible dialogs, dashboard status and priority charts, searchable queues and pagination.
- ASP.NET Core Identity cookie authentication, lockout, CSRF validation and role-based API access.
- Ticket workflow, priorities, categories, technician and support-team assignment, comments, audit history, SLA deadlines and optimistic concurrency.
- Admin user creation, role changes for non-administrator accounts, department and team creation, membership management.
- SignalR sends generic ticket-change notifications and refreshes the queue. Ticket content is fetched separately through authorized REST endpoints. Persistent notifications are stored separately and shown in the inbox.
- SQLite by default, configurable SQL Server providers.

## Current features

- **Ticket assistant:** live OpenRouter advice embedded in New ticket; automatic debounced requests when the server enables cloud AI, clear notice before entering text, manual application of suggested category/priority. Cloud failures are displayed directly; tickets can still be submitted.
- **Notification inbox:** persistent per-user unread/read activity; background SLA escalation alerts assigned technicians or administrators for unassigned overdue tickets, with deduplication per deadline/recipient.
- **Business-hours SLA:** optional Monday–Friday schedule in UTC, configured server-side. Holidays and timezone calendars are not implemented.
- **Reporting:** downloadable XLSX register and paginated PDF (ASCII text; long subjects truncated in PDF), restricted to staff.
- **API explorer:** admin-only OpenAPI JSON and an interactive read-only explorer in Reports, in Development.
- **Docker:** local demo stack with persistent SQLite volume; Playwright Chromium browser tests in CI.

Optional SMTP email delivery, independent of the notification inbox, is now available when configured.

### Optional free cloud AI (OpenRouter)

Create your own API key at https://openrouter.ai/keys. Relay uses the fixed `openrouter/free` model router, so it does not select paid models. Free quotas and availability are provider-controlled. Set the following environment variables in PowerShell before starting Relay:

```powershell
$env:OpenRouter__Enabled = "true"
$env:OpenRouter__ApiKey = Read-Host "OpenRouter API key" -MaskInput
.\Start.cmd
```

For Docker, configure the key once in a local `.env` file next to `compose.yaml` (copy `.env.example` to `.env` and replace the placeholder). Run `docker compose up -d --build --force-recreate` after changing the key. Compose forwards the configuration to the backend. PowerShell environment variables override `.env`; remove stale variables with `Remove-Item Env:OpenRouter__ApiKey, Env:OpenRouter__Enabled -ErrorAction SilentlyContinue` before recreating the container if needed. A 401 means the upstream provider rejected the credential; check https://openrouter.ai/keys. Do not commit keys or expose them to the frontend. Open New ticket and enter a subject and description; live AI suggestions start automatically without any checkbox. Relay waits 2.5 seconds after typing stops before sending the draft, cancels stale browser requests, and caches successful answers within the open form. The subject and description are sent to an external provider; use fictional, non-sensitive demo data only. Account details and ticket history are not sent by the new-ticket assistant. The separate staff-triggered ticket analysis explicitly sends public ticket conversation content. When the cloud is not configured, unavailable or returns invalid data, Relay displays an explicit error and allows manual ticket creation. The actual model response is shown with its model identifier; there is no article retrieval or knowledge base.

If Compose reports "no configuration file provided", run `git pull origin main` from the repository root and check that `compose.yaml` exists. Use `docker compose -f ./compose.yaml up --build` from that directory.

### Optional local AI

Install [Ollama](https://ollama.com/) on the same host, then run `ollama pull qwen2.5:3b`. Set `Ollama__Enabled=true` and optionally `Ollama__Model=qwen2.5:3b` in the environment before launching Relay. The assistant uses the local HTTP endpoint at 127.0.0.1:11434 only. The legacy local Ollama and rule-based API modes remain available for API clients; the ticket creation UI uses OpenRouter only. Do not send secrets in ticket text. AI responses are suggestions, not executed actions. In Docker, the loopback endpoint refers to the container; local AI is disabled by default.

### Optional business-hours SLA

Set `Sla__BusinessHours=true`, `Sla__StartHour=9` and `Sla__EndHour=17` before launch. New tickets (and tickets whose priority changes) use business hours; existing deadlines remain unchanged otherwise. Escalation checks run every 30 seconds; disable with `Sla__EscalationEnabled=false`. Targets remain 2/8/24/72 hours for Critical/High/Medium/Low.

### Docker (local demo only)

```sh
docker compose up --build
```

Open http://localhost:5080. All five SQLite databases are persisted in the named volume. Demo accounts are public; the port is bound to host loopback only. Do not expose this container publicly.

## v1.0 — Complete portfolio workflow

- **Ticket board:** four workflow columns, up to 100 recent tickets per state, staff-controlled status moves with existing concurrency and transition validation.
- **Attachments:** PNG/JPEG/PDF/TXT, up to 5 MiB and ten files per ticket, stored in the database, access checked before download, served as attachments rather than rendered. File signatures are checked but antivirus scanning is not implemented.
- **Internal notes:** staff-only notes with no requester access, excluded from AI requests.
- **Templates:** four built-in editable drafts for common incidents.
- **Global search:** ticket subjects, descriptions and IDs; email addresses for administrators. Up to 30 matches per type.
- **Automation:** one configurable technician per category, applied only when a new ticket is created. Changes save immediately on selection. Invalid or demoted assignees are ignored.
- **AI analysis:** explicit staff actions for summary and troubleshooting using the current ticket and up to 20 recent public comments (16,000-character limit). Never sends internal notes or files; use fictional, non-sensitive data. The free OpenRouter router is used; errors are shown without fallback.
- **Analytics:** elapsed hours to first recorded resolution, retrospective SLA estimate against current deadline, current team workload, and customer rating average. Tickets lacking recorded resolution events are excluded from resolution metrics; historical deadline and team snapshots are not yet tracked.
- **Feedback:** one 1–5 rating and optional comment from the original requester after resolution.
- **Versioned documentation:** see [architecture and screenshots guide](docs/README.md) and [changelog](CHANGELOG.md).

## Architecture

```mermaid
flowchart LR
    UI[React + TypeScript] --> API[ASP.NET Core REST API]
    API --> ID[Identity / Access control]
    API --> D[Domain rules]
    API --> CORE[(Core database)]
    API --> OPS[(Operations database)]
    API --> HUB[SignalR]
    HUB --> UI
```

| Path | Responsibility |
|---|---|
| `frontend/` | React, TypeScript, Vite, CSS, SignalR client |
| `src/ServiceDesk.Domain/` | Ticket states and SLA rules |
| `src/ServiceDesk.Web/` | API, authentication, EF Core persistence, SignalR |
| `tests/ServiceDesk.Tests/` | xUnit domain tests |
| `tests/integration.py` | HTTP integration smoke tests |
| `.github/workflows/ci.yml` | UI type-check/build, backend build, domain and integration tests |

Vite outputs the UI into the backend's generated `wwwroot` directory. The frontend and API are served from one origin. For frontend development run `npm --prefix frontend run dev` with the backend running separately; Vite proxies API and hub requests.

## Data and upgrade from v0.1

The original `servicedesk.db` is preserved, including tickets and user accounts. v0.2 creates a separate `operations.db` for departments, memberships, team routing. v0.3 additionally creates `knowledge.db` for notifications. The filename and existing connection settings are retained for upgrade compatibility. The asset inventory and maintenance module have also been removed; old asset tables are left untouched. The former article module and its API have been removed; any old article table remains unused rather than being destructively dropped. v0.4 adds `security.db` for administrative audit and email delivery records. v1.0 adds `workflow.db` for attachments, private notes, feedback and routing rules. Back up all five before upgrading. Keep all database files together; cross-database references are checked at the API boundary, not by database foreign keys. Do not mix databases from different installations.

For SQL Server configure five **distinct** databases via `ConnectionStrings__SqlServer`, `ConnectionStrings__OperationsSqlServer`, `ConnectionStrings__KnowledgeSqlServer`, `ConnectionStrings__SecuritySqlServer` and `ConnectionStrings__WorkflowSqlServer`. Never commit credentials. SQLite connection strings can also be overridden using `ConnectionStrings__Sqlite`, `ConnectionStrings__OperationsSqlite`, `ConnectionStrings__KnowledgeSqlite`, `ConnectionStrings__SecuritySqlite` and `ConnectionStrings__WorkflowSqlite`. The prototype uses EnsureCreated; EF migrations and SQL Server integration validation remain future work.

## Ticket workflow and SLA

Open → In progress → Resolved → Closed. Reopening and selected backwards transitions are supported; invalid state changes are rejected server-side.

| Priority | Resolution target |
|---|---:|
| Low | 72 calendar hours |
| Medium | 24 calendar hours |
| High | 8 calendar hours |
| Critical | 2 calendar hours |

Changing priority recalculates the deadline from creation time. Closed tickets cannot receive comments until reopened. Overdue flags apply to active tickets only.

## Access control

Requesters see and comment on their own tickets. Agents manage all tickets and view the organization. Admins also create accounts, change non-admin roles and manage organization membership. Support teams organize routing; they are not a security boundary. Existing admin roles cannot be changed through this UI. Role changes invalidate existing cookies; a previously connected hub may receive generic invalidations until disconnected, but protected API data is reauthorized on every request.

## Validation

```sh
npm --prefix frontend run build
dotnet build src/ServiceDesk.Web/ServiceDesk.Web.csproj
dotnet test tests/ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

Run `python3 tests/integration.py` only against a fresh local demo instance. It creates users, tickets and teams and checks CSRF, permissions, invalid transitions, concurrency, role changes and logout. The CI workflow creates isolated temporary SQLite databases. CI also runs Playwright smoke tests against Chromium (login, theme, inline assistant including simulated success and missing configuration, workflow and reports). Live OpenRouter, local Ollama, SQL Server and real-world security review require separate validation. Notification writes occur after the core commit and are best-effort, not a transactional audit guarantee.

## Future improvements

- Holidays/timezone calendars, historical SLA metrics and expanded email delivery management.
- EF migrations, SQL Server integration tests, backup/restore and administrative audit trail.
- Expanded browser coverage, production container hardening, monitoring and security review.
- AI evaluation and more robust provider integration.

**Portfolio release — not certified or production-ready.** Do not expose demo accounts, the development launch profile or local databases on the internet.


## v0.4 — Enterprise security & operations

- **Account:** self-service password change; the current password is required and existing sessions are invalidated. Eight-hour sliding cookie lifetime.
- **Security:** administrator-only audit of authentication, account and administrative mutation requests (method, route, target ID, result, timestamp and trace ID). No password, API key, request body or query string is recorded. The audit screen displays the actor's current email, readable operation names and HTTP results; original actor IDs, target IDs and trace IDs remain available in expandable technical details. Login audit records use an anonymous actor because identity is established during login. Audit is best-effort, not a tamper-proof compliance ledger.
- **Operational status:** process-local request count, average request duration, server error count, uptime, AI configuration and email delivery counts. `/api/health` is liveness; `/api/ready` checks connectivity to all five databases. Neither public endpoint exposes credentials or diagnostic details.
- **Rate limits:** 30 login attempts/minute per IP, 12 assistant requests/minute per account, 5 password changes/5 minutes per account. In-memory, single-instance limits; no queued requests. Existing Identity lockout still applies.
- **Email:** optional SMTP STARTTLS worker for recent notification events, up to three attempts with backoff; no ticket content or credentials in email body. The worker considers notices from the last 24 hours, skips demo addresses and users no longer authorized for the ticket. Delivery is best-effort and may duplicate on a crash after SMTP acceptance. Single worker instance only; not a distributed queue. Configuration is off by default.
- **Docker:** non-root app, dropped Linux capabilities, no-new-privileges, persistent data-protection key directory, and CI container smoke test.

### Email configuration (optional)

Add these settings to your existing local `.env` and recreate the container. Use your provider's SMTP settings and an app-specific password if required. Do not commit credentials.

```dotenv
Email__Enabled=true
Email__Host=smtp.example.com
Email__Port=587
Email__From=relay@example.com
Email__Username=relay@example.com
Email__Password=REPLACE_WITH_SMTP_PASSWORD
```

STARTTLS is enabled by default; port 465 implicit TLS is not supported by this implementation. Live SMTP delivery needs validation against your provider. Demo `*.local` recipients are skipped. The Security page shows aggregate delivery states, not provider error payloads.

### Separate production deployment (HTTPS)

Use a fresh production volume, never the demo volume. The supplied `compose.production.yaml` is an example for single-host HTTPS deployment, bound to loopback by default. It requires a valid PFX certificate at `certs/relay.pfx` and a matching hostname. Copy `.env.production.example` to `.env.production`, replace placeholders, and run:

```sh
docker compose --env-file .env.production -f compose.production.yaml up -d --build
```

The initial administrator is bootstrapped from the environment only if no administrator exists. Demo accounts are rejected in Production. After first successful startup remove the bootstrap password from the local env file and recreate the container; it is no longer needed. Use a valid password satisfying Identity policy. Do not reuse demo credentials. Production cookies require HTTPS. The key ring persists under /data/keys; keys are not encrypted at rest by default, so restrict volume/host access. Use separate credentials, backups and infrastructure-level TLS and access controls before exposing the service publicly.

This is a deployment template, not a hosted service or a claim of production readiness. Live SMTP, production TLS, SQL Server and a full security review require independent validation. No real external credentials are needed in CI.
