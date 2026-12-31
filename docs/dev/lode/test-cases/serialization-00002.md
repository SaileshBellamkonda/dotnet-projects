# Test cases: serialization of collections, keys and further types

A clause names a chapter and section of `docs/guide/lode/` by number, a diagnostic code of chapter 08 or `GoldBull
design` for behaviour of our own. Expected texts are in compact form.

Code spans that a bullet lists side by side are separate documents or values, each handled on its own.

## TC-SER-024 Flags enum values

- Clause: GoldBull design: flags binding
- Preconditions: `[Flags] enum Access { None = 0, Read = 1, Write = 2, ReadWrite = 3, Delete = 4 }` as members, a nullable member, list
  items and dictionary values.
- Input: `a: []; b: ["Read", "Delete"]; c: ["ReadWrite", "Read"]; n: null; l: [["Read"], []]; m: {x: ["Write"]}`.
- Expected: The values 0, 5, 3, null, the two list items and the map value: the names are combined with a bitwise OR.
- Also: an `Access[]` member takes `[["Read"], ["Read", "Delete"]]` and binds 1 and 5.

## TC-SER-025 Flags values that do not bind

- Clause: GoldBull design: flags binding; GBLD0308
- Input: As an `Access` value: `["Execute"]`, `["read"]`, `[1]`, `["Read", null]`, `"Read"`, `1`.
- Expected: GBLD0308 for each, at the element where there is one and else at the value, and no object.

## TC-SER-026 Writing flags

- Clause: GoldBull design: flags binding
- Input: `None`, `Read | Delete`, `Read | Write`, `Read | Write | Delete`, and `0` of `[Flags] enum Bits { A = 1, B = 2 }`.
- Expected: `["None"]`, `["Read","Delete"]`, `["ReadWrite"]`, `["Read","Write","Delete"]` (single members in declaration order) and
  `[]`.
- Also: a member on the sign bit of an `int`, `sbyte` or `long` based `[Flags]` enum is a single member like any other:
  `["High", "Low"]` binds and writes back as `["Low","High"]`.

## TC-SER-027 Flags bits without a name

- Clause: GoldBull design: flags binding
- Input: `(Access)8` and `(Access)9`.
- Expected: Writing fails with an exception, and nothing is written.

## TC-SER-028 Collections bound as Lists

- Clause: GoldBull design: collection binding
- Input: `[3, 1, 2]` for members of `SortedSet`, `FrozenSet`, `ReadOnlyCollection`, `ReadOnlySet`, `ObservableCollection`,
  `ReadOnlyObservableCollection` and `LinkedList`.
- Expected: Each holds the three numbers; `SortedSet` enumerates 1, 2, 3 the collections that keep order give 3, 1, 2, and the other sets have no fixed order. Each writes a
  List in its enumeration order and reads back with the same elements.

## TC-SER-029 Queue and Stack order

- Clause: GoldBull design: collection binding
- Input: `[3, 2, 1]` for `Queue<int>`, `Stack<int>`, `ImmutableQueue<int>` and `ImmutableStack<int>`.
- Expected: The queues give 3 first. The stacks have 3 on top. Each writes `[3,2,1]` again, so a stack reads back the same.

## TC-SER-030 Immutable collections and their interfaces

- Clause: GoldBull design: collection binding
- Input: `[2, 1]` for `ImmutableArray`, `ImmutableList`, `ImmutableHashSet`, `ImmutableSortedSet`, `ImmutableQueue`,
  `ImmutableStack`, `IImmutableList`, `IImmutableSet`, `IImmutableQueue` and `IImmutableStack`, and `[]` for each.
- Expected: Each holds the elements, or none, and round-trips; the sorted set enumerates 1, 2.

## TC-SER-031 Duplicates in the new set types

- Clause: GoldBull design: set binding; GBLD0308
- Input: `["a", "a"]` for `SortedSet`, `FrozenSet`, `ReadOnlySet`, `ImmutableHashSet`, `ImmutableSortedSet` and
  `IImmutableSet`; `["a", "A"]` for the same.
- Expected: GBLD0308 at the second element for the first input. The second input binds two elements.

## TC-SER-032 Map types

- Clause: GoldBull design: collection binding
- Input: `{b: 2; a: 1}` for `SortedDictionary`, `SortedList`, `ConcurrentDictionary`, `ReadOnlyDictionary`,
  `FrozenDictionary`, `ImmutableDictionary` and `ImmutableSortedDictionary` with `string` keys.
- Expected: Both entries in each. Each writes a Map in its enumeration order and reads back equal; the sorted ones write `a`
  before `b`.
- Also: keys and set elements of numbers, enums, `char`, `Guid` and `BigInteger` that share a default hash code bind in
  linear time, as bound sets and dictionaries use a seeded comparer with the same equality.

## TC-SER-033 Sorted string order is ordinal

- Clause: GoldBull design: collection binding
- Input: `["b", "a", "B"]` for `SortedSet<string>` and `ImmutableSortedSet<string>`; `{b: 1; a: 2; B: 3}` for the sorted maps,
  under a culture that sorts `a` before `B`.
- Expected: The order is `B`, `a`, `b`.

## TC-SER-034 Dictionary keys of other types

- Clause: GoldBull design: dictionary keys
- Input: `{Red: 1}` for an enum key; `{"0": 1; "-2": 2}` for `int`; the range edges for `byte`, `ulong` and `long`;
  `{a: 1}` for `char`; a lower case `Guid` with hyphens as a quoted key.
- Expected: The typed keys, and writing gives the same key texts.

## TC-SER-035 Dictionary key text must be the written form

