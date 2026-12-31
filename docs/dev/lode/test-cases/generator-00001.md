# Test cases: the source generator and the registry file

A clause names a chapter and section of `docs/guide/lode/` by number. Each case compiles a source with the generator, or
builds a project that references it.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-GEN-001 Metadata for records and classes

- Clause: 11 §2
- Input: A partial context with `[LodeSerializable]` of a record and of a class with settable properties.
- Expected: The output compiles without warnings, gives `LodeTypeInfo<T>` for both, and each round-trips.

## TC-GEN-002 Reached types

- Clause: 11 §2
- Input: A listed type whose members reach a nested record, a list, an array, a dictionary and a nullable value type.
- Expected: Each has metadata without being listed.

## TC-GEN-003 No reflection in generated code

- Clause: 11 §2, §5
- Input: The generated trees of the sample of TC-GEN-006.
- Expected: No use of `System.Reflection`, `Activator` or `Type.GetType`, and the publish warnings of trimming and AOT
  are absent from the compilation.

## TC-GEN-004 Incremental output

- Clause: GoldBull design: the generator is incremental
- Input: Run the driver, add an unrelated class, run again.
- Expected: The outputs of the serializer steps are cached.

## TC-GEN-005 Member without a supported type

- Clause: 11 §2
- Input: A listed type with an `object` member, and one with an `IntPtr` member.
- Expected: The Error GBLD0701 at the member, and no crash.

## TC-GEN-006 Polymorphic types

- Clause: 11 §3; 12 §3
- Input: The `Drawing` sample of chapter 11 section 3.
- Expected: The output compiles; the sample document binds a `Circle`, and `Disc` is accepted.

## TC-GEN-007 Registry rules are build errors

- Clause: 12 §3; 11 §3
- Input: One source per rule: a derived type not assignable to the base; a derived type in two entries; a tag name used
  twice (also as an alias); a standard tag name `date` registered; a default that is not a derived type; an
  `IsNewtype` type with two members; a unit type in a slot without a registry that no base registry holds.
- Expected: The Error GBLD0702 at the attribute for each, and no crash.

## TC-GEN-008 Registry listing text

- Clause: 11 §6
- Input: The `Shape` registry in the namespace `Contoso.Shapes`.
- Expected: The generated listing equals the `LodeRegistry.lode` example of chapter 11 section 6, byte for byte with LF,
  including the header, the empty line after it and the final line ending.

## TC-GEN-009 Listing order and omissions

- Clause: 11 §6
- Input: Two bases declared in reverse ordinal order, tags and aliases in reverse order, one without a default, a unit
  and a newtype entry.
- Expected: Bases, tags and aliases are in ordinal order, `default` and `aliases` are left out where absent, `payload`
  is `record`, `newtype` or `unit`, and one empty line separates the bases.

## TC-GEN-010 Listing reads as Lode

- Clause: 11 §6
- Input: The listing of TC-GEN-009.
- Expected: The data-profile reader reads it without diagnostics.

## TC-GEN-011 Matching file builds

- Clause: 11 §6
- Input: A project whose committed `LodeRegistry.lode` matches, once with LF and once with CR LF.
- Expected: The build succeeds and leaves the file unchanged.

## TC-GEN-012 Stale or missing file fails the build

- Clause: 11 §6
- Input: A committed file with another default; then no file.
- Expected: The build fails both times with GBLD0703, which names `LodeRegistry.lode`.

## TC-GEN-013 File without a registry fails the build

- Clause: 11 §6
- Input: A project with no polymorphic type and a `LodeRegistry.lode`; then the same without the file.
- Expected: The first build fails with GBLD0703 and names the file; the second succeeds and creates none.

## TC-GEN-014 Updating the file

- Clause: 11 §6
- Input: The build of TC-GEN-012 with `LodeUpdateRegistry` set to `true`.
- Expected: The build succeeds, the file holds the listing, and the next build without the property succeeds.

## TC-GEN-015 Enum metadata

- Clause: 11 §2
- Input: A listed record with an enum member, a nullable enum, a list of enums and a dictionary with enum values.
- Expected: The output compiles without warnings, uses no reflection over the enum, and round-trips the member names.

## TC-GEN-016 Unsupported dictionary keys

- Clause: 08 §12; GBLD0701; GoldBull design: dictionary keys
- Input: Listed types with a dictionary keyed by a `[Flags]` enum, `bool`, `double`, `DateTime` and a record.
- Expected: The Error GBLD0701 at the member for each, and no crash.

## TC-GEN-017 Metadata for char, DateTime and sets

- Clause: 11 §2; GoldBull design: these types
- Input: A listed record with `char`, `char?`, `DateTime`, `DateTime?`, `HashSet<T>`, `ISet<T>` and `IReadOnlySet<T>`
  members, one set holding a record.
- Expected: The output compiles without warnings, gives metadata for each reached type, and round-trips.

## TC-GEN-018 Metadata for dictionary key types

- Clause: 11 §2; GoldBull design: dictionary keys
- Input: A listed type with dictionaries keyed by an enum, each integer type, `char` and `Guid`, and a `[Flags]` enum member.
- Expected: No GBLD0701; the output compiles without warnings and round-trips.

## TC-GEN-019 Metadata for the collection types

- Clause: GoldBull design: collection binding
- Input: A listed record with one member of every collection and map type of TC-SER-028 to TC-SER-032.
- Expected: The output compiles without warnings, uses no reflection, and each member round-trips.
- Also: a `SortedSet` or `ImmutableSortedSet` of a type that implements neither `IComparable` nor `IComparable<T>` is
  GBLD0701.

## TC-GEN-020 Metadata for the other types

- Clause: GoldBull design: these types
- Input: A listed record with byte memory, `ValueTuple`, `Tuple`, `KeyValuePair`, `Version`, `IPEndPoint`, `IPNetwork` and
  `Regex` members.
- Expected: The output compiles without warnings, uses no reflection, and each member round-trips.
