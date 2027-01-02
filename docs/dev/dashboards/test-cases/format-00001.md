# Test cases: definition format

Each case is a rule of our own, so the clause names the rule. The pinned example is a golden file of the contract tests.

## TC-FORMAT-001 Golden round trip

- Clause: GoldBull design: a saved definition reads back unchanged
- Preconditions: A golden definition with every widget kind.
- Input: Read it and write it again.
- Expected: The same bytes, apart from line endings.

## TC-FORMAT-002 Unknown widget kind

- Clause: GoldBull design: an unknown kind survives
- Preconditions: A widget with a kind no version knows.
- Input: Read and write the definition.
- Expected: The widget is kept with its kind and options.

## TC-FORMAT-003 Unknown properties

- Clause: GoldBull design: what a later format added is not lost
- Preconditions: Unknown properties on the dashboard, a widget, its data and a filter.
- Input: Read and write the definition.
- Expected: Each property is written again.

## TC-FORMAT-004 Unpicked scope

- Clause: GoldBull design: a null scope means the viewer picks
- Preconditions: A widget whose scope is null.
- Input: Read and write it.
- Expected: The scope is written as null.

## TC-FORMAT-005 No presentation or address fields

- Clause: GoldBull design: a definition stores no markup, style or address
- Preconditions: The definition types.
- Input: Inspect their properties.
- Expected: No property for markup, CSS, class names, colours or addresses.

## TC-FORMAT-006 Missing required property

- Clause: GoldBull design: a damaged definition is refused
- Preconditions: JSON without the format version, the title, or a widget's id or kind.
- Input: Read it.
- Expected: A format error, not a partly filled record.

## TC-FORMAT-007 Null list

- Clause: GoldBull design: a damaged definition is refused
- Preconditions: JSON with `"widgets": null`.
- Input: Read it, and the same with a null title, widget or options.
- Expected: A format error.

## TC-FORMAT-008 Not an object

- Clause: GoldBull design: a damaged definition is refused
- Preconditions: The JSON `null`, a list and a broken text.
- Input: Read it.
- Expected: A format error.

## TC-FORMAT-009 Left out properties

- Clause: GoldBull design: optional properties have defaults
- Preconditions: A definition with the required properties only.
- Input: Read it.
- Expected: An empty description, the last 24 hours, a full width, a medium height and empty options.
