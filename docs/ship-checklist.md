# Ship checklist — the gates of a pull or merge request, on any host or none

Copy this list into the request description (GitHub fills it from `.github/pull_request_template.md`,
which holds the same list), or walk it before a local merge. "Above" in the list means the request
description: the plan approval line, the review and triage records and the criterion ↔ evidence
table go there (or, with no host, are read in the plan and the spec).

## Gates
- [ ] Spec was `Approved` before the plan; plan approval is recorded in the plan file (above)
- [ ] `./scripts/check` green locally (CI re-runs the same contract)
- [ ] Independent review done (fresh session / reviewer subagent) — findings triaged (by a human, or `auto` by the Approvals rule — the plan's `## Triage` says which)
- [ ] Real findings fixed; noise rejected **with written rationale**; deferred ones in `specs/backlog.md`
- [ ] Every acceptance criterion has evidence (criterion ↔ evidence table above or in the spec)
- [ ] Spec's `## Scorecard` filled — every metric has a value (`./scripts/gate ship` refuses a missing or blank one)
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] No tests weakened, deleted, or skipped
- [ ] `./scripts/doctor --strict` passes (CI enforces the spec/plan gates)


## CI checks
The required checks on the default branch: `doctor`, `check`, `gitleaks`, `smoke` (and `extension`).
On a branch push `smoke` is skipped by design; it runs on the pull request and on the default
branch. A ship message names the run link and the result only.

## Rollback (the same for every feature)
- Before the merge: close the pull request.
- After the merge: a separate pull request that `git revert`s the squash commit; the human merges it.
- A feature with a migration: locally `docker compose down -v`, then `docker compose up --build`
  (this also removes the local sample data). There is no deploy.

## Gate messages
Approval, triage and ship messages stay short: the decision, its rationale, a table. They link to
this file for the CI checks, the rollback and the gates above instead of writing them out again.
Only what is particular to this feature is written (its migration, its deliberate differences,
its temporary folders). After a ship, the message ends with:
"Yeni oturum önerilir: /clear, sonra ./scripts/status".
