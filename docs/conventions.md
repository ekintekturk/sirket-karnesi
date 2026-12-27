# Conventions

> Only rules that are real: every rule here should be either enforced by tooling (preferred) or
> checked in review. Aspirations don't belong here.

## Language
- Chat language (interviews, sessions): Turkish (`tr`)
- Document language (docs/, specs, plans, ADRs, review and verify reports): English (`en`)
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: English, using the canonical terms of
  `docs/domain.md`. No Turkish identifiers.
- UI text: Turkish, kept in a resource file from day one (single language in v1).
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.

## Language & framework versions
- .NET 10 (LTS), C# 14, ASP.NET Core 10, EF Core 10 + Npgsql — pinned in `global.json` and NuGet
  Central Package Management (`Directory.Packages.props`).
- PostgreSQL 18, Redis 8 (Docker Compose locally, Testcontainers in tests).
- Node 24 LTS; pnpm pinned by `package.json` `packageManager`, run through `corepack` (no global
  pnpm). React 19, TypeScript strict, Vite.
- Exact patch versions are pinned in `Directory.Packages.props`, `package.json` and the lock files.
- TypeScript stays on 5.9 until `typescript-eslint` and `openapi-typescript` support 7.

## Naming
- C#: .NET conventions, enforced by `.editorconfig` + `dotnet format`.
- Database: `snake_case` (EFCore.NamingConventions).
- TypeScript: ESLint + Prettier.
- Commit scopes = module names: `quotes`, `jobs`, `revenue`, `expenses`, `targets`, `scorecard`,
  `import`, `identity`, `tenancy`, `public-quote`, `web`, `infra`, `ci`, `docs`.

## Error handling
- Domain rule violations return `Result<T>` with an error code; exceptions are for the unexpected.
- API errors are RFC 9457 `ProblemDetails`: validation → 400 (field errors); domain rule → 422;
  concurrency/stale revision → 409; resource not visible (other tenant or outside read scope) →
  **404**; visible but action not permitted → **403**.
- No stack traces or internal details in responses (A05). Structured logs; tokens, passwords,
  public link tokens and personal data are never logged.

## Data rules
- Money: `decimal` ↔ `numeric(18,2)`; float/double forbidden (`docs/domain.md` invariants).
  Amounts cross the API as culture-invariant strings (`"1234.50"`); `tr-TR` formatting (thousand
  separators, no kuruş by default on input) exists only in the frontend.
- Technical timestamps: `timestamptz`, UTC, produced only by `TimeProvider.GetUtcNow()`.
- Business dates (collection date, due date): `DateOnly`/`date`, interpreted in
  `Organization.time_zone` (default `Europe/Istanbul`). Period `YYYY-MM` is the `Period` value
  object.
- No `DateTime.Now`/`UtcNow` in code — inject `TimeProvider`.
- Concurrency: lock the row (`SELECT … FOR UPDATE`), then compare the version the client saw and re-check the state (T19); conflict → 409.
- Append-only entities are never updated or deleted; other records are archived (soft delete).
- Server-side formatting/parsing uses `CultureInfo.InvariantCulture`.

