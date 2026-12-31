# Test cases: serialization and polymorphism

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. The metadata
of the types comes from a context of the generator or a hand-written equivalent. `Shape` is the registry of chapter 11
section 3: `Circle(double R)` with the read alias `Disc` as the default, and `Rect(double W, double H)`. Expected texts
are in compact form.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-SER-001 Primitive members

- Clause: 11 §2
- Input: A record with `bool`, `int`, `long`, `BigInteger`, `decimal`, `double`, `float` and `string` members.
- Expected: Writing and reading gives an equal record; the keys are the member names in camel case.

## TC-SER-002 Typed value members

- Clause: 11 §2
- Input: A record with `byte[]`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, `IPAddress` and `Uri`.
- Expected: Each is written as its canonical literal or standard tag and reads back equal; the `Uri` keeps its text.

## TC-SER-003 Number members that have no fraction

- Clause: 11 §2
- Input: A `double` of 3, a `decimal` of 3 and `double.PositiveInfinity`.
- Expected: `@decimal("3")` for both numbers and `@f64("inf")`.

## TC-SER-004 Integer accepted for a floating member

- Clause: 11 §2; GBLD0308
- Input: `v: 3` for `double`, `float` and `decimal` members; `v: 9007199254740993` for `double`.
- Expected: The first three bind 3. The last is GBLD0308.

## TC-SER-005 Values that do not fit

- Clause: 11 §2; GBLD0308
- Input: `v: "1"` for `int`, `v: 1.0` for `int`, `v: 256` for `byte`, `v: "30s"` for `TimeSpan`, `v: null` for `int`.
- Expected: GBLD0308 at the value for each.

## TC-SER-006 Missing and unknown members

- Clause: 11 §2; GBLD0505; GBLD0506
- Input: For `record R(string Name, int? Port, int Retries = 3)`, three documents: `port: 1`; `name: "a"⏎nmae: "b"`; `Name: "a"` (`⏎` is LF).
- Expected: The first is GBLD0505 at 1:1. The second is GBLD0506 at 2:1. The third is GBLD0505 and GBLD0506, both at
  1:1.

## TC-SER-007 Optional and default members

- Clause: 11 §2
- Input: `name: "a"` for the record of TC-SER-006.
- Expected: `Port` is null and `Retries` is 3.

## TC-SER-008 Lists and dictionaries

- Clause: 11 §2
- Input: `a: [1, 2]⏎l: []⏎m: {x: 1; "y z": 2}` for `int[]`, `List<int>` and `Dictionary<string, int>`.
- Expected: The values, and writing gives the same data.

## TC-SER-009 Binding failures carry the path

- Clause: 08 §1
- Input: `routes: [{path: 1}]` for a list of records with a `string Path`.
- Expected: GBLD0308 with the path `routes[0].path`, and no object.

## TC-SER-010 Type without metadata

- Clause: 11 §2
- Input: Ask the context for a type that it does not list.
- Expected: No metadata, and serializing it fails with an `InvalidOperationException`; nothing is reflected.

## TC-SER-011 Limits apply while binding

- Clause: 05 §2, §3; GBLD0010; GBLD0011
- Input: A typed read with `MaxDocumentBytes` 4 of `name: "abc"`; `MaxDepth` 1 of `a: []`.
- Expected: GBLD0010 and GBLD0011, and no object.

## TC-SER-012 Enum values are their member names

- Clause: 11 §2
- Preconditions: `enum Color { Red, DarkBlue }` for a member `c`, a nullable member `n`, a `List<Color>` member `l` and a
  `Dictionary<string, Color>` member `m`.
- Input: `c: "DarkBlue"; n: null; l: ["Red", "DarkBlue"]; m: {x: "Red"}`, and the same with `n: "Red"`.
- Expected: The values bind, and writing each record gives the same compact text.

## TC-SER-013 Enum values that do not bind

