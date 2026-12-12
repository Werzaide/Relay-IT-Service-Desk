# Relay — IT Service Desk

An educational service desk application for managing IT incidents and support requests. A modular C# / ASP.NET Core project with a web dashboard, role-based access, ticket workflow, comments, audit history and SLA deadlines.

## Quick start (local demo)

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run `Start.cmd` on Windows or:

```sh
dotnet run --project src/ServiceDesk.Web/ServiceDesk.Web.csproj --launch-profile Local
```

Open <http://localhost:5080>. The development launch profile creates a SQLite database automatically and seeds fictional tickets and accounts. Use only locally; demo credentials are public.

| Role | Email | Access |
|---|---|---|
| Admin | admin@desk.local | All tickets; assign and update |
| Agent | agent@desk.local | All tickets; assign and update |
| Requester | requester@desk.local | Create and view own tickets; comment |

Password for all three: `DemoOnly!2026`. Sign out to switch roles. Admin account management is planned, not implemented. Demo seed is disabled unless explicitly enabled in Development. Do not reuse the demo database for a real deployment.

## Features

- ASP.NET Core Identity cookie authentication, lockout and role-based authorization.
- Ticket creation, search, priority and status filters, pagination, technician assignment, comments and activity history.
- Dashboard counters and overdue SLA indicators (calendar hours, no business-hour schedule).
- Optimistic concurrency checks prevent overwriting stale ticket updates.
- Server-side validation, CSRF token checks for mutations and text-only rendering of user content.
- SQLite by default, configurable SQL Server provider.

## Ticket workflow

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> InProgress
    InProgress --> Open
    InProgress --> Resolved
    Resolved --> InProgress
    Resolved --> Closed
    Closed --> Open
```

| Priority | Resolution target |
|---|---:|
| Low | 72 calendar hours |
| Medium | 24 calendar hours |
| High | 8 calendar hours |
| Critical | 2 calendar hours |

Changing priority recalculates the deadline from creation time. Closed tickets must be reopened before commenting. Overdue flags apply only to active tickets; historical SLA breach reporting is future work.

## Architecture

- `src/ServiceDesk.Domain`: ticket enums, transitions and SLA rules, independent of persistence.
- `src/ServiceDesk.Web`: HTTP endpoints, Identity, EF Core persistence and same-origin HTML/CSS/JavaScript client.
- `tests/ServiceDesk.Tests`: xUnit tests for the domain rules.
- `.github/workflows/ci.yml`: build, domain tests and JS syntax check on push and pull request.

The first release is intentionally a small modular monolith, not microservices. The web client has no npm dependency; React and TypeScript can be introduced once the API is validated.

## SQL Server (optional)

Start a reachable SQL Server instance separately and configure `ConnectionStrings__SqlServer` to a valid connection string via an environment variable or development user secrets. Do not commit credentials. With SQL Server configured, EF Core selects that provider instead of SQLite. The app creates its initial schema using `EnsureCreatedAsync`; migrations and production database lifecycle are not implemented yet. Use a fresh database for this prototype. SQL Server compatibility needs execution testing.

## Tests

```sh
dotnet build src/ServiceDesk.Web/ServiceDesk.Web.csproj
dotnet test tests/ServiceDesk.Tests/ServiceDesk.Tests.csproj
node --check src/ServiceDesk.Web/wwwroot/app.js
```

Manual smoke test: sign in as requester, create a ticket, add a comment, sign in as agent, assign it and move it to InProgress, Resolved, then Closed. Confirm invalid transitions are rejected and verify dashboard counters. For authorization testing, create a second requester through a future provisioning tool and check cross-user access, or use API integration tests when added.

## API overview

| Method | Endpoint | Purpose |
|---|---|---|
| GET | `/api/health` | Server health |
| GET | `/api/auth/csrf` | CSRF request token |
| POST | `/api/auth/login` | Sign in |
| GET | `/api/auth/me` | Current user and roles |
| POST | `/api/auth/logout` | Sign out |
| GET | `/api/dashboard` | Visible ticket metrics |
| GET, POST | `/api/tickets` | List / create |
| GET, PATCH | `/api/tickets/{id}` | Details / staff updates |
| POST | `/api/tickets/{id}/comments` | Add comment |
| GET | `/api/agents` | Staff assignee list |

All mutation requests require `X-CSRF-TOKEN`; retrieve a new token after sign-in. PATCH requests also require the ticket version from the latest GET.

## Roadmap

1. Run and validate the first release; add API integration tests for permissions, CSRF, assignment and concurrency.
2. Add user provisioning, role management, EF migrations, SQL Server integration tests.
3. React + TypeScript frontend, advanced dashboard, asset inventory and knowledge base.
4. Email notifications, configurable business-hours SLA, escalation and historical reporting.
5. Docker, production hardening, observability and deployment documentation.

## Status

Initial source implementation, intended for local development and learning. Not production-ready: deployment, account provisioning, integration testing, migrations, backup and security review are outstanding. CI is provided but must run in a real .NET environment before the build can be considered verified.
