# Testing

> Filled at bootstrap (2026-12-20). Stack: .NET 10 / React 19 / PostgreSQL 18 / Redis 8.

## The contract
- Every acceptance criterion maps to at least one test (criterion ↔ test map lives in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- The whole suite runs inside `scripts/check` — one command, everywhere.

## Frameworks & layout
- **.NET:** xUnit v3 + Shouldly (FluentAssertions ≥ 8 is commercial — forbidden). Tests in
  `tests/backend/<Project>.Tests`; trait `Category=Integration` marks tests that need Docker
  (fast runs `Category!=Integration`, full runs `Category=Integration` — split by selector).
- **Database/cache:** Testcontainers with real PostgreSQL 18 and Redis 8. SQLite and EF
  in-memory providers are **forbidden** (RLS, `FORCE`, `WITH CHECK`, `SET LOCAL` only exist in
  PostgreSQL). Ryuk disabled; containers disposed explicitly in fixtures (Known trap T7). Each run
  uses a fresh container — no data reaches the next run.
- **API:** `WebApplicationFactory` for `Api` and `PublicApi` separately (the real pipeline runs).
- **Architecture:** ArchUnitNET (`docs/architecture.md`, Forbidden dependencies).
- **Frontend:** Vitest + React Testing Library + MSW, in `src/frontend/**/__tests__`. UI states
  (empty, loading, error, success, no permission) are proven at this layer.
- **e2e:** Playwright, Chromium only, `--workers=1`, headless; full profile only. `scripts/e2e`
  owns the app-under-test lifecycle: starts `Api`, `PublicApi`, the built frontend and the
  Testcontainers, and stops all of them in the same step, on failure and timeout too, keeping
  the exit code.
- **Load:** k6. Behavior checks (429 on limit breach) in the full profile; latency thresholds
  (scorecard p95 < 800 ms cached / < 2 s cold) enforced only on the **reference runner: the
  GitHub-hosted standard `ubuntu-latest` runner** of this repository's CI.
- **Deterministic mode:** `FakeTimeProvider` (tests) / `TEST_CLOCK` env var (e2e app);
  `TZ=Europe/Istanbul`; culture fixed per test (formatting tests set `tr-TR` explicitly); seeded
  data and seeded randomness (token generation excepted: only length/entropy is asserted); CSS
  motion off (`prefers-reduced-motion` in Playwright and an app test-build switch); low rate-limit
  thresholds in the test profile so 429 triggers fast (T13 guards production config).
- **Screenshots for UI criteria:** Playwright script outside check, in a temp directory (Evidence
  for UI criteria).
- No coverage percentage gate; every acceptance criterion maps to a test.

## What must be tested
- Every business rule BR-n and every invariant of `docs/domain.md` (append-only revisions,
  revenue lines sum to the contract amount, no float money).
- **Isolation regression suite** (every PR): for every endpoint, a neighbor tenant's id → 404.
  Generated from the endpoint list, so a new endpoint cannot stay untested.
- **RBAC matrix:** table-driven, every role × every endpoint. An allow-list: the exact list is
  the behavior (Protected-tests rule, "Lists that grow" exception).
- **RLS:** a single-connection pool does not carry a tenant to the next tenant-less query (0
  rows); `WITH CHECK` refuses foreign-tenant INSERT/UPDATE, proven via Excel import; `FORCE ROW
  LEVEL SECURITY` on every business table; the app role has no `BYPASSRLS` and owns no table; no
  tenant context → the application throws.
- **Cache:** the scorecard cache key includes the role set — Finance never receives the Owner's
  cached scorecard; collection/expense/target writes invalidate every role-set variant.
- **Boundaries:** overdue starts the day after the period ends; collection at the month boundary
  in `Europe/Istanbul` (30 Nov 23:30 local → November; the first instant of December →
  December); installment rounding remainder; concurrent display-number allocation.
- **Public quote:** stale revision → 409; idempotent single approval; link closed on WON/LOST/
  ABANDONED and on expiry; token never logged.
- **Excel import:** formula cells refused; `= + - @`/tab/CR-leading text flagged; `.xls/.xlsm`,
  oversize and zip-bomb files refused; rows written only with the current tenant.
- **Configuration (A05):** deployed `production`/`staging` config has public rate limits and token
  lifetime enabled and within bounds (public per IP 10–120/min, per token 5–60/min, token
  lifetime 1–90 days).
- Forbidden dependencies (architecture tests).
- **e2e (budget: 1 journey, ≤ 3 minutes):** public quote approval — Sales sends a quote, the link
  is created, the customer opens it without login and sees the revision chain, approves, the Job
  opens; expired-token page; 429 message on limit breach. Over budget, no e2e is added: the test
  goes a layer down.

## Test layers
1. **The cheapest test that proves the criterion.** Unit first, then component or integration
   (UI states render in component tests), and a browser end-to-end test only for what no lower
   layer can prove. A test sits at the lowest layer that fails for the right reason.
2. **e2e is optional, and budgeted.** ANEW does not require end-to-end tests. A project that
   has them names at bootstrap the few critical journeys they cover and a budget (journeys and
   minutes, under "What must be tested"). Over budget, no e2e test is added: the next test goes a
   layer down, or an existing one moves down.
3. **What exists runs in check.** Every test, e2e included, is a check step — slow suites
   full-only (Two speeds). A suite outside check costs its upkeep and proves nothing: it is never
   evidence, and nobody sees it break.
4. A UI criterion also needs a screenshot against the spec's User experience (Evidence for UI
   criteria). The agent captures it and the human judges it at SHIP. The screenshot is no reason
   for an e2e test: the states are tested at the lowest layer that can (rule 1).
