# Test cases: workflow data source

Each case is a rule of our own, so the clause names the rule. Tests use a fake workflow API client.

## TC-SOURCE-001 Datasets follow permissions

- Clause: GoldBull design: the catalog shows what this user may use
- Preconditions: A user with some workflow permissions and a hub without the trend feature.
- Input: Ask for the catalog of the hub.
- Expected: Only datasets the user and the hub allow.

## TC-SOURCE-002 Task hubs as scopes

- Clause: GoldBull design: a scope is a task hub
- Preconditions: Two hubs.
- Input: List the scopes.
- Expected: Both, by name.

## TC-SOURCE-003 Viewer's credential

- Clause: GoldBull design: every read is made with the viewer's credential
- Preconditions: A scoped client.
- Input: Run a query for two users.
- Expected: Each through its own client; no API key or service account is used.

## TC-SOURCE-004 Query mapping

- Clause: GoldBull design: filters map to the API
- Preconditions: Name prefix, status, tags and a time range.
- Input: Run counts, trend, list, recent runs and workers.
- Expected: The calls carry them; hidden instances and payloads are never asked for.

## TC-SOURCE-005 Refusals

- Clause: GoldBull design: an API refusal is a result, not data
- Preconditions: The API answers 401, 403, 404, 429, 501 and 500.
- Input: Run a query.
- Expected: SignInRequired, Forbidden, NotFound, Throttled, Unavailable and Failed, each without rows.

## TC-SOURCE-006 No payload fields

- Clause: GoldBull design: only metadata is shown
- Preconditions: Every dataset.
- Input: Inspect the fields.
- Expected: No input, output, custom status, failure details or logs.

## TC-SOURCE-007 Row links

- Clause: GoldBull design: links are built by the source
- Preconditions: An instance id with `/`, `?`, `#` and markup.
- Input: Run the list query.
- Expected: A relative link with the id URL encoded; no link when the screens are absent.

## TC-SOURCE-008 Truncation

- Clause: GoldBull design: a cut table says so
- Preconditions: More instances than the row limit.
- Input: Run the list query.
- Expected: The limit of rows and the truncation flag.

## TC-SOURCE-009 Templates

- Clause: GoldBull design: a starter dashboard passes validation
- Preconditions: The offered templates.
- Input: Validate each against the catalog.
- Expected: All pass.

## TC-SOURCE-010 Open instances

- Clause: GoldBull design: what is still open is counted whenever it started
- Preconditions: A count filtered by statuses.
- Input: Count pending, running and suspended only; count a finished status.
- Expected: Only the first is not limited to the time range.

## TC-SOURCE-011 Undeclared queries

- Clause: GoldBull design: the source runs only what it declares
- Preconditions: An unknown dataset, filter field, operator or value, a second name filter, a hub name that is a path.
- Input: Run each.
- Expected: A failed or not found result and no request.

## TC-SOURCE-012 Trend buckets

- Clause: GoldBull design: the API gives at most 500 intervals
- Preconditions: A long range and a short or no bucket.
- Input: Run the trend.
- Expected: A bucket wide enough for the range.
