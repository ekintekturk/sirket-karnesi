# Spec 0008 — Collections

- Status: Draft
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: pending (after 0007 ships)

## Intent
Second half of "İşler ve Gelir" (split by the human, 2026-12-27). Finance marks revenue lines as
collected, partly or in full, and the owner completes or cancels a job. Criteria and self-critique
are written after 0007 ships.

## Requirements
- Collecting a line (date, optional note); a partial collection splits the line (BR-10, BR-13);
  a collection counts in the period of its date, in the organization's time zone (BR-14).
- Completing and cancelling a job; cancelling cancels the BEKLİYOR lines, collected lines stay
  (BR-8, BR-9).
- Editing the lines of a job, keeping the sum equal to the contract amount (BR-12).

## User experience
To be written after 0007 ships; the design reference will pin a mockup version.

## Constraints & out of scope
- Sensitive area: Tenant isolation.

## Acceptance criteria
- [ ] AC-1 — [NEEDS CLARIFICATION: criteria are written after 0007 ships]

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
