# Relay — IT Service Desk

![CI](https://github.com/Werzaide/Relay-IT-Service-Desk/actions/workflows/ci.yml/badge.svg)

**Relay v0.2** is an educational IT service management platform built with C#, ASP.NET Core, React and TypeScript. It brings service requests, support teams, user access and IT assets into a single responsive workspace.

## Quick start

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Node.js 22 LTS](https://nodejs.org/) (22.12+), and Git. On Windows run `Start.cmd` to install frontend dependencies, build the UI and start the application.

```sh
npm --prefix frontend install
npm --prefix frontend run build
dotnet run --project src/ServiceDesk.Web/ServiceDesk.Web.csproj --launch-profile Local
```

Open <http://localhost:5080>. The Local launch profile seeds fictional accounts, tickets, departments, teams and assets. Only use these demo credentials locally.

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
- IT asset inventory: register, update, assign and retire hardware and software records.
- SignalR sends generic ticket-change notifications and refreshes the queue. Ticket content is fetched separately through authorized REST endpoints. Notifications are transient, not a persistent notification inbox.
- SQLite by default, configurable SQL Server providers.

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

The original `servicedesk.db` is preserved, including tickets and user accounts. v0.2 creates a separate `operations.db` for departments, memberships, team routing and assets. Back up both before upgrading. Keep both database files together; cross-database references are checked at the API boundary, not by database foreign keys. Do not mix databases from different installations.

For SQL Server configure two **distinct, fresh** databases via `ConnectionStrings__SqlServer` and `ConnectionStrings__OperationsSqlServer`. Never commit credentials. SQLite connection strings can also be overridden using `ConnectionStrings__Sqlite` and `ConnectionStrings__OperationsSqlite`. The prototype uses EnsureCreated; EF migrations and SQL Server integration validation remain future work.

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

Requesters see and comment on their own tickets. Agents manage all tickets, assets and view the organization. Admins also create accounts, change non-admin roles and manage organization membership. Support teams organize routing; they are not a security boundary. Existing admin roles cannot be changed through this UI. Staff may retire assets instead of deleting records. Role changes invalidate existing cookies; a previously connected hub may receive generic invalidations until disconnected, but protected API data is reauthorized on every request.

## Validation

```sh
npm --prefix frontend run build
dotnet build src/ServiceDesk.Web/ServiceDesk.Web.csproj
dotnet test tests/ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

Run `python3 tests/integration.py` only against a fresh local demo instance. It creates users, tickets, teams and assets and checks CSRF, permissions, invalid transitions, concurrency, role changes and logout. The CI workflow creates isolated temporary SQLite databases. Manual UI and WebSocket verification are still required.

## Roadmap

- Persistent notifications, knowledge base and asset history.
- Configurable business-hours SLAs and escalation.
- EF migrations, SQL Server integration tests, backup/restore and administrative audit trail.
- Browser end-to-end testing, Docker deployment, monitoring and security review.
- Optional AI-assisted ticket classification and solution suggestions.

**Local development prototype — not production-ready.** Do not expose demo accounts, the development launch profile or local databases on the internet.