- Clause: 11 §2; GBLD0308
- Preconditions: The record of TC-SER-012.
- Input: `c: 0`, `c: "Green"`, `c: "darkblue"`, `c: ""`, `c: "1"`, `c: "Red, DarkBlue"`, `n: "red"`, `l: ["Red", 1]`,
  `m: {x: "Green"}`, each with the other members valid.
- Expected: GBLD0308 at the value for each, the code of a value of the wrong kind or one the type cannot hold, and no
  object.

## TC-SER-014 Writing an enum value without a name

- Clause: 11 §2
- Input: `(Color)7` as `c`, as `n`, as a list item and as a dictionary value.
- Expected: Writing fails with an exception each time, and no number is written.

## TC-SER-015 Enum aliases

- Clause: 11 §2
- Preconditions: `enum Mode { Off = 0, On = 1, Enabled = 1 }`.
- Input: Read `"On"` and `"Enabled"`; write `Mode.Enabled`.
- Expected: Both read as the value 1. Writing gives `"On"`, the first name declared for the value.

## TC-SER-016 Char values

- Clause: 11 §2; GoldBull design: char binding
- Preconditions: A record with a `char`, a `char?`, a `List<char>` and a `Dictionary<string, char>` member.
- Input: `c: "a"; n: null; l: ["é", "\""]; m: {x: "\u0000"}`.
- Expected: The four values bind, and writing gives strings of one code unit that read back equal.

## TC-SER-017 Strings that are no char

- Clause: 11 §2; GoldBull design: char binding; GBLD0308
- Input: As a `char` value: `""`, `"ab"`, `"\u{1F600}"` (a surrogate pair), `"e\u0301"`, `97`; and `null` for a `char`
  that is not nullable.
- Expected: GBLD0308 at the value for each, and no object.

## TC-SER-018 Writing a char that has no text

- Clause: 09 §4.1; GBLD0310
- Input: A lone surrogate U+D800, U+DC00 and the noncharacter U+FFFF as a `char` member.
- Expected: GBLD0310 without a position, and nothing written.

## TC-SER-019 DateTime reads as UTC

- Clause: 11 §2; GoldBull design: DateTime binding
- Input: For `DateTime` and `DateTime?` members: `2026-12-12T09:30:00Z`, `2026-12-12T09:30:00.1234567+02:00`,
  `2026-12-12T23:00:00-02:00`, `null` for the nullable one.
- Expected: `09:30:00`, `07:30:00.1234567` of 12 December and `01:00:00` of 13 December, each with `Kind` `Utc`, and null.

## TC-SER-020 DateTime range edges

- Clause: 04 §3; 11 §2; GBLD0116
- Input: `0001-01-01T00:00:00Z` and `9999-12-31T23:59:59.9999999Z`; then `0001-01-01T00:00:00+01:00` and
  `9999-12-31T23:00:00-02:00`, whose instants in UTC are outside the range.
- Expected: The first two bind `DateTime.MinValue` and `DateTime.MaxValue` ticks with `Kind` `Utc` and write back the
  same text. The last two are GBLD0116 at the literal, reported by the reader before any binding.

## TC-SER-021 Writing a DateTime

- Clause: GoldBull design: DateTime binding
- Input: A `Utc` value; the `Local` value of the same instant; an `Unspecified` value, also in a nullable member and a
  list.
- Expected: The first two write the same literal ending in `Z`. `Unspecified` fails with an exception and nothing is
  written.

## TC-SER-022 Sets

- Clause: 11 §2; GoldBull design: set binding
- Preconditions: Members of `HashSet<int>`, `ISet<string>` and `IReadOnlySet<int>`.
- Input: `a: [3, 1, 2]; b: ["x", "X"]; c: []`.
- Expected: Sets of three, two and no elements, with the default comparer. Writing a set gives a List in the order in
  which the set enumerates.

## TC-SER-023 Duplicate set elements

- Clause: GoldBull design: set binding; GBLD0308
- Input: `[1, 1]` for `HashSet<int>`; `["a", "a"]` for `ISet<string>`; `[1.0, 1.00]` for `HashSet<decimal>`;
  `[2026-12-12T10:00:00+01:00, 2026-12-12T09:00:00Z]` for `HashSet<DateTimeOffset>`.
