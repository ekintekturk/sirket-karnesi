# Scorecards of specs shipped before the Scorecard was enforced

Specs 0001–0007 shipped with an empty `## Scorecard`, and shipped specs are immutable, so their
numbers are gathered here once (spec 0011, CB-5, B-36). From spec 0008 on, each spec carries its
own Scorecard, and `./scripts/gate ship` refuses a missing or blank one.

How the numbers were read (gathered 2026-12-29):
- **Spec revisions:** commits that changed the spec's text after its `gate: approve-spec` commit on
  its feature branch, not counting status-only commits (`In progress`, the ship). `main` holds one
  squash commit per feature, so the branch is the source; where it is gone, `unknown`.
- **Fix rounds:** triage rounds (review or VERIFY) in the plan's `## Triage` with at least one real
  finding; each was followed by one fix round (`fix-<k>` in the plan).
- **Findings:** rows of the plan's `## Triage` tables by verdict, review rounds and VERIFY rounds
  apart, as `real / noise / deferred`. A finding marked investigate and answered in a later round
  is counted in both rounds. Plan check rows come from `## Plan check` (only 0004 had one).
- **Regressions introduced:** only what a triage record names; no plan records one, so `unknown`.
- **Bugs escaped to production:** the product was not yet in production when these shipped (spec
  0008's Scorecard, 2026-12-28).

| Spec | Spec revisions | Fix rounds | Review findings: real / noise / deferred | Regressions introduced | Bugs escaped to production | Sources |
|---|---|---|---|---|---|---|
| 0001 walking-skeleton | 0 | 4 | review 20 / 2 / 4 · VERIFY 2 / 1 / 3 | unknown | not yet in production | `specs/plans/0001-plan.md` (Triage: review rounds 1–4, VERIFY rounds 1–2); branch `feature/0001-walking-skeleton` |
| 0002 tenant-sign-in | 2 (`42c6931` AC-15; `aa380b6` R6 and AC-12, fix round 2) | 3 | review 6 / 6 / 2 · VERIFY 2 / 2 / 0 | unknown | not yet in production | `specs/plans/0002-plan.md` (Triage: review rounds 1–4, VERIFY rounds 1–2); branch `feature/0002-tenant-sign-in` |
| 0003 empty-scorecard | unknown (branch history gone) | 2 | review 4 / 6 / 1 · VERIFY 1 / 3 / 1 | unknown | not yet in production | `specs/plans/0003-plan.md` (Triage: review rounds 1–3, VERIFY rounds 1–2) |
| 0004 clean-build-smoke | 0 | 0 | review 0 / 0 / 0 · VERIFY 0 / 0 / 0 · plan check 12 / 4 / 0 | unknown | not yet in production | `specs/plans/0004-plan.md` (Plan check rounds 1–2, 3 amendments; Triage: review round 1, VERIFY round 1, both clean); branch `feature/0004-clean-build-smoke` |
| 0005 customer-quote-pipeline | 1 (`7579ef2` self-critique folded in after the approval commit, approved with the spec) | 2 | review 13 / 4 / 2 (+1 investigate) · VERIFY 0 / 2 / 3 | unknown | not yet in production | `specs/plans/0005-plan.md` (Triage: review rounds 1–3, VERIFY round 1); branch `origin/feature/0005-customer-quote-pipeline` |
| 0006 quote-revisions-closing | 1 (`2863bd8` self-critique folded in after the approval commit, approved with the spec) | 1 | review 5 / 1 / 1 · VERIFY 0 / 3 / 1 | unknown | not yet in production | `specs/plans/0006-plan.md` (Triage: review rounds 1–2, VERIFY round 1); branch `origin/feature/0006-quote-revisions-closing` |
| 0007 jobs-revenue-plan | 0 | 3 | review 5 / 2 / 0 · VERIFY 1 / 3 / 1 | unknown | not yet in production | `specs/plans/0007-plan.md` (Triage: review rounds 1–3, VERIFY rounds 1–2); branch `origin/feature/0007-jobs-revenue-plan` |
