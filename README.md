# Relay — IT Service Desk

![Build and test](https://github.com/Werzaide/Relay-IT-Service-Desk/actions/workflows/ci.yml/badge.svg)
![Version](https://img.shields.io/badge/version-1.0.0-7265e8)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![React](https://img.shields.io/badge/React-TypeScript-149ECA)
![Docker](https://img.shields.io/badge/Docker-ready-2496ED)

**An AI-assisted IT service desk built with ASP.NET Core and React.** Relay combines incident management, live troubleshooting, automated ticket routing, SLA monitoring, reporting and role-based administration in a responsive workspace.

![Relay service overview](docs/screenshots/dashboard.png)

## Features

| Area | Capabilities |
| --- | --- |
| Ticket management | Lifecycle, priorities, categories, Kanban board, templates, attachments, public comments and internal notes |
| AI assistance | Live OpenRouter suggestions, ticket summaries and resolution analysis |
| Service operations | Automatic category-based assignment, teams, departments, SLA escalation and notifications |
| Reporting | Resolution metrics, SLA estimates, customer satisfaction, team workload, Excel and PDF exports |
| Security | Identity authentication, RBAC, CSRF, rate limiting, concurrency control and administrative audit |
| Delivery | Docker Compose, persistent SQLite storage, SignalR, automated builds and tests |

## Screenshots

### Ticket management

<table>
<tr>
<td width="66%"><strong>Ticket queue</strong><br><img src="docs/screenshots/tickets.png" alt="Ticket queue with priority and SLA filters"></td>
<td width="34%"><strong>Ticket details</strong><br><img src="docs/screenshots/ticket-detail.png" alt="Ticket detail and conversation"></td>
</tr>
</table>

![Kanban ticket board](docs/screenshots/board.png)

### AI-assisted support

<img src="docs/screenshots/ai-ticket.png" alt="Live AI troubleshooting from OpenRouter" width="510">

### Automation and analytics

![Automatic category assignment](docs/screenshots/automation.png)

![Service analytics and team workload](docs/screenshots/analytics.png)

### Security and operations

![Service health and administrative audit](docs/screenshots/security.png)

## Quick start

Requires Git and Docker with Compose.

```bash
git clone https://github.com/Werzaide/Relay-IT-Service-Desk.git
cd Relay-IT-Service-Desk
docker compose up -d --build
```

Open [localhost:5080](http://localhost:5080). The demo binds to loopback and stores data in a persistent volume.

| Role | Demo email |
| --- | --- |
| Administrator | admin@desk.local |
| Agent | agent@desk.local |
| Requester | requester@desk.local |

Demo password: `DemoOnly!2026`. These accounts are for local testing only.

### Enable OpenRouter

Copy `.env.example` to `.env`, obtain a key from [OpenRouter](https://openrouter.ai/keys), and set:

```dotenv
OpenRouter__Enabled=true
OpenRouter__ApiKey=YOUR_API_KEY
```

Apply the configuration with `docker compose up -d --force-recreate`. The key stays server-side; never commit your `.env`.

Relay sends draft text after a short typing pause. Staff may explicitly request analysis of a ticket's public conversation. Internal notes and attachments are excluded. Use fictional, non-sensitive data with external AI. The free model router is subject to provider availability and limits; ticket creation works without it.

## Architecture

```mermaid
flowchart LR
    UI[React / TypeScript] <-->|REST + SignalR| API[ASP.NET Core]
    API --> ID[Identity / RBAC]
    API --> D[Domain rules]
    API --> DB[(EF Core / SQLite)]
    API --> AI[OpenRouter]
    API --> BG[SLA / SMTP workers]
```

| Stack | Technology |
| --- | --- |
| Backend | C#, .NET 10, ASP.NET Core, EF Core |
| Frontend | React, TypeScript, Vite, Lucide |
| Persistence | SQLite; configurable SQL Server provider |
| Integration | REST, OpenAPI, SignalR, OpenRouter, SMTP |
| Quality and delivery | xUnit, Python HTTP integration tests, Playwright, Docker, GitHub Actions |

## Development

For development without Docker, install .NET 10 SDK and Node.js 22.12+.

```bash
npm --prefix frontend install
npm --prefix frontend run build
dotnet run --project src/ServiceDesk.Web/ServiceDesk.Web.csproj --launch-profile Local
```

Windows users can also run `Start.cmd`.

```bash
npm --prefix frontend run build
dotnet test tests/ServiceDesk.Tests/ServiceDesk.Tests.csproj
```

CI builds the frontend and backend, runs unit, integration and browser tests, and smoke-tests the Docker container. See [GitHub Actions](https://github.com/Werzaide/Relay-IT-Service-Desk/actions) for the latest results.

## Documentation

- [Configuration, deployment and testing](docs/README.md)
- [Changelog](CHANGELOG.md)

Relay is a portfolio project for local demonstration and learning. Production deployment requires additional security, operational and integration validation.
