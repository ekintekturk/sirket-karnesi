# Spec 0004 — Clean build and smoke test in CI (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done — gaps folded in, approved with the spec by Ekin Ilgın Tektürk, 2026-12-23
- Sensitive area: none — decided by Ekin Ilgın Tektürk, 2026-12-22: no sign-in, session, attempt-limit
  or isolation code changes; the smoke test only uses sign-in
- Source: B-11
- Design: none — no user interface
- Supersedes: none — 0001/AC-1 stays as shipped; this adds the from-scratch proof it lacked

## Intent
Every change is proven to build and start from nothing, the way a new machine or a new developer
sees it: all images built without a cache, the environment started, and a real sign-in done with
the sample organization. Two ships in a row met surprises that only a clean build or a running stack
shows (an operator image that was never rebuilt, a new package advisory); this job catches them on
the pull request instead of after the merge.

## Changed behavior
- [ ] CB-1 — On every push to `main` and on every pull request, a separate CI job builds every image
  of the local environment from scratch — the operator tool's image included — without any build
  cache; any image that fails to build fails the job.
- [ ] CB-2 — The job starts the environment and waits at most 5 minutes for it: the home page
  answers 200 and the status service reports ready. If either is missing at the limit, the job fails.
- [ ] CB-3 — With the operator tool the job creates the sample organization and gives one of its
  users a first password generated at random for that run only, then signs in through the web
  address: the right password is accepted and the session names the sample organization; a wrong
  password is refused. Any other outcome fails the job.
- [ ] CB-4 — Neither the generated password nor any other generated value (database passwords,
  signing keys, the session token) appears in the job's log, also when the job fails and shows the
  services' logs; none of them is ever given as a command-line argument.
- [ ] CB-5 — The job runs with read-only repository permission and uses no repository secret.
- [ ] CB-6 — The job has its own time limit of 20 minutes, and always removes the environment and its
  volumes at the end, passed, failed or cancelled.

## Preserved behavior
- [ ] PB-1 — The four existing CI jobs (`doctor`, `check`, `gitleaks`, `extension`) keep their
  triggers, permissions and steps exactly as today.
- [ ] PB-2 — The local environment and the README commands work as today: no application code,
  image definition or compose service changes behavior.
- [ ] PB-3 — `scripts/check` and `scripts/check.conf` are unchanged.

## Out of scope
- Any change to sign-in, session, attempt-limit or tenant-isolation code; if one turns out to be
  needed, the work stops and the human decides (human, 2026-12-22).
- Any change that alters or loosens one of the four existing CI jobs (human, 2026-12-22).
- End-to-end browser tests and load tests (B-15, item 7); checking the telemetry stack's own
  behavior; deployment.
- Making the new job a required check on `main`: a repository setting, decided by the human after
  the duration is known.
- Other backlog items (human, 2026-12-22).
- Duration: measured on the first pull request run and reported to the human, who decides whether
  the job stays on pull requests before it ships (human, 2026-12-22).

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)
