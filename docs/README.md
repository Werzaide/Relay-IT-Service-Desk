# Relay documentation

## Architecture

Relay is a modular monolith, not a microservice system. React/Vite builds static files served by ASP.NET Core. Identity cookies, role-based authorization and CSRF validation protect REST endpoints; SignalR sends invalidation messages. EF Core persists the core, operations, activity, security and workflow stores. Separate databases preserve upgrade compatibility; references across stores are checked in application code. Background services handle SLA escalation and optional SMTP delivery. OpenRouter is an external, optional integration.

## Run locally

```sh
docker compose up -d --build
```

Open http://localhost:5080. Use the README's fictional demo accounts only locally. Use `docker compose logs -f` for diagnostics, `docker compose down` to stop without deleting data. Do not use `down -v` unless intentionally deleting demo data.

## Screenshots to add

Create screenshots of the actual application (fictional data only) under `docs/screenshots/`. Do not capture API keys, passwords, real email addresses or confidential tickets.

| Filename | View |
|---|---|
| dashboard.png | Overview |
| tickets.png | Ticket queue |
| ai-ticket.png | New ticket with AI suggestion |
| board.png | Kanban board |
| ticket-detail.png | Ticket details with attachments and private notes |
| analytics.png | Analytics |
| automation.png | Assignment rules |
| security.png | Security and audit |
| dark-mode.png | Dark theme |

After uploading the images, embed them in the root README with relative Markdown image links, e.g. `![Dashboard](docs/screenshots/dashboard.png)`.

## Limitations

This is a portfolio application. No public deployment, penetration test, malware scanning, multi-instance queue guarantees or production SQL Server verification is claimed. Back up the entire persistent volume while the application is stopped. Restore the databases together. The old knowledge database filename is retained for compatibility; no knowledge or asset inventory module exists. Legacy tables are left unused.
