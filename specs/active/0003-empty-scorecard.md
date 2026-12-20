# Spec 0003 — Empty scorecard screen

- Status: Draft
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: pending (after 0002 ships)

## Intent
After signing in, the user lands on the scorecard, the product's opening screen, and sees at a
glance which organization and month they are in and that there is no data yet. It closes the first
vertical slice: sign-in, tenant, authorization, screen. Deliberately not done: any figure, card or
chart. Showing the cards would settle early which role sees which part (backlog B-1).

## Requirements
- **R1** The scorecard is the opening screen after sign-in, for all four roles.
- **R2** It shows the organization's name, the user's name and role, and the current period.
- **R3** With no data it says so and what will fill it; it shows no figure, card or chart.
- **R4** The current period follows the organization's time zone.
- **R5** Without a session the screen is not reachable.

## User experience
- **Flow:** sign-in → scorecard (empty state) → sign out. No session → sign-in.
- **States:** loading · empty (the success state of this slice) · error with "Yeniden dene" · no
  permission: does not occur, all roles may read; no session leads to sign-in.
- **Design reference:** Claude artifact "Şirket Karnesi: boş karne ekranı (spec 0003)",
  https://claude.ai/artifact/GzKoegp7ENXLtkBjzfh6Y2 — version `1797762098-2d32` (2026-12-20), based
  on the brief's "Ekran 1 — Karne" layout. The link opens the newest version; another version is a
  spec change (R-08).
- **Accessibility:** as in 0001; the empty message is a heading with text, not an image.

## Constraints & out of scope
- Sensitive area: Identity & access
- Sensitive area: Tenant isolation
- The scorecard answers in under 2 seconds.
- Out of scope: hero figures, charts, overdue list, projection, caching, role filtering (B-1).

## Acceptance criteria
- [ ] AC-1 — After sign-in each of the four roles lands on the scorecard and sees the empty state.
- [ ] AC-2 — The header shows the user's own organization, name and role; a user of A never receives
  B's organization name, whatever the request claims.
- [ ] AC-3 — The period is the current month in the organization's time zone: at 23:30 on 30
  November Istanbul time it is November, at 00:00 on 1 December it is December.
- [ ] AC-4 — The empty state shows the agreed message and no figure, card or chart.
- [ ] AC-5 — While loading, the loading state is shown and announced.
- [ ] AC-6 — On failure the error state is shown without technical details; "Yeniden dene" recovers.
- [ ] AC-7 — Without a session, opening the scorecard address leads to sign-in and the service
  returns no scorecard data.
- [ ] AC-8 — At 390 px width everything is readable without horizontal scrolling.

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
