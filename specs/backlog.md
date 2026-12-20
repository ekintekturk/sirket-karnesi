# Backlog — deferred findings

Findings triaged as **defer**: real, but fixed later by decision (`workflows/feature-development.md`,
step 7) — a human's, or `auto` by the Approvals rule (a Low/Info finding still reported after
fix-2 lands here with `Deferred by: auto`). Nothing lands here without that decision; noise is rejected in the triage record, not parked here.

- A criterion moved out at the ship gate (R-08, `→ moved to B-<n>`) lands here too, by the
  human's ship decision; the entry names the spec and criterion.
- One entry per finding, newest last. Delete the entry in the commit of the work that closes it.
- An entry that grows into new behavior becomes a spec (`specs/active/`), not a fix.

<!-- Format (labels stay English):
- **B-<n>** — <finding, one line> — Source: spec <NNNN>, review round <n> (<file:line>) — Severity: <…>
  — Recommendation: <the reviewer's action> — Deferred by: <name, or auto>, <YYYY-MM-DD>, <why>
  A decision deferred at bootstrap (its REPORT) uses Source: bootstrap <YYYY-MM-DD>.
-->

- **B-11** — CI job on pushes to `main` that runs `docker compose up --build` and smoke-tests the started application — Source: spec 0001, plan approval (AC-1) — Severity: High — Recommendation: **first in line**; a GitHub runner has no Docker cache, so this job also proves the image build from scratch, which VERIFY of 0001 did not; a separate job with its own timeout that waits for the ready state and always tears the environment down — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, AC-1 is proven by observation at VERIFY until then
- **B-1** — Scorecard components by role: Finance has no Target access, Sales no Expense access, yet both read the Scorecard — Source: bootstrap 2026-12-20 — Severity: High — Recommendation: filter components server-side in `GetScorecard`, cache key includes the role set; decide in the Scorecard spec's ANALYZE (sensitive area 2) — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, needs the Scorecard spec
- **B-2** — Legal value of the public quote approval (not an e-signature) — Source: bootstrap 2026-12-20 — Severity: Medium — Recommendation: legal opinion + sales decision; until then the page states "order confirmation, not e-signature" (BR-22) — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, legal review
- **B-3** — KVKK hosting region (cross-border transfer of personal data) — Source: bootstrap 2026-12-20 — Severity: High — Recommendation: legal opinion before the first pilot goes live — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, legal review
- **B-4** — KVKK retention period of IP/user-agent in approval records and EventLog — Source: bootstrap 2026-12-20 — Severity: Medium — Recommendation: decide a period; on expiry anonymize the fields (rows stay, append-only) — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, legal review
- **B-5** — Accrual basis as a tenant parameter for service companies (v1 is cash basis) — Source: bootstrap 2026-12-20 — Severity: Low — Recommendation: revisit after pilot (v3 candidate) — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, out of v1 scope
- **B-6** — Month-close lock (v1: no lock, EventLog only) — Source: bootstrap 2026-12-20 — Severity: Low — Recommendation: decide from pilot feedback — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, needs pilot data
- **B-7** — More target metrics (new job count, margin, collection rate) — Source: bootstrap 2026-12-20 — Severity: Low — Recommendation: after v1 — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, out of v1 scope
- **B-8** — Pricing model (per tenant vs per user) — Source: bootstrap 2026-12-20 — Severity: Low — Recommendation: sales decision; no code impact in v1 — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, business decision
- **B-9** — Gross (VAT-included) display option — Source: bootstrap 2026-12-20 — Severity: Low — Recommendation: after v1; v1 shows VAT-excluded only — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, out of v1 scope
- **B-10** — Calibrate rate limits, token lifetime and login thresholds with the pilot (starting values in `docs/security.md`) — Source: bootstrap 2026-12-20 — Severity: Medium — Recommendation: review after 2 pilot weeks; the configuration test keeps them within bounds — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, needs pilot data
- **B-12** — The anonymous status endpoint opens a new database connection per request, without a limit — Source: spec 0001, review round 1 (I-3) — Severity: Medium — Recommendation: cache the answer for a few seconds or rate-limit it before the service gets a public address — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, deployment is out of scope of 0001
- **B-13** — Accessibility details: focus ring contrast below 3:1 on white and on the active menu item; the status region reappears together with its text after an error — Source: spec 0001, review round 1 (I-4) — Severity: Low — Recommendation: fix both with the first real screen (spec 0003) — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, no criterion of 0001 depends on it
- **B-14** — Forbid `float`/`double` in money types by tooling — Source: spec 0001, review round 1 (L-7) — Severity: Medium — Recommendation: add the architecture test with the first money type; today there is none to check — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, no money type exists yet
- **B-15** — Feature order after 0001–0003: 1) Customers + Quote pipeline (a quote needs `customer_id`), 2) Jobs and Revenue, 3) Expenses, 4) Excel import (the brief makes it mandatory in v1; it imports customers, open quotes and expenses only), 5) Targets, 6) Filled scorecard, 7) Public quote approval — Source: human decision, 2026-12-20 — Severity: Medium — Recommendation: open each spec in this order; the e2e and load steps of `scripts/check.conf` arrive with 7 — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, each item gets its own spec
- **B-16** — No test covers the page's 10 s request limit (`SystemStatus.tsx`) — Source: spec 0001, VERIFY round 1 (L-2) — Severity: Low — Recommendation: a component test with fake timers and a request that never answers — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, a stopped dependency answers within seconds
- **B-17** — No automated test notices if the closed phone menu stays visible — Source: spec 0001, VERIFY round 1 (L-3) — Severity: Low — Recommendation: hide it with the `hidden` attribute or check it in the first browser test — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, proven by screenshot today
- **B-18** — The feature contract test refuses two legitimate shapes: a generic result type of a feature (`Page<Row>`) and a request nested in a static class — Source: spec 0001, review round 4 (L-11) — Severity: Low — Recommendation: compare the generic definition's name, use `IsVisible`, add a positive case for each; do not loosen the test — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, belongs to the first feature that calls another
- **B-19** — The public page could reach `app` code through a new third folder — Source: spec 0001, VERIFY round 2 (I-2) — Severity: Low — Recommendation: let `public-quote` import only from itself and `shared` — Deferred by: Ekin Ilgın Tektürk, 2026-12-20, belongs to the public quote spec