## Known traps
- T1 Display numbers via `MAX()+1` collide under concurrency — use a per-tenant counter row under a row lock — from bootstrap.
- T2 RLS + connection pool: a session-level `SET` leaks the previous tenant — only `SET LOCAL`/`set_config(…, true)` inside a transaction — from bootstrap.
- T3 RLS is bypassed by the table owner and `BYPASSRLS` roles — app role is neither; `FORCE ROW LEVEL SECURITY`; policies have `USING` and `WITH CHECK` — from bootstrap.
- T4 Turkish system culture: `decimal.ToString()` gives `"1234,50"` — `InvariantCulture` on the server — from bootstrap.
- T5 Turkish-I: `"i".ToUpper()` is `"İ"` in tr-TR — use `ToUpperInvariant`/`ToLowerInvariant` and `StringComparison.Ordinal` — from bootstrap.
- T6 JavaScript `number` is a double — frontend never computes money; amounts are strings — from bootstrap.
- T7 Testcontainers' Ryuk container outlives the run (residue) — disable Ryuk, dispose containers explicitly in fixtures — from bootstrap.
- T8 `IgnoreQueryFilters()` silently drops tenant isolation — only in the one audited location (architecture test) — from bootstrap.
- T9 Exact-key cache invalidation misses role-set variants — invalidate by `tenant + period` prefix/tag — from bootstrap.
- T10 Npgsql refuses `DateTimeKind.Unspecified`/`Local` for `timestamptz` — only `TimeProvider.GetUtcNow()` — from bootstrap.
- T11 .NET build servers survive check (MSBuild node reuse, Roslyn/MSBuild server) — `-nodeReuse:false`, `DOTNET_CLI_USE_MSBUILD_SERVER=0`, `-p:UseSharedCompilation=false` — from bootstrap.
- T12 Windows checkouts lose LF and the executable bit — `.gitattributes` keeps LF; `git add --chmod=+x` for scripts — from bootstrap.
- T13 Low test-profile rate limits mask production config — a configuration test reads the deployed `production`/`staging` files: rate limits and token lifetime enabled and within bounds (A05) — from bootstrap.
- T14 `dotnet` CLI text is localised: set `DOTNET_CLI_UI_LANGUAGE=en` before parsing it — from spec 0001.
- T15 A limiter whose check and count are split around slow work (a password hash) lets parallel requests through — reserve in the same atomic step that checks; test with requests sent at once — from spec 0002.
- T16 A revoke under READ COMMITTED misses a row another transaction is inserting — take one lock per owner (`pg_advisory_xact_lock`) first in every writer, then read again — from spec 0002.
- T17 A single-column foreign key between tenant tables lets a row point at another tenant's row (foreign-key checks ignore row security) — reference `(tenant_id, id)` with a composite key (ADR 0003) and test the cross-tenant insert as the application account — from spec 0005.
- T18 A refused `SaveChanges` inside our tenant transaction does not spoil it: EF Core saves under a savepoint and rolls back to it, so the same scope can still read (`PipelineStoreTests`) — clear the change tracker, then read the conflicting row; a raw command outside `SaveChanges` gets no savepoint — from spec 0005.
- T19 Check a row's state only after taking its lock (`LockQuoteAsync`), never before: under read committed, a check made before the lock reads a state another action may have changed while you waited; and a lock alone does not refuse a stale action that is still allowed (a second revision), so compare the version the user saw too (`QuoteConcurrencyTests`) — from spec 0006.
- T20 `Enum.TryParse` accepts numbers, surrounding spaces and comma lists (OR-ed into one value), even for an enum without `[Flags]`, and `Enum.IsDefined` then passes: match a name from the request exactly with `StringComparison.Ordinal` (`QuotePipelineEndpoints.TryName`, `Roles.TryParse`) — from spec 0006.
- T21 PostgreSQL `lpad`/`rpad` cut a longer string to the given width (`lpad('10000', 4, '0')` is
  `'1000'`), so a format check with a fixed width refuses the value that outgrows it: write
  `lpad(x, greatest(4, length(x)), '0')` when the width may grow (spec 0007, review M-1).

## Agent work
- **Subagent models** (`.claude/agents/`; a call may pass a cheaper model, never a costlier one
  unasked):
  - Opus: the first review of every feature, the first review in a sensitive area, and VERIFY in a
    sensitive area.
  - Sonnet: VERIFY outside a sensitive area, the re-review of a fix diff, rounds that change
    documents only.
  - Haiku: mechanical work — reading CI logs, git chores, commits, merges (`mechanic` agent).
  - The triage record names the model of each round: one line `Model: <agent> <model>` under the
    round's heading in the plan's `## Triage`, written with the next commit on the plan.
- **Reading output:** read only the result and error lines of `scripts/check`, `scripts/gate` and CI
  logs first (`tail`, `grep -E "CHECK|failed|error"`); open the details only when a result is red
  or unclear.
- **Self-critique** is for specs only (full and mini, `prompts/spec.md`); plans, clarify notes,
  triage, reports and other analyses get none.

## Enforced by tooling
- Compiler: nullable reference types on, warnings as errors.
- `dotnet format --verify-no-changes`, ESLint, Prettier, `tsc --noEmit` (TypeScript strict).
- ArchUnitNET: forbidden dependencies (`docs/architecture.md`), `IgnoreQueryFilters()` location.
- Analyzer/banned-API list: `DateTime.Now`, `DateTime.UtcNow`, culture-sensitive `ToUpper()`/`ToLower()`.
  `float`/`double` in money types is checked in review until the first money type brings its test (B-14).
