# Technical guide

## Structure

| Path | Responsibility |
| --- | --- |
| `frontend/src/` | React workspace, API client, ticket composer, workflow and security pages |
| `src/ServiceDesk.Domain/` | Ticket states, allowed transitions and SLA rules |
| `src/ServiceDesk.Web/` | ASP.NET Core endpoints, Identity, persistence and background workers |
| `tests/ServiceDesk.Tests/` | xUnit tests for domain rules, SLA and the AI client |
| `tests/integration.py` | HTTP integration tests |
| `frontend/e2e/` | Chromium browser tests |
| `.github/workflows/ci.yml` | Build, test and Docker validation |

The frontend is built into the backend's generated `wwwroot` and served from the same origin. Vite development mode proxies API and SignalR requests. The server enforces permissions, transitions and concurrency; frontend validation is advisory.

## Configuration

Copy `.env.example` to `.env` for Docker. When running directly, set equivalent environment variables before starting the process. Docker Compose environment variables in the shell take precedence over values in the env file.

| Variable | Default / purpose |
| --- | --- |
| `OpenRouter__Enabled` | false |
| `OpenRouter__ApiKey` | Your server-side API key |
| `Email__Enabled` | false |
| `Email__Host`, `Email__Port` | SMTP server, port 587 |
| `Email__From`, `Email__Username`, `Email__Password` | Optional SMTP credentials |
| `Sla__BusinessHours` | false; enable Mon–Fri UTC schedule |
| `Sla__StartHour`, `Sla__EndHour` | 9, 17 UTC |
| `Sla__EscalationEnabled` | true |

OpenRouter uses `openrouter/free`. Draft requests are debounced by 2.5 seconds; successful responses are cached within the open form. Explicit ticket analysis includes at most 20 public comments and a 16,000-character transcript. No local or knowledge-based fallback is used. If a key is rejected, verify the local env file, remove stale shell variables if applicable and recreate the container.

SMTP uses STARTTLS, not implicit TLS on port 465. The worker processes recent notices, skips local demo addresses and retries failed sends up to three times. It is best-effort; SMTP delivery and duplicate protection are not distributed or transactional.

## Ticket workflow and permissions

Open → In progress → Resolved → Closed. Reopening and selected backwards transitions are supported. Closed tickets cannot receive new comments, notes or attachments until reopened. A requester can submit one satisfaction rating after resolution.

| Priority | Resolution target |
| --- | ---: |
| Critical | 2 hours |
| High | 8 hours |
| Medium | 24 hours |
| Low | 72 hours |

The optional business-hours calendar uses weekdays in UTC and does not include holidays. Priority changes recalculate deadlines from creation time. Analytics measures first recorded resolution; its historical SLA estimate compares the resolution timestamp with the current recorded deadline.

Requesters see only their own tickets. Agents manage tickets, view teams and private notes, and access reports. Administrators also manage users, routing and security audit. Team membership is an organizational routing mechanism, not a separate access boundary. Attachment downloads require ticket visibility; formats are PNG, JPEG, PDF and TXT with a 5 MiB limit and ten files per ticket.

## Persistence and backup

The five databases have independent contexts. This preserves existing data across earlier versions; cross-database references are checked at the API boundary.

| SQLite file | Store | Connection string suffix |
| --- | --- | --- |
| servicedesk.db | Tickets, users and events | Sqlite / SqlServer |
| operations.db | Departments, teams and routing | OperationsSqlite / OperationsSqlServer |
| knowledge.db | Notification inbox (legacy filename) | KnowledgeSqlite / KnowledgeSqlServer |
| security.db | Security audit and email delivery | SecuritySqlite / SecuritySqlServer |
| workflow.db | Attachments, notes, ratings and assignment rules | WorkflowSqlite / WorkflowSqlServer |

Connection strings use `ConnectionStrings__` plus the suffix. SQL Server requires distinct databases. Old article and asset tables are left untouched in upgraded installations; they are not exposed by the current application. New installations do not create them.

Stop the application and back up the entire persistent volume together, including the key ring. Restore all databases as a consistent set. Do not mix stores from different installations.

```bash
docker compose logs -f
docker compose down
docker compose up -d --build
```

Do not use `docker compose down -v` unless intentionally deleting local data.

## Validation

The CI pipeline builds React and .NET, runs xUnit tests and uses isolated SQLite files for HTTP and Chromium integration testing. A separate job builds and starts the Docker image and checks the frontend and readiness endpoint.

Run HTTP and browser tests only against a fresh fictional demo database; tests create and modify records. No live OpenRouter or SMTP credentials are required.

```bash
python3 tests/integration.py
cd frontend
npx playwright install chromium
npm test
```

`/api/health` checks liveness; `/api/ready` checks database connectivity. OpenAPI is available to administrators in Development. Runtime metrics reset after restart. Administrative audit records store actor IDs, operation, status, target and trace ID, not passwords or request bodies; the UI resolves current actor emails and expands technical details on demand.

## Production deployment example

Use a separate fresh production volume, never the demo volume. The supplied `compose.production.yaml` binds HTTPS to loopback and requires a valid PFX certificate readable by the non-root container user at `certs/relay.pfx`.

Copy `.env.production.example` to `.env.production`, configure the certificate password, allowed hostname and initial administrator, then run:

```bash
docker compose --env-file .env.production -f compose.production.yaml up -d --build
```

First startup creates the administrator if none exists. Remove the bootstrap password from the env file after successful initialization and recreate the container. Demo accounts are rejected in Production. Persistent data-protection keys are not encrypted at rest by default; restrict host and volume access.

Before any public exposure, validate TLS, secrets, access controls, backups, SMTP, AI data handling and operational monitoring. This is a deployment template, not a hosted or certified production service.

## Known limitations

- SQLite is the validated default; SQL Server integration and EF migrations require further work.
- Attachment format checks are not antivirus scanning.
- Audit and notification delivery are best-effort; email and rate limiting are single-instance.
- Historical SLA deadlines are not snapshotted; business calendars do not include holidays.
- External AI and SMTP depend on provider availability and require live integration validation.
