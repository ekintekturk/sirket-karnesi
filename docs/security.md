# Security

> Baseline rules agents must honor in every plan and review. Decided at bootstrap (2026-12-20).
> Sensitive areas are listed in `docs/domain.md`.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Local: `dotnet user-secrets` or `.env`; environments: environment variables / a secret store.
- Secret scanning (gitleaks) runs in CI on every push and PR.
- The repository is **public**: CI uses `pull_request`, never `pull_request_target`; workflow
  `permissions: contents: read` unless a job needs more.

## Input & output
- Validation at every boundary (FluentValidation in the pipeline); parameterized queries/ORM only (A03).
- **Excel import:** `.xlsx` only (`.xls`, `.xlsm` refused); ≤ 10 MB; an uncompressed-size limit
  (zip bomb); formula cells refused, formulas never evaluated; text starting with `= + - @`, tab
  or CR accepted but flagged, and escaped with a `'` prefix on any future spreadsheet export.
  Reader: ClosedXML.
- Headers: HSTS, strict CSP (no inline script), `X-Content-Type-Options: nosniff`,
  `Referrer-Policy: no-referrer`; public page `frame-ancestors 'none'`. CORS only for listed origins.
- Errors: `ProblemDetails`, no stack traces or internals in production (A05). Separate config per
  environment; config differences are scanned in check (T13).
- Never logged: passwords, access/refresh tokens, public link tokens, personal data.

## AuthN / AuthZ
- **Default deny.** Every command/query passes the RBAC behavior in the pipeline
  (`docs/domain.md`, RBAC matrix); not visible → 404, visible but not permitted → 403.
- Passwords: ASP.NET Core Identity password hasher (PBKDF2-HMAC-SHA512).
- Access token: JWT, 15 minutes, held in memory only in the frontend (no localStorage).
- Refresh token: 14 days, `httpOnly` + `Secure` + `SameSite=Strict` cookie, rotated on every use,
  reuse revokes the token family, stored hashed.
- Google / Microsoft sign-in via OIDC; enterprise SSO is v2.
- **Login protection:** lockout on the account + IP pair, progressive delay per account (no plain
  account lockout — it is a DoS vector), plus a global per-IP limit. Starting values (calibrated
  with the pilot): 5 failures on a pair → 15 minutes.
- **Public quote link** (sensitive area 3): 256-bit random token, only its SHA-256 hash stored,
  never logged; default lifetime 21 days; bound to one quote; closed on WON/LOST/ABANDONED.
  The token travels in the URL **fragment** (`#`), never in the path or query; the frontend reads
  it, removes it with `history.replaceState`, and sends it in the request body to `PublicApi`.
  Views and approvals are written to EventLog with IP + timestamp; the approval record (revision,
  amount, IP, user-agent, timestamp) is immutable.
- **Rate limiting:** public endpoints per IP 30/min and per token 10/min (bounds 10–120 and
  5–60, token lifetime bounds 1–90 days; 429 on breach); login thresholds above; per-user fair-use
  limit on the internal API.
- **Personal data (KVKK):** data minimization; no personal data in logs; tenant data deleted or
  anonymized on tenant deletion. IP/user-agent in approval records and EventLog are personal data:
  retention period [OPEN] (backlog B-4); on expiry they are anonymized, not deleted (append-only).
  Hosting region [OPEN] (backlog B-3, legal review).

## Dependencies
- Allowed licenses: MIT, Apache-2.0, BSD, ISC, MS-PL. GPL/AGPL only with an ADR. Commercially
  licensed packages are forbidden (e.g. MediatR ≥ 13, FluentAssertions ≥ 8, AutoMapper ≥ 15).
- A new dependency is named, with its reason, in the spec/plan that introduces it; the reviewer
  checks license, maintenance and known CVEs.
- Lock files are committed (`packages.lock.json`, `pnpm-lock.yaml`).
- Vulnerability scan (`dotnet list package --vulnerable`, `pnpm audit`) in the full profile and CI.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase. In this project the reviewer always checks: tenant isolation (both
layers), RBAC on every new endpoint, 404-vs-403, token/secret logging, and OWASP A01/A03/A05/A07/A09.
