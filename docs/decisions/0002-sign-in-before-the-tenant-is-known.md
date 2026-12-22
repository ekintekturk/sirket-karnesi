# ADR 0002 — Sign-in finds the user before the tenant is known, through one narrow database function

- Status: Accepted
- Date: 2026-12-21

## Context
Since ADR 0001 every read of a business table runs inside a tenant scope, enforced by the EF query
filter and by PostgreSQL row-level security with `FORCE`. Sign-in cannot do that: the user types an
e-mail and a password, and the tenant is what we are trying to learn. Some read across tenants is
unavoidable; the question is how small, how visible and how testable it can be (spec 0002, R7,
AC-13).

## Decision
Sign-in calls `sign_in.find_sign_in_identity(normalized_email)`, a `SECURITY DEFINER` function owned
by `app_sign_in_lookup`, a role that cannot log in, owns no table and has no `BYPASSRLS`. The role
has column rights on `users (id, tenant_id, password_hash, normalized_email)` and one read policy of
its own. The function has `search_path = pg_catalog, pg_temp`, names `public.users` with its schema,
compares the e-mail exactly and returns at most one row: user id, organization id, password hash.
`app_runtime` may only execute it. Only `SignInHandler` uses the port; renewal carries its tenant
inside the signed credential, so it needs no second exception.

## Consequences
- Buys: one exception in the whole system, readable in one migration, proven by tests at three
  levels: the catalog test accepts exactly this policy, `SignInLookupTests` shows a list, a pattern,
  another column and a planted `pg_temp` table are all unavailable, and an architecture test turns
  red when any other code uses the port.
- Costs: the database init script owns a third role, created only on an empty volume, so an
  existing local stack is removed once. Anyone who can run code as `app_runtime` can test whether an
  exact e-mail exists; the limits of spec 0002 (R4) and the equal answers (R5) keep that from being
  useful through the API.
- The e-mail is unique across all tenants; a person in two organizations needs two addresses.

## Alternatives considered
- **A tenant chosen by the user (subdomain or organization field)** — moves the problem to finding
  the organization by name, adds a step for every user, and leaks which organizations exist. Out of
  scope for spec 0002.
- **A connection as a role with `BYPASSRLS` for sign-in** — puts a second, all-seeing credential in
  the API process; one bug away from every tenant's data.
- **A separate table of e-mails without row-level security** — a copy to keep in step with `users`,
  and a table the catalog test would have to exempt as a whole.

## Revisit triggers
- A second need to read before the tenant is known (invitations, password reset).
- Sign-in by subdomain or SSO, which tells the tenant up front.
- A person who needs one address for several organizations.