- Expected: GBLD0308 at the second element for each, equality being that of the default comparer, and no object.

## TC-POLY-001 Tagged record

- Clause: 11 §3; 12 §4
- Input: `name: "wheel"; shape: @Circle({r: 2.5})` for `Drawing(string Name, Shape Shape)`.
- Expected: A `Circle` with R 2.5.

## TC-POLY-002 Default type and resolution order

- Clause: 12 §4
- Input: `first: @Circle({r: 2.5}); second: {r: 2.5}` for two `Shape` slots.
- Expected: Two `Circle` values.

## TC-POLY-003 No tag and no default

- Clause: 12 §4; GBLD0307
- Input: `{x: 1}` for a slot of an abstract base whose registry has no default.
- Expected: GBLD0307.

## TC-POLY-004 Unregistered tag

- Clause: 12 §4; GBLD0306; GBLD0305
- Input: `@Triangle({a: 1})` for a `Shape` slot, then the same with `RejectUnknownTags`.
- Expected: GBLD0306, then GBLD0305.

## TC-POLY-005 A tag never names a type

- Clause: 12 §3, §7; 05 §3; GBLD0306
- Input: `@System.Diagnostics.Process({})`, `@Contoso.Shapes.Circle({r: 1})` with the full type name, for a `Shape`
  slot.
- Expected: GBLD0306 for both; no type is loaded or constructed.

## TC-POLY-006 Payload shapes

- Clause: 12 §2; 11 §3; GBLD0308
- Input: A newtype `@OrderId("A-17")`, a unit `@Off`; then `@Off(null)`, `@Empty({})` for unit types, `@OrderId` and
  `@Circle(1)`.
- Expected: The first two bind. Each of the others is GBLD0308.

## TC-POLY-007 Payload members are checked

- Clause: 11 §2; GBLD0505; GBLD0506
- Input: `@Circle({})` and `@Circle({r: 1; q: 2})`.
- Expected: GBLD0505 and GBLD0506.

## TC-POLY-008 No structural inference

- Clause: 12 §4
- Input: The root value `{w: 1.5; h: 2.5}` for a `Shape` slot.
- Expected: The default `Circle` is picked and binding fails with GBLD0505 at 1:1 (`r`), GBLD0506 at 1:2 (`w`) and
  GBLD0506 at 1:10 (`h`); never a `Rect`.

## TC-POLY-009 Read aliases and namespaced tags

- Clause: 12 §6
- Input: `@Disc({r: 2.5})`, and a registry entry `acme.shapes.Circle`.
- Expected: A `Circle`; writing it gives `@Circle`. The dotted tag binds and writes unchanged.

## TC-POLY-010 Tag of the declared concrete type

- Clause: 12 §3, §4
- Input: `@Circle({r: 2.5})` and `@Disc({r: 2.5})` for a slot declared `Circle`; `@Rect({w: 1.5; h: 2.5})` for it.
- Expected: The first two bind a `Circle`. The third is GBLD0306.

## TC-POLY-011 Stable writer mode

- Clause: 12 §5
- Input: `first = Circle(2.5)`, `second = Rect(1.5, 2.5)` in `Shape` slots, default options.
- Expected: `first:@Circle({r:2.5});second:@Rect({w:1.5;h:2.5})`.

## TC-POLY-012 Minimal writer mode

- Clause: 12 §5
- Input: The values of TC-POLY-011 with the Minimal mode.
- Expected: `first:{r:2.5};second:@Rect({w:1.5;h:2.5})`, which reads back to the same types.

## TC-POLY-013 Unit values keep their tag

- Clause: 12 §5
- Input: A unit variant that is the default of its slot, Minimal mode; the same unit type in a slot of its own type.
- Expected: The tag is written in both.

## TC-POLY-014 Writer fails for an unregistered type

- Clause: 12 §5
- Input: A `Shape` subclass that the registry does not hold; a unit type held by two base registries under different
  tags, in a slot of its own type.
- Expected: An exception each time, and no type name in the output.
