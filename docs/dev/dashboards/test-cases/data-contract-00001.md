# Test cases: data source contract

Each case is a rule of our own, so the clause names the rule. A test names its case with a `Case` trait.

## TC-DATA-001 Contract needs no package

- Clause: GoldBull design: the contract is dependency-free
- Preconditions: The architecture rules.
- Input: Inspect the project of the data source contract.
- Expected: No package reference and no project reference.

## TC-DATA-002 Value of each kind

- Clause: GoldBull design: a cell holds one of a closed set of kinds
- Preconditions: None.
- Input: Create a value of each kind: empty, text, integer, number, boolean, instant and duration.
- Expected: The kind is reported and the typed accessor returns what was given.

## TC-DATA-003 Wrong accessor

- Clause: GoldBull design: a value is never converted silently
- Preconditions: A text value.
- Input: Read it as an integer.
- Expected: An invalid operation error.

## TC-DATA-004 Value equality

- Clause: GoldBull design: values compare by kind and content
- Preconditions: None.
- Input: Compare equal values, and values of different kinds with the same text form.
- Expected: Equal values are equal; different kinds are not.

## TC-DATA-005 Non-finite number

- Clause: GoldBull design: a cell never holds NaN or infinity
- Preconditions: None.
- Input: Create a number value from NaN and from infinity.
- Expected: Refused.

## TC-DATA-006 Query cannot nest

- Clause: GoldBull design: filters are a flat list combined with AND
- Preconditions: The query and filter types.
- Input: Inspect the members of a query and of a filter.
- Expected: A filter has a field, an operator and text values only; no member holds another filter or an expression.

## TC-DATA-007 Time range

- Clause: GoldBull design: a range is half open and not reversed
- Preconditions: None.
- Input: Create a range whose end is not after its start.
- Expected: Refused.

## TC-DATA-008 Relative row link

- Clause: GoldBull design: a link stays inside the application
- Preconditions: None.
- Input: Create rows with the links `workflows/a%20b` and `workflows?status=Failed`, and with no link.
- Expected: Accepted.

## TC-DATA-009 Foreign row link

- Clause: GoldBull design: a link stays inside the application
- Preconditions: None.
- Input: Create rows with an absolute address, a `javascript:` address, `//host/x`, `/x`, a backslash, a control character and an empty text.
- Expected: Each is refused.

## TC-DATA-010 Failed result

- Clause: GoldBull design: a failed read carries no data
- Preconditions: None.
- Input: Create a result for each status other than Ok.
- Expected: No columns and no rows.

## TC-DATA-011 Failure needs a failure status

- Clause: GoldBull design: a failed read carries no data
- Preconditions: None.
- Input: Create a failed result with the status Ok.
- Expected: Refused.

## TC-DATA-012 Row matches columns

- Clause: GoldBull design: a table is rectangular
- Preconditions: None.
- Input: Create a successful result with a row whose value count differs from the column count.
- Expected: Refused.
