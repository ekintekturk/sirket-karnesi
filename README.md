# Şirket Karnesi

Company scorecard for small and medium-sized companies: quotes, jobs, revenue and expenses in one
place. Multi-tenant; .NET 10, PostgreSQL 18, React 19. Built with ANEW v2.3.2 — the rules are in
[AGENTS.md](AGENTS.md).

## Run it
You need Docker with Compose.

1. Copy `.env.example` to `.env` and give each name its own random value: the three passwords
   `openssl rand -hex 24`, the two sign-in keys `openssl rand -base64 32`. `.env` is never committed.
2. Start everything:

   ```sh
   docker compose up --build
   ```

3. Open <http://localhost:8080> and sign in (next section). The empty scorecard of your organization
   ("Henüz karne verisi yok") means the page, the API and the database are connected.

Had the stack before sign-in existed? Its database lacks a role that sign-in needs and is created only
on an empty volume: remove it once with `docker compose down -v` (it holds only the sample organization).

Traces are in Grafana at <http://localhost:3000> (Explore → Tempo).

## Create an organization
There is no sign-up. An operator creates an organization from a file; repeating it changes nothing.

```sh
docker compose run --rm --build cli org create --file organization.json
```

The file is looked up in `deploy/sample/`, which holds a fictional example. The organization `id` is a
new version 7 UUID that you choose; it makes a repeated run recognizable. The file holds no
passwords; one there is refused.

## Sign in
Each user gets a first password from an operator; it is never changed by the command afterwards.
The command asks for it twice without showing it:

```sh
docker compose run --rm --build cli user set-password --org <organization id> --email <e-mail>
```

Or, without a terminal, from the environment variable `INITIAL_PASSWORD` (12 to 128 characters),
passed by name so the value stays out of the command line: `INITIAL_PASSWORD=… docker compose run --build
--rm -e INITIAL_PASSWORD cli user set-password …`. A password as an argument is refused.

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
