# Architecture

> Agents read this file before planning. Decided at bootstrap (2026-12-20).

## System overview

A **modular monolith** backend in .NET 10 following **Clean Architecture + CQRS**, with a React
SPA frontend, PostgreSQL 18 and Redis 8. It is **multi-tenant with one database and row-level
isolation**: every business table carries `tenant_id`, enforced twice — by an EF Core global
query filter and by PostgreSQL Row-Level Security. The only internet-facing anonymous surface,
the public quote approval, runs as a **separate host** (`PublicApi`) so its identity boundary is
guaranteed at compile time. Reason for the style: one small team, one deployable domain, strict
boundaries that architecture tests can enforce.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| `src/backend/Domain` | Entities, state machines, chain rules (append-only revisions, RevenueLine state machine, target versioning). | The business rules (`docs/domain.md`). |
| `src/backend/Application` | Commands/queries, the in-house dispatcher, pipeline behaviors, ports. Feature folders: Quotes, Jobs, Revenue, Expenses, Targets, Scorecard, Import, Identity, Tenancy. | Use cases. |
| `src/backend/Infrastructure` | EF Core/Npgsql, RLS session setup, Redis, e-mail, Excel reader (ClosedXML), OTel exporters. | Persistence and external I/O. |
| `src/backend/Api` | Internal HTTP API: JWT auth, RBAC, composition root. | Internal endpoints. |
| `src/backend/PublicApi` | Separate host: tokenized public quote view/approve only. | Public endpoints, public rate limits. |
| `src/backend/Cli` | Operator commands: `migrate`, `org create`, `user set-password`. The only code that uses the migration role and the only place where a command names its own tenant. | Operator access. |
| `src/frontend` | Vite multi-page: `app` (internal SPA) and `public-quote` (approval page). API client generated from OpenAPI. Pieces every screen shares (dialog, field, confirmation, state badge, not-found state) live in `src/shared/ui` (spec 0008). | UI. |

## Communication rules

- **CQRS dispatcher (in-house, no MediatR/Mediator library).** Commands: OpenQuote, AddRevision,
  ResolveQuote, RecordCollection, UpdateTarget, … Queries: GetScorecard, GetPipeline,
  GetRevenuePlan, …
- **Pipeline order on every command/query:** validation → authorization (RBAC) → tenant context →
  telemetry → (queries only) cache.
- A feature uses another feature only through that feature's commands/queries, never its
  internal types or tables.
- Frontend ↔ backend only over HTTP via the generated client.
- **Tenant context — two layers, two behaviors:** the database **fails closed silently** (RLS
  policy on `current_setting('app.tenant_id', true)`; empty/NULL → zero rows; `USING` **and**
  `WITH CHECK` so foreign-tenant INSERT/UPDATE is refused); the application **fails loudly** (no
  `ITenantContext` → the dispatcher pipeline and the EF interceptor throw).
- The tenant id is set with `SET LOCAL` / `set_config('app.tenant_id', …, true)` inside a
  transaction only; every DB access, reads included, runs in a transaction (EF interceptor).
- The application connects with a dedicated role: not the table owner, no `BYPASSRLS`; every
  business table has `FORCE ROW LEVEL SECURITY`. Migrations run under a separate role, in a
  separate one-shot container; its credentials never reach `Api` or `PublicApi`.
- `organizations` is the tenant itself: it has no `tenant_id` and is isolated by its own `id`.
- **The one exception: sign-in** (ADR 0002). Before the tenant is known, sign-in finds a user by exact
  e-mail through `sign_in.find_sign_in_identity`: a `SECURITY DEFINER` function owned by the
  `NOLOGIN` role `app_sign_in_lookup`, with a fixed `search_path`, returning at most one row of three
  values. `app_runtime` may only execute it, and only `SignInHandler` uses it (architecture test).
  Sign-in, renewal and sign-out then name their tenant from what they verified (the found user, or
  the signed renewal credential) and run in a normal tenant scope. Every other request takes its
  tenant from the access token's `tid` claim only; a tenant id in a header, the query or the body
  is ignored.
