# Test cases: engine library

Each case is a rule of our own, so the clause names the rule. Tests use a fake data source and a controlled time provider.

## TC-ENGINE-001 Unknown dataset, field or operator

- Clause: GoldBull design: a definition asks only for what the source declares
- Preconditions: A catalog with one dataset.
- Input: Validate definitions that name another dataset, field, operator, group-by or measure, on save and on load.
- Expected: Rejected, naming what is unknown.

## TC-ENGINE-002 Disallowed value and missing required filter

- Clause: GoldBull design: filters follow their descriptors
- Preconditions: A filter with a fixed value list and a required filter.
- Input: Use another value; leave the required filter out.
- Expected: Rejected.

## TC-ENGINE-003 Widget limit

- Clause: GoldBull design: a dashboard has at most 24 widgets
- Preconditions: None.
- Input: Validate 24 and 25 widgets.
- Expected: 24 pass, 25 are rejected.

## TC-ENGINE-004 Definition size

- Clause: GoldBull design: a definition is at most 256 KiB
- Preconditions: None.
- Input: Validate a definition over the limit.
- Expected: Rejected before it is parsed further.

## TC-ENGINE-005 Width, height and ids

- Clause: GoldBull design: the layout is bounded
- Preconditions: None.
- Input: Widths 0, 1, 12 and 13; an unknown height; two widgets with one id.
- Expected: Only 1 and 12 pass among the widths; the rest is rejected.

## TC-ENGINE-006 Row, range and interval limits

- Clause: GoldBull design: limits of the descriptor hold
- Preconditions: A dataset with maximum rows, time range and a minimum interval.
- Input: Plan a query beyond each.
- Expected: Rows are clamped to the maximum; a longer range is rejected; the interval is raised to the floor.

## TC-ENGINE-007 Unknown widget kind passes

- Clause: GoldBull design: a newer widget does not break the dashboard
- Preconditions: A widget of an unknown kind.
- Input: Validate the definition.
- Expected: Accepted and no query is planned for it.

## TC-ENGINE-008 Upgrade on read

- Clause: GoldBull design: an older format is upgraded
- Preconditions: A definition of an older format version.
- Input: Read it.
- Expected: It reads as the current version, by pure functions.

## TC-ENGINE-009 Newer format is read-only

- Clause: GoldBull design: a newer format is not rewritten
- Preconditions: A definition of a newer format version.
- Input: Read it and try to save it.
- Expected: It opens read-only with a notice and the stored text stays unchanged.

## TC-ENGINE-010 Sharing rules

- Clause: GoldBull design: view, edit, delete and share
- Preconditions: An owner, a viewer role, an editor role, a stranger and an administrator role.
- Input: Ask for every action.
- Expected: Owner all; viewer view and copy; editor also edit; stranger none; share with everyone only for the configured role.

## TC-ENGINE-011 Authorizer fails closed

- Clause: GoldBull design: an error grants nothing
- Preconditions: An authorizer that throws.
- Input: Ask for an action.
- Expected: Refused.

## TC-ENGINE-012 One query per identical request

- Clause: GoldBull design: a refresh asks once
- Preconditions: Two widgets with the same data.
- Input: Refresh.
- Expected: One query, both widgets filled.

## TC-ENGINE-013 Concurrent queries

- Clause: GoldBull design: at most four queries per tab
- Preconditions: Ten widgets with different data and a slow source.
- Input: Refresh.
- Expected: Never more than four in flight.

## TC-ENGINE-014 No overlapping ticks

- Clause: GoldBull design: a slow source is not queued up
- Preconditions: A refresh longer than the interval.
- Input: Advance the clock over two intervals.
- Expected: No second refresh until the first ended.

## TC-ENGINE-015 Back-off

- Clause: GoldBull design: a throttling or failing source is asked less often
- Preconditions: Results Throttled or Failed.
- Input: Advance the clock.
- Expected: The waits grow, and reset after a success.

## TC-ENGINE-016 Sign-in required stops

- Clause: GoldBull design: nothing is retried without a sign-in
- Preconditions: A result SignInRequired.
- Input: Advance the clock.
- Expected: No further query and the cache is empty.

## TC-ENGINE-017 Cache per user

- Clause: GoldBull design: results never pass between users
- Preconditions: Two users with the same query.
- Input: Run it for both, then change one user's sign-in.
- Expected: Each gets an own query; the change clears that user's cache; nothing is persisted.

## TC-ENGINE-018 Rounded time range

- Clause: GoldBull design: a relative range can be reused
- Preconditions: A relative range and a 60 second interval.
- Input: Plan twice within one interval.
- Expected: The same cache key.

## TC-ENGINE-019 Hostile sizes and text

- Clause: GoldBull design: a stored definition is untrusted input
- Preconditions: None.
- Input: Over-long titles, ids and values; too many filters or values; a bad duration; deeply nested and broken JSON.
- Expected: Each is rejected with a reason that does not repeat the input.

## TC-ENGINE-020 A widget the viewer cannot run

- Clause: GoldBull design: one widget does not reject a shared dashboard on load
- Preconditions: A viewer whose catalog lacks a dataset of one widget.
- Input: Plan the dashboard.
- Expected: That widget is rejected with a reason and not queried; the others are.

## TC-ENGINE-021 Hidden tab

- Clause: GoldBull design: a hidden page asks for nothing
- Preconditions: A running refresh.
- Input: Hide the page, advance the clock, show it.
- Expected: No refresh while hidden; one when shown again after the interval.

## TC-ENGINE-022 Jitter and refresh now

- Clause: GoldBull design: refreshes spread out and can be asked for
- Preconditions: A running refresh.
- Input: Advance the clock; ask for a refresh.
- Expected: The wait is lengthened by at most a tenth; the asked refresh starts without waiting.

## TC-ENGINE-023 Only successful results are cached

- Clause: GoldBull design: a failure is read again
- Preconditions: A cache.
- Input: Store each status; wait past the lifetime; store more entries than the cache holds.
- Expected: Only Ok results are returned, until they expire; the cache stays bounded.
