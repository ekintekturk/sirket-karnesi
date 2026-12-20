# Şirket Karnesi

Company scorecard for small and medium-sized companies: quotes, jobs, revenue and expenses in one
place. Multi-tenant; .NET 10, PostgreSQL 18, React 19. Built with ANEW v2.3.2 — the rules are in
[AGENTS.md](AGENTS.md).

## Run it
You need Docker with Compose.

1. Copy `.env.example` to `.env` and give each of the three names its own random value
   (`openssl rand -hex 24`). `.env` is never committed.
2. Start everything:

   ```sh
   docker compose up --build
   ```

3. Open <http://localhost:8080>. "Sistem hazır" means the page, the API and the database are connected.

Traces are in Grafana at <http://localhost:3000> (Explore → Tempo).

## Create an organization
There is no sign-up. An operator creates an organization from a file; repeating it changes nothing.

```sh
docker compose run --rm cli org create --file organization.json
```

The file is looked up in `deploy/sample/`, which holds a fictional example. The organization `id` is a
new version 7 UUID that you choose; it makes a repeated run recognizable.

## Work on it
You also need the .NET 10 SDK and Node 24 with corepack. Docker must be running for the full check.

```sh
./scripts/check --fast   # while working
./scripts/check          # everything, with a real PostgreSQL
```

To change the API: run the `OpenApiDocumentTests` test once with `UPDATE_OPENAPI=1`, then
`corepack pnpm run api:generate` in `src/frontend`.

To add a migration you need the EF Core tool once (`dotnet tool install -g dotnet-ef --version "10.0.*"`), then:
`dotnet ef migrations add <Name> -p src/backend/Infrastructure -o
Persistence/Migrations`. A new table needs row-level security and a grant to `app_runtime`, as in the
first migration; the check is red for a table without row-level security.