5. **The clean-build smoke job is CI, not a check step.** `scripts/smoke` (job `smoke`, spec
   0004) proves the images build from nothing and a real sign-in works on the started environment.
   It needs a free Docker host and minutes of build, so it is not in `scripts/check`; its shape is
   pinned by `CiWorkflowTests` (fast). Its run on the pull request is the evidence.

## Protected-tests rule
Weakening asserts, deleting, or skipping tests to reach green is forbidden. A red test triggers
`prompts/recovery/red-test.md` (R-02) — first decide what is wrong: code, test, or spec.

**Lists that grow.** A list that later work extends (navigation, menus, report columns):
- its test asserts what its criterion needs — the items it adds, in order where order matters —
  not the whole list, unless the exact list is the behavior;
- when a shipped test pins an exact list and a criterion of the new spec adds an item, adding
  that item to the expected list is an allowed edit: it removes no expectation. It is on the
  plan's file list and named in the commit message; no spec revision is needed;
- except where the list's exactness is itself the behavior — an allow-list (roles, permissions,
  accepted values: "nothing else is accepted") or any list in a sensitive area (`docs/domain.md`).
  There an added item removes the expectation that it is refused, so that change is its own
  mini-spec (CHANGE lane, `workflows/change-request.md`) — even when a feature spec needs it —
  with `Supersedes: <NNNN>/AC-x` naming the shipped criterion; the shipped spec stays as it is;
- removing or loosening an expectation stays forbidden, and reordering an exact list changes
  behavior — it needs the criterion that orders it.

## Characterization tests
Before refactoring untested code (`workflows/refactor.md`) and for brownfield change requests
(`workflows/change-request.md`, Preserved behavior), pin the current behavior first — warts
included. They are written from observation, not from what the code "should" do.

## Evidence for UI criteria
A screenshot is evidence for a UI criterion; for change requests, before/after screenshots that
also show the preserved behavior. Tests prove the states (Test layers 1); the screenshot is the
human's visual sign-off.

