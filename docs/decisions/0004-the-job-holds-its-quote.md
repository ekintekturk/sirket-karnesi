# ADR 0004 — The job holds the link to its quote, and the link is unique

- Status: Accepted
- Date: 2026-12-27

## Context
Spec 0007 opens a job from a won quote, at most one job per quote (BR-7, R1). The brief draws the
link on the quote (`quote.job_id`). Revisions are insert-only and a closed quote takes no further
action (spec 0006), so writing to the quote row when a job opens would add a new kind of update to
a closed quote, and two openings at the same moment would both have to update that row. A job may
also have no quote at all (R2).

## Decision
The job holds a nullable `quote_id`, a composite foreign key `(tenant_id, quote_id) → quotes`
(ADR 0003), with a unique filtered index `(tenant_id, quote_id) WHERE quote_id IS NOT NULL`. Opening
a job from a quote locks the quote row (`SELECT … FOR UPDATE`), checks that it is KAZANILDI and has
no job, then inserts the job and its revenue lines in the same transaction; the unique index is the
second guard and its violation answers 409 like the check. The quote row is never written. The
pipeline shows a won quote's job number by asking the Jobs feature (`JobsOfQuotesQuery`) for the
quotes on the page; the quote feature does not read the jobs table.

## Consequences
- Buys: "one job per quote" is a database rule, not only a check in code; a closed quote stays
  untouched; a job without a quote needs no special case.
- Costs: the pipeline needs one extra query per page for its won quotes' jobs; finding a quote's
  job reads the jobs table through its unique index.
- The job counter follows the quote counter's pattern: one row per tenant, raised by an upsert in the
  opening's transaction; a rolled-back opening leaves no gap.

## Alternatives considered
- **`job_id` on the quote (as the brief draws it)** — a second write to a closed quote, and a
  uniqueness rule that the database cannot state as simply (one job per quote is still a check in
  code plus a unique `job_id`).
- **A link table** — a third table for a one-to-at-most-one link; no gain over a unique column.