- Clause: GoldBull design: dictionary keys; GBLD0308
- Input: As a key: `"01"`, `"+1"`, `"1_000"`, `" 1"`, `"-0"`, `"0x1"`, `"1.0"` for `int`; `"256"` for `byte`; `ab` and `""`
  for `char`; an upper case `Guid` and one in braces; `red`, `"0"` and the second name of an alias for an enum.
- Expected: GBLD0308 at the key for each, and no object.

## TC-SER-036 Dictionary keys that cannot be written

- Clause: GoldBull design: dictionary keys; 09 §4.1; GBLD0310
- Input: An enum key without a declared name; a lone surrogate `char` key.
- Expected: The first fails with an exception, the second with GBLD0310; nothing is written.

## TC-SER-037 Byte memory

- Clause: GoldBull design: byte binding
- Input: `b"AQID"` and `b""` for `Memory<byte>`, `ReadOnlyMemory<byte>` and `ImmutableArray<byte>`; then `[1, 2]` for each.
- Expected: The octets, written back as `b"AQID"` and `b""`. A List is GBLD0308.

## TC-SER-038 Tuples

- Clause: GoldBull design: tuple binding
- Input: `[1]`, `[1, "a"]` and a list of nine integers for `ValueTuple` and `Tuple` of those arities, and a nested
  `(int, (int, int))` as `[1, [2, 3]]`.
- Expected: The items in order; each writes the same List, the nine element one without nesting.
- Also: a tuple as a dictionary value, `{a: [1, "a"]}`, binds and writes back.

## TC-SER-039 Tuples that do not bind

- Clause: GoldBull design: tuple binding; GBLD0308
- Input: For `(int, string)`: `[]`, `[1]`, `[1, "a", 2]`, `["a", "a"]`, `{item1: 1; item2: "a"}`.
- Expected: GBLD0308 for each, at the value or at the wrong element, and no object.

## TC-SER-040 KeyValuePair

- Clause: GoldBull design: pair binding; GBLD0505; GBLD0506; GBLD0308
- Input: For `KeyValuePair<string, int>`: `{key: "a"; value: 1}`, `{key: "a"}`, `{key: "a"; value: 1; x: 2}`, `["a", 1]`.
- Expected: The first binds and writes `{key:"a";value:1}`. Then GBLD0505, GBLD0506 and GBLD0308.

## TC-SER-041 Version, IPEndPoint and IPNetwork

- Clause: GoldBull design: string types
- Input: `"1.2"`, `"1.2.3.4"` for `Version`; `"1.2.3.4:80"`, `"[::1]:80"` for `IPEndPoint`; `"10.0.0.0/8"`, `"2001:db8::/32"`
  for `IPNetwork`.
- Expected: The values, written back as the same Strings.

## TC-SER-042 Malformed Version, IPEndPoint and IPNetwork

- Clause: GoldBull design: string types; GBLD0308
- Input: `"1"`, `"1.2.3.4.5"`, `"1.-2"`, `"a"` for `Version`; `"1.2.3.4"`, `"::1"`, `"[::1]"`, `"1.2.3.4:65536"`,
  `"host:80"` for `IPEndPoint`; `"10.0.0.0"`, `"10.0.0.0/33"`, `"x/8"` for `IPNetwork`; and `1` for each type.
- Expected: GBLD0308 at the value for each, and no object.
- Also: writing an `IPAddress`, `IPEndPoint` or `IPNetwork` whose address has a zone identifier fails with an
  `InvalidOperationException` and no diagnostic code.

## TC-SER-043 Regex forms

- Clause: GoldBull design: Regex binding
- Input: `"^a+$"`; `{pattern: "a"; options: ["IgnoreCase", "Multiline"]}`; `{pattern: "a"; options: []}`.
- Expected: Regex values with those patterns and options. Writing gives a String when the options are `None`, else the map with
  the option names; both read back equal. Reading ignores `Compiled`: `{pattern: "a"; options: ["IgnoreCase", "Compiled"]}` gives
  `IgnoreCase` only and `["Compiled"]` alone gives `None`. Writing a `Regex` that the program built with
  `Compiled` still names it in `options`.
- Also: `Compiled` is read and not applied.

## TC-SER-044 Regex that does not bind

- Clause: GoldBull design: Regex binding; 05 §2.3; GBLD0022; GBLD0026; GBLD0412; GBLD0308
- Input: A pattern of 1025 bytes; `"a{1001}"`; `"("`; `{pattern: "a"; options: ["Nope"]}`; `{options: []}`; `1`.
- Expected: GBLD0022, GBLD0026, GBLD0412, GBLD0308, GBLD0505 and GBLD0308, the same in the String and map forms for the pattern
  codes. No `Regex` is built for the first two.
- Also: a repetition hidden by ignored white space, a comment, the scope of the `x` option or a character class counts,
  giving GBLD0026: `( {1000}){1000}(?x)`, `(?x:a)( {1000}){1000}`, `((?x)a)( {1000}){1000}`, `[-[]( {1000}){1000}]`, and
  `(?x)#[` LF `(?-x)( {1000}){1000}]`. What the engine ignores does not count: `(?x) a {1000} # ( {1000}){1000}` and
  `(?x)[a #]{1000}` bind.

## TC-SER-045 Regex match timeout

- Clause: GoldBull design: Regex binding
- Input: Read a Regex from each form with default options, then with `RegexMatchTimeout` of 250 ms.
- Expected: `MatchTimeout` is 1 second, then 250 ms; never infinite.

## TC-SER-046 Types of generated code are hidden

- Clause: GoldBull design
- Input: The public types of the core assembly that carry `EditorBrowsable(Never)`.
- Expected: Exactly `LodeKeyInfo<TKey>`, `LodeMember<T>`, `LodeMemberValues`, `LodeMetadata`, `LodeRegistryEntry`,
  `LodeTag`, `LodeTagSwitch`, `KeyConverters` and `PrimitiveConverters`.