**The agent captures, the human looks.**
1. **Capture.** The session running VERIFY captures one screenshot per screen and state listed in
   the spec's User experience:
   - with a scripted, headless browser (the tool is the project's choice);
   - with the app in its deterministic mode (Determinism) and its data stubbed;
   - with the script and the images outside the repo and outside check, in a temporary directory
     that is deleted after the SHIP gate. They are never stored in the repo (Evidence policy).
2. **Look.** The SHIP gate shows them as one gallery (state → image). The ship approval covers
   looking at them; it is not a separate decision. The evidence table records `S-1…S-n
   agent-captured, judged by <name> at SHIP, <date>`.
3. **PR.** With a PR, the human may attach the screenshots before the gate closes; without one,
   the gate is enough.
4. **Fallback.** A human captures a state only when the agent cannot reach it (a real device, an
   external system), and the table says so.

A screenshot proves a criterion only against the spec's "User experience": every state it lists
(empty, loading, error, success, no permission), compared with the linked design if there is one.

**Scope.** Desktop screens (Teklif Hattı, İşler ve Gelir and the like) are captured at 1280 px only;
the scorecard also at 390 px (the brief: it must read on a phone). Only the screens this feature
changes are captured and looked at; shipped, unchanged screens are not captured again.

## Evidence policy
1. **Evidence is referenced, not stored.** Each acceptance criterion's evidence is a pointer: the
   test's name and the command that reproduces it (`./scripts/check`). The criterion ↔ evidence
   table in the spec/plan is the only evidence artifact that lives in the repo.
2. **Reproducible evidence is never filed.** No saved check output, console dumps, coverage reports
   or log copies in the repo — git history and CI runs already archive every execution.
3. **Non-reproducible evidence** (a human-captured screenshot, a one-off measurement, an
   external-system confirmation) goes into the pull request (description or attachment), or,
   with no PR, is shown at the SHIP gate; the evidence table links to it or names it. It is the
   exception, not the rule. Agent-captured screenshots follow Evidence for UI criteria.
4. **Never clone or copy the repository inside its own working tree.** Clean-clone verification
   runs in a temporary directory outside the repo; only the one-line result (command + green/red)
   is recorded in the evidence table. The clone is always deleted, never kept.
5. **There is no `evidence/` (or `.evidence/`) directory in this workspace.** An agent that feels
   the need to create one is about to violate rule 1. `scripts/doctor` warns on both violations.

## Resource hygiene
1. **A check run leaves nothing running.** No survivors of any kind: build/compile daemons,
   package-manager services, test hosts and parallel workers, watch modes, browsers, the application
   under test, containers or emulators started for the run. Agents run check an order of magnitude
   more often than humans; per-run residue compounds into machine starvation.
2. **The residue test** (the rule's definition, not advice): run `./scripts/check` twice back to
   back; after each run, no process that check started is still alive. `./scripts/residue` runs
   it (`--fast` for the fast profile) and judges every new survivor by its parent chain:
   - an orphan (parent gone, or handed to init or a subreaper) is check's, named with its
     command line;
   - a process under a live parent from before the first run (another session, an OS service)
     is listed as "not from check" with its parent and never fails the test, so no idle machine
     is needed. The known limit: work a step hands to a process that ran before the first run
     (an earlier daemon, a browser a URL opener reuses) counts as not from check too.
   Memory is reported, not judged. Kernel threads (`[kworker/…]` on Linux) are left out: no step
   can start one. Zombies still count. The agent runs both profiles whenever `scripts/check.conf`
   changes. That is part of BUILD's Done, never an acceptance criterion. The gate shows one line,
   `Residue: clean (fast + full)`. A human decides only on RESIDUE FOUND, given the leaking step
   and a proposed fix.
3. Warm-process caches trade memory for speed for humans who build rarely; with an agent, trade the
   seconds back for a flat memory profile.
4. Interactive modes (watchers, dev servers, REPLs) never belong in check. e2e, where a project
   has it, runs single-worker and headless by default; one component owns the app-under-test
   lifecycle — started for the run, stopped at the end, including on failure and timeout.
5. **Data counts too.** Every run starts from a known state: what a run writes — database rows,
   files, queues, uploaded objects — never reaches the next run, also after a run killed halfway.
   Use a fresh database (or schema) per run, or seed and clean up inside the same step, keeping its
   exit code. The residue test measures processes and memory only; tests that pass on a clean state
   and fail on a used one are this rule failing, not the code (R-02, environment first).

## Two speeds, one contract
1. `./scripts/check` is still the one way to ask "is this good?"; `--fast` is a speed of the
   contract, not a second contract.
2. **Fast green is a working state; only full green is evidence.** Per step, per finding, per
   iteration → `--fast`. Segment exits, PROVE steps, recovery-ramp exits, the verify table and CI
   → `CHECK GREEN (full, …)`. `scripts/doctor` warns when a shipped spec, or in CI the pull
   or merge request description (GitHub's event, or `./scripts/ci --description <file>` on any host), shows `CHECK GREEN (fast, …)` and no `(full, …)`.
3. Fast: compile and the quick tests (unit, lint). Full only: long integration suites, e2e, and
   any single step over ~a minute — the minute is a per-step threshold, not a total for the fast
   profile; fast has no fixed total. Bootstrap decides per stack and tags the steps `[fast]` in
   check.conf. When fast grows too long to iterate with, take steps out in this order: lint
   first, then formatting, then unit tests; compilation stays longest.
4. **Split a test step by a selector, never by a list.** The fast step selects with a filter
   (a category, trait, tag or namespace) and the full-only step runs the same filter inverted,
   so "fast ∪ the rest = every test" holds by construction: a test added later still runs in
   one of them. Splitting by naming projects or files leaves a silent hole — a new one that is
   not added to check.conf runs in neither profile while check stays green.
5. Durations come from check itself (`<== <step> (n s)` per step, the total in the green line).
   Decide a split, or report a profile's duration, on the median of at least 3 runs — single
   runs vary too much to decide on.
6. **A full green is evidence for its commit — run it once.** When `CHECK GREEN (full, …)` exists
   for the exact commit at hand (the builder's handoff, or a CI run), review, verify and the gates
   cite it — the line, plus the CI run link and its commit SHA, which must equal HEAD — instead of
   running full again. A new commit needs a new full run — with one exception: a commit whose
   diff against the commit with the cited full green touches only `specs/` (the ship commit:
   spec moved to done/, criteria ticked, evidence table, scorecard) inherits that green — once
   `./scripts/doctor --strict` has judged the ship itself before it is committed, output shown
   (the inherited green never saw the move or the ticks). The evidence names both SHAs and the
   proof: `git diff --name-only <green-sha> HEAD -- . ':!specs/'` prints nothing (a tree diff;
   the green commit need not be an ancestor, e.g. after a squash-merge).
7. **Writing one test runs that test.** While writing or fixing a single test, run it alone with
   the test tool's own filter, without the suites that depend on it. That is authoring, never
   evidence; `scripts/check` stays the way to ask "is this good?". Repeat runs are for the
   flaky-test hunt only (R-03).
8. **Before a push, run the touched area.** `--fast`, plus the full-only tests that cover what
   changed (the touched module's integration tests; the touched journey's e2e test, if there is
   one), selected with the test tool's own filter. Failures that only show against real
   infrastructure or in a real browser then surface in minutes, not after a CI round, a review
   and a triage. Like rule 7 this is authoring, never evidence. When CI runs the full profile on
   the pushed commit, that run is the full green (rule 6): do not also run full locally before
   pushing.
9. **A step states what it needs of the machine.** A step that needs a toolchain version, a
   container runtime or a service gets `requires <step>: <command>` in check.conf — a command the
   project writes, exit 0 = met; ANEW names no tool (ANEW-0011). check runs them before the first
   step (unmet → red, never skipped); doctor says which profile this machine can run. A profile
   that cannot run here is decided at bootstrap or plan time, not found at BUILD's end (R-13).

## Determinism
Flaky tests are fixed, not retried or skipped — see R-03. Evidence of a fix: 5 consecutive green runs.
An infrastructure failure outside the tests (mirror timeout, lost runner) is not a flake: rerun
only the failed jobs and write the cause down (R-03 tells the two apart).

**The app under test runs in a deterministic mode.** Animations and transitions are off; the
clock, time zone, locale and random seeds are fixed; third-party services are replaced by stubs.
A test that measures or asserts while an animation runs is waiting on time, not on state — its
result depends on the machine's speed. Turn motion off in both places the stack offers: the test
tool's setting (e.g. a reduced-motion preference) and the app's own switch for test builds.
Bootstrap records how this stack does it under "Frameworks & layout"; a decision that is not
obvious gets an ADR.
