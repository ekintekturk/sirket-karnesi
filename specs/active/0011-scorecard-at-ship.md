# Spec 0011 — Scorecard filled at ship (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done
- Sensitive area: none
- Source: B-36 (specs/backlog.md; project review 2026-12-27, item 1)
- Design: none — no user interface
- Supersedes: none — no shipped spec describes the ship gate's handling of the Scorecard

## Intent
Seven of the eight shipped specs left their Scorecard empty, so fix rounds and finding counts are
recorded nowhere and the process cannot be measured. From now on a spec cannot ship with an empty
Scorecard: the ship gate refuses it, and doctor fails a new ship that slipped past the gate. The
numbers of the specs that shipped without one are gathered once into a summary file, because
shipped specs stay immutable.

## Changed behavior
- [ ] CB-1 — `./scripts/gate ship NNNN` refuses a spec whose Scorecard is missing or incomplete:
  no heading line starting `## Scorecard`, or one of the five template metrics (`Spec revisions`,
  `Fix rounds`, `Review findings: real / noise / deferred`, `Regressions introduced`,
  `Bugs escaped to production`) has no row in that section, or its value is blank. The first heading
  starting `## Scorecard` is the section; extra metric rows are allowed. The message names the spec
  and each missing or blank metric, and nothing is changed (no status change, no move, no commit).
- [ ] CB-2 — A value counts as filled when it holds any non-blank text, so `0`, `n/a` and
  `not yet in production` all pass; a cell that is empty, holds only spaces, or holds only an HTML
  comment counts as blank.
- [ ] CB-3 — `./scripts/doctor` reports a gate failure (a failure under `--strict`, so in CI) for a
  new ship in `specs/done/` whose Scorecard is missing or has a blank metric value, naming the file
  and the missing or blank metrics, by the same rules as CB-1 and CB-2. Already-shipped specs (not new versus the base) are never judged.
- [ ] CB-4 — `specs/TEMPLATE-mini.md` carries the same `## Scorecard` section as
  `specs/TEMPLATE.md`, so a mini-spec can meet CB-1.
- [ ] CB-5 — A summary file `specs/scorecards.md` holds one row per shipped spec 0001–0007 with the
  five Scorecard metrics, gathered from each spec's plan (amendments, `## Triage`, build evidence)
  and its git history; a number the files do not record is written as `unknown`, never guessed. Each
  row names its source files. Specs from 0008 on keep their numbers in their own Scorecard.

## Preserved behavior
- [ ] PB-1 — A spec at SHIP with a fully filled Scorecard ships exactly as today: Status set to
  `Shipped`, criteria ticked or moved out by the existing rules, spec moved to `specs/done/`, plan's
  `- Spec:` line updated, one `gate: ship` commit.
- [ ] PB-2 — Every existing ship refusal still fires with its current message (wrong stage, status
  warning, uncommitted plan approval, spec not committed, struck criterion without target, sensitive
  move-out, unknown move-out target).
- [ ] PB-3 — `./scripts/doctor` on the current `main` (eight shipped specs, seven with an empty
  Scorecard) reports no new gate failure: shipped specs are not judged again, and nothing under
  `specs/done/` is edited.
- [ ] PB-4 — `./scripts/selftest` and `./scripts/check` stay green.

## Out of scope
- Editing any file under `specs/done/` (immutable; the summary file carries the old numbers).
- Judging the *quality* or plausibility of Scorecard values; only blank versus filled is checked.
- Computing Scorecard values automatically at ship (the human or the agent still writes them).
- Any change to the application (`src/`, `tests/`).
- B-37 (mockup rename): done as a trivial, out-of-repo change on 2026-12-29. Its backlog entry and
  B-36's are deleted in this spec's pull request (backlog rule: deleted in the commit of the work
  that closes them); the commit message and the pull request record both closures.

## Notes
- `scripts/gate`, `scripts/doctor`, `scripts/selftest` and the spec templates are ANEW files. After
  this change `scripts/upgrade` lists them as "kept" or "merge" instead of replacing them; that is
  the intended cost of a project rule ANEW does not have yet.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] Spec moved to `specs/done/` (immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 (after approval only the status changed) |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | review 2 / 1 / 0 · VERIFY 0 / 2 / 0 · plan check 8 / 0 / 1 |
| Regressions introduced | 0 (the 3 red selftest scenarios in BUILD were fixture order, fixed before the first push) |
| Bugs escaped to production | not yet in production |
