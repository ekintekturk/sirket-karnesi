# ADR 0003 — A reference between tenant tables uses a composite key with the tenant id

- Status: Accepted
- Date: 2026-12-25

## Context
Spec 0005 adds the first tables that point at each other: a quote names a customer, a responsible
user and its creator; a revision names its quote. Row-level security (ADR 0001) hides other tenants'
rows from every query, but PostgreSQL checks a foreign key without row security. With a key on `id`
alone, a request carrying another organization's customer id would be accepted by the database: the
quote would belong to A and point at B's customer. The application looks the customer up first, but
the database must refuse it as well, since one forgotten check would otherwise join two tenants.

## Decision
Every referenced tenant table has an alternate key `(tenant_id, id)`, and every reference between
tenant tables is a composite foreign key `(tenant_id, <ref>_id) → (tenant_id, id)`. The row's own
`tenant_id` is fixed by row security (`WITH CHECK`), so the reference can only reach a row of the
same tenant. A refused reference is answered like an id that does not exist (404). The quote number
counter is one row per tenant and year, raised by an upsert inside the quote's transaction, under the
same row security.

## Consequences
- Buys: a reference across tenants is impossible in the database, not only unlikely in the code;
  `QuotePipelineIsolationTests` inserts such rows as the application account and expects the refusal.
- Costs: one extra unique index per referenced table and wider foreign keys; every new reference must
  follow the pattern (`docs/conventions.md`, T17), which the isolation tests of each spec check.
- Concurrent openings in one organization wait briefly for the counter row; a rolled-back opening
  leaves no gap.

## Alternatives considered
- **Single-column keys and an application check only** — one missing check joins two tenants; the
  database would not notice.
- **A trigger that compares tenant ids** — the same guarantee in code that is harder to read and to
  test than a key.
- **A database sequence per tenant for numbers** — sequences are not transactional (gaps on rollback)
  and cannot be created per tenant cheaply.