- **The scorecard** (`GET /api/scorecard`, spec 0003) binds nothing from the request: the
  organization, the user and the role come from the caller the token names, read in the tenant
  scope. The service computes the period in the organization's time zone; the browser's clock is
  never used.
- **The quote pipeline** (spec 0005) binds no tenant from the request either. A reference between
  tenant tables is a composite key with the tenant id (ADR 0003), so the database refuses a quote
  that points at another organization's customer or user; such an id, like any foreign id, answers
  404 exactly like an id that does not exist. A salesperson's reads are limited to their own quotes
  in the handlers; another salesperson's quote is "not found" too. Quote numbers come from one
  counter row per tenant and year, raised inside the quote's transaction.
- **Quote actions** (spec 0006: revise, send, close, and the hand-over) lock the quote row
  (`SELECT … FOR UPDATE`, under the same tenant filter and row-level security), then compare the
  version the user saw and re-check the state; a later action on a changed or closed quote is 409.
  Revisions stay insert-only for `app_runtime`; the unique `(tenant_id, quote_id, revision_no)` is a
  third guard. The quarter figures count closed quotes by their closing day in the organization's
  time zone.
- **Jobs and revenue plans** (spec 0007) bind no tenant from the request. Only the Owner opens a
  job; Finance reads every job, Sales only its own (another's is "not found"), the Viewer none. A
  job opened from a quote locks the quote, checks KAZANILDI and no job, and inserts the job and its
  revenue lines in one transaction; the job holds a unique `quote_id` (ADR 0004), so a second
  opening is 409 even at the same moment. Jobs and revenue lines are insert-only for `app_runtime`
  in this spec; job numbers come from one counter row per tenant. Overdue lines are computed from
  the month's end in the organization's time zone, never stored. The Jobs feature reads the quote it
  needs through its own port, and the pipeline learns a won quote's job number from the Jobs
  feature's query (`JobsOfQuotesQuery`), composed in the API.
- **EventLog** (spec 0012): a handler that changes money or a state calls `IEventLog.Record` before
  its save, with the values read before the domain method changes the entity; the entry is written
  by the action's own `SaveChanges` in the request's tenant transaction, so both commit or neither
  does. `event_entries` is insert-only for `app_runtime` (no UPDATE or DELETE grant) and refers to
  its job, quote, line and user through composite tenant keys. A new action that changes money or a
  state names its entry in its spec. Histories are read newest first by the time-ordered id, 50 at a
  time; times leave the service already in the organization's zone, without an offset.
- **Authorization** is default-deny: a tenant request that names no roles (`[AllowedRoles]`) is
  refused, and an architecture test turns red for one.
- A new table is covered without anyone remembering it: a test reads the database catalog and fails
  for every table without forced isolation.
- `IgnoreQueryFilters()` only in one audited place (system jobs); an architecture test forbids it
  elsewhere.
- **Cache (Redis):** scorecard aggregates keyed `tenant + period + role-set`; commands that write
  collections, expenses or targets invalidate by `tenant + period` prefix/tag (every role-set
  variant). The pipeline is deliberately uncached (freshness > speed).

## Forbidden dependencies (make them testable)

Asserted by ArchUnitNET tests in `scripts/check`:

1. `Domain` → any other project or any framework package (EF, ASP.NET, …).
2. `Application` → `Infrastructure`, `Api`, `PublicApi`, `Cli`.
3. `PublicApi` ↔ `Api` (neither references the other).
4. `Infrastructure` → `Api`, `PublicApi`, `Cli`.
5. A feature folder → another feature's internal types (only its commands/queries).
6. Frontend `public-quote` → `app` modules.
7. `IgnoreQueryFilters()` outside the one audited system-job location.
8. `Cli` → `Api`, `PublicApi`.

## Deliberately out of scope

Microservices; event sourcing; message broker; on-prem deployment; SSR; database-per-tenant;
everything listed as v1 out of scope in `docs/domain.md`.
