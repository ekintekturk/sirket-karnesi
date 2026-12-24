# Git

> Adjusted at bootstrap (2026-12-20). Remote: `https://github.com/ekintekturk/sirket-karnesi`
> (public). Default branch: `main`.

## Branching
- `feature/<spec-no>-<short-name>` — **no branch without a spec.** Also for CHANGE-lane mini-specs.
- Refactors: `refactor/<spec-no>-<short-name>` (mini-spec with Changed behavior = none).
- Fixes: `fix/<report-id>-<short-name>` (bug fixes carry a report, not a spec number);
  incidents: `incident/<date>-<short-name>`; trivial changes: `trivial/<short-name>` (see below).
- Bootstrap: `chore/bootstrap` — the bootstrap output (`workflows/bootstrap.md`), merged like
  any branch (PR, CI green, squash-merge by the human).
- One-time exception: the empty root commit `chore: initialize repository` (`--allow-empty`) on
  `main`, so `chore/bootstrap` has a target. It carries no file; no other direct commit to `main`.

## Commits
- Conventional Commits, with a plan reference: `feat(catalog): paging endpoint [plan 0001/3]`.
  Review fixes name their fix round instead of the step:
  `fix(catalog): empty page size [plan 0001/fix-2]` — the reviewer counts rounds from these
  (R-06 after round 3).
- Agent commits follow the same standard: the agent writes the message, the human approves it
  through the gate before the commit, not one by one — an approved plan covers its
  `[plan NNNN/n]` and `[plan NNNN/fix-k]` commits, the ship approval the ship commit. Every
  message stays visible in the branch and the PR. Lite and strict alike.
- Only `./scripts/check`'s own exit code gates a commit or a push. Never pipe its output into
  another command in the chain that decides it: in `./scripts/check | grep … && git commit` the
  chain takes grep's exit code, so a red check commits. Keep the output aside and gate on check
  alone: `./scripts/check > check.log 2>&1 && git commit …` (then show `check.log`).
- Scopes are module names: `quotes`, `jobs`, `revenue`, `expenses`, `targets`, `scorecard`,
  `import`, `identity`, `tenancy`, `public-quote`, `web`, `infra`, `ci`, `docs`.
- Commit signing is not required (solo course project; an ADR turns it on when the team grows).
- On Windows, scripts get their executable bit with `git add --chmod=+x` (Known trap T12).
- Commit named paths only: `git commit -- <paths>`, never `git add -A`, `git add .` or
  `commit -a`. Another session or tool may have written or staged files in the same tree.

## Spec and ADR numbers
- A new spec or ADR number comes from `./scripts/number spec|adr`, never from "the highest + 1"
  on your branch: two people branching from the same `main` would both take it. The script
  reserves the number as the tag `spec/NNNN` or `adr/NNNN` on the shared remote (any git host);
  the server refuses a tag that exists, so a number is given out once.
- The tags are reservations: never deleted (an abandoned number stays a gap), never moved, never
  pushed with `--tags`. CI does not run for them: `.github/workflows/check.yml` ignores `spec/**`
  and `adr/**`; on another host, exclude those tags from the pipeline the same way (`docs/ci/`).
- Offline, `--offline` takes a local number without reserving it. doctor's number check (CI,
  against the pull request's target) catches a collision; it sees the target as it was when CI
  last ran, so require branches to be up to date before merge where the host offers it. doctor
  reads the target from GitHub, GitLab, Bitbucket and Azure DevOps, else compares with the remote's
  default branch; elsewhere set `ANEW_TARGET_REF` or run `./scripts/ci --base <target>`.

## CI
- GitHub Actions (`.github/workflows/check.yml`): `doctor`, `check` (full profile), `gitleaks`;
  plus ANEW's guarded `extension` job, which `scripts/selftest` requires (it skips here — never delete it).
  Concurrency per ref, in-progress runs cancelled except on `main`; timeouts: check 30 min,
  others 10 min. Only `pull_request` (never `pull_request_target`); `permissions: contents: read`.
- `smoke` (spec 0004, B-11), pull requests and `main` only: `./scripts/smoke` builds every image
  without cache (`cli` included), starts the environment, waits at most 5 min for the home page and
  `ready`, creates the sample organization and signs in (right password accepted, wrong refused).
  Every value is generated per run and masked; no repository secret; 20 min. A required check since
  2026-12-25 (human decision). Locally: `SMOKE_PROJECT=<name> ./scripts/smoke` (needs `jq`; never the
  project `sirket-karnesi`, which the script refuses — it removes its own environment and volumes).
- Reference runner for k6 latency thresholds: the GitHub-hosted standard `ubuntu-latest` runner.
- **`main` ruleset** (GitHub Rulesets): PR required with **0 required approvals** (GitHub does not
  let you approve your own PR; independent review is ANEW's reviewer + the human ship gate);
  required checks `doctor`, `check`, `gitleaks`, `smoke` (GitHub Actions only), branch up to date
  (strict); force push and deletion blocked; linear history; squash-merge only; **empty bypass
  list**. `extension` runs on every run but is not required. A skipped `smoke` (branch pushes) does
  not satisfy the check on a PR whose own `smoke` is red: a probe PR proved the merge BLOCKED.
  GitHub adds `require_extra_approval_for_unattributed_changes: true` to the PR rule by itself; it is
  left as set and has no effect with 0 required approvals.
- One line on any host: `./scripts/ci` (doctor --strict, selftest, check), with full history and
  the target branch fetched. GitHub: `.github/workflows/check.yml`; GitLab, a pre-push hook, a
  container, no host: `docs/ci/README.md`.

## Forbidden
- Direct commits to the default branch.
- Force push, history rewriting on shared branches. Undo = `git revert` (see recovery R-11).

## Trivial changes
<!-- Set at bootstrap. Applies only to requests the change-request triage rubric
     (workflows/change-request.md) classifies as TRIVIAL: no acceptance criterion changes, no shared code. -->
- **Decided: (1) PR + one reviewer, no spec.** The reviewer is an independent reviewer session
  (GitHub cannot require approval of your own PR). A change touching a sensitive area
  (`docs/domain.md`) is never trivial.
- Options were: (2) direct commit allowed on a
  `trivial/<short-name>` branch · (3) everything goes through a mini-spec (`specs/TEMPLATE-mini.md`,
  its number from `./scripts/number spec`; no ANALYZE here: run the self-critique pass of
  `prompts/spec.md`, then `Self-critique: done`).
- Always: one narrow commit, `scripts/check` green. A second file or a new test means re-triage.

## Pull requests
- A PR whose spec declares a sensitive area has `[sensitive: <area>]` in its title.
- The gate list completed (`.github/pull_request_template.md`, or `docs/ship-checklist.md` on any
  host); `./scripts/ci` green in CI — with no host, `./scripts/ci --base <default branch>` green on
  the branch before the merge; squash-merge.
