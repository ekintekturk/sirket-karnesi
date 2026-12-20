# ADR 0001 — Tenant isolation in two layers

- Status: Accepted
- Date: 2026-12-20

## Context
All organizations share one database. One forgotten condition in one query would show a company's
revenue to another company. Connections are pooled, so a tenant id left on a connection would reach
the next request. The check must not depend on a developer or a reviewer remembering it.

## Decision
PostgreSQL row-level security decides which rows exist for a request, and the application repeats the
same rule as an EF Core query filter. The tenant id is set per transaction only
(`set_config('app.tenant_id', …, true)`). The two layers fail differently on purpose: without a
tenant the database returns nothing and refuses writes, while the application throws.

The application account owns no table and has no `BYPASSRLS`. A second account owns the tables and is
used only by the one-shot migration step. Isolation is forced for the owner as well.

## Consequences
- A missing filter, raw SQL or a disabled filter still cannot cross the boundary.
- A missing tenant is an error someone sees, not an empty screen.
- Every database access needs a transaction, reads included: one extra round trip to set the tenant.
- Work across organizations (system jobs, sign-in by e-mail) needs its own narrow, audited way in.
- Unique rules across organizations work, because indexes do not follow row-level security, but their
  errors must not reveal the other organization.

## Alternatives considered
- **Query filter only:** one `IgnoreQueryFilters()` or one raw statement breaks it silently.
- **Row-level security only:** a missing tenant would look like an empty company, and defects would
  be found late.
- **A database or schema per organization:** the strongest boundary, but migrations, connections and
  cost grow with every small customer.
- **A session-level tenant id:** it survives on a pooled connection; safe only while the pool resets it.

## Revisit triggers
- The extra round trip or the policies show up in the measured response times.
- A customer needs physical separation by contract.
- System jobs need so many exceptions that the exception becomes the rule.
