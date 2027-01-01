# Test cases: data model, equality and tags

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Unless a case
says otherwise, the reader has the data profile and defaults. Positions are line:column.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-MODEL-001 Every value has one kind

- Clause: 04 §1
- Input: `[null, true, 1, 1.5, @f64("nan"), "s", b"", 2026-12-12T09:30:00Z, 2026-12-12, 09:30:00, 1s,
  @uuid("6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11"), @ip("10.0.0.1"), @uri("a"), [], {}, @Off]`.
- Expected: The kinds Null, Boolean, Integer, Number, Float, String, Bytes, Timestamp, Date, Time, Duration, Uuid,
  IpAddress, Uri, List, Map and Tagged in this order.

## TC-MODEL-002 Kinds are never equal to each other

- Clause: 04 §6
- Input: `1`, `1.0`, `"1"`, `@decimal("1")`.
- Expected: Only `1.0` and `@decimal("1")` share a kind, and no two of the four are equal.

## TC-MODEL-003 Number equality uses digits and exponent

- Clause: 04 §6; INT Equality
- Input: `19.9` and `19.90`; `1E+3` and `1e3`.
- Expected: The first pair differs, the second is equal.

## TC-MODEL-004 Float, offset and string equality

- Clause: 04 §6
- Input: `@f64("nan")` twice; `2026-12-12T09:30:00Z`, `2026-12-12T09:30:00+00:00` and
  `2026-12-12T09:30:00-00:00`; `2026-12-12T10:00:00+01:00` against `2026-12-12T09:00:00Z`; the times `10:00:00` and
  `10:00:00.000`; the string `é` as U+00E9 and as U+0065 U+0301.
- Expected: The NaNs are equal, the three zero offsets are equal, the two timestamps of one instant differ, the times
  are equal and the strings differ.

## TC-MODEL-005 Maps ignore order, lists keep it

- Clause: 04 §2, §6
- Input: `{a: 1; b: 2}` and `{b: 2; a: 1}`; `[1,2]` and `[2,1]`.
- Expected: The maps are equal and keep their written order; the lists differ.

## TC-MODEL-006 Equal values have equal hashes

- Clause: 04 §6; GoldBull design: hashing matches equality
- Input: Both members of every equal pair of TC-MODEL-003 to TC-MODEL-005.
- Expected: Equal hash codes, and each pair counts once in a hash set.

## TC-MODEL-007 User tag with and without payload

- Clause: 04 §5; 12 §2; 03 §4
- Input: `[@Empty, @Empty(), @Empty(null), @Empty({}), @a.b.C("x")]`.
- Expected: The first two are equal and have no payload. `@Empty(null)` and `@Empty({})` differ from them and from each
  other. The last has the name `a.b.C` and a String payload.

## TC-MODEL-008 Tag names are case-sensitive

- Clause: 04 §3; 12 §1
- Input: `[@DateTime("x"), @Duration(1)]`.
- Expected: Two Tagged values; no standard tag check runs.

## TC-MODEL-009 Glued parenthesis and payload over lines

- Clause: 03 §4
- Input: `a: @Get({⏎  path: "/"⏎})` (`⏎` is LF), and `a: @Empty (1)`.
- Expected: The first is a Tagged value with a map payload. The second is GBLD0203 at 1:11.

## TC-MODEL-010 More than one payload

- Clause: 03 §4; GBLD0207
- Input: `a: @t(1, 2)`.
- Expected: GBLD0207 at 1:8.

## TC-MODEL-011 Unknown tags are kept

- Clause: 04 §5; 12 §4
- Input: `a: @Foo({x: 1})`.
- Expected: A Tagged value `Foo` with `{x: 1}`.

## TC-MODEL-012 Unknown tags rejected on request

- Clause: 05 §2.4; 12 §4; GBLD0305
- Preconditions: `RejectUnknownTags` is on.
- Input: `a: @Foo`, and `a: @duration("1s")`.
- Expected: GBLD0305 at 1:4 for the first; the second reads.

## TC-MODEL-013 A node built by a program

- Clause: 04 §1, §2; GoldBull design: the model checks its own values
- Input: Build a map with the key `a` twice, and a Tagged value with the name `duration`.
- Expected: Each is refused with an `ArgumentException`.

## TC-STDTAG-001 Duration tag

- Clause: 04 §3; 12 §1
- Input: `[@duration("90min"), 1h30min, @duration("0.5min"), 30s]`.
- Expected: The first two are equal, and the last two are equal.

## TC-STDTAG-002 Time related tags

- Clause: 12 §1
- Input: `@datetime("2026-12-12T09:30:00.500+00:00")`, `@date("2026-12-12")`, `@time("09:30:00.000")`.
- Expected: Equal to the literals `2026-12-12T09:30:00.5Z`, `2026-12-12` and `09:30:00`.

## TC-STDTAG-003 Decimal tag

- Clause: 04 §3, §4; 12 §1
- Input: `[@decimal("19.90"), @decimal("1E+3"), @decimal("1"), @decimal("-0.5")]`.
- Expected: Numbers with the text `19.90`, `1e3`, `1` and `-0.5`; the first equals the literal `19.90`.

## TC-STDTAG-004 Uuid tag

- Clause: 04 §3, §6
- Input: `@uuid("6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11")` and the lower case spelling.
- Expected: One Uuid value.

## TC-STDTAG-005 Ip tag

- Clause: 04 §3, §6; 12 §1
- Input: `@ip("10.0.0.1")`, `@ip("2001:DB8:0:0:0:0:0:1")`, `@ip("2001:db8::1")`, `@ip("::ffff:10.0.0.1")`.
- Expected: IPv4; the two IPv6 spellings are equal; the mapped address is IPv6 and not equal to the IPv4 one.

## TC-STDTAG-006 Uri tag keeps its text

- Clause: 04 §6; 12 §1
- Input: `@uri("HTTP://Example.com/a")`, `@uri("http://example.com/a")`, `@uri("../x?y#z")`.
- Expected: The first two differ; the text of each is unchanged.

## TC-STDTAG-007 Bytes tags

- Clause: 04 §3; 12 §1
- Input: `b"Cg=="`, `@b64("Cg==")`, `x"0a"`, `@hex("0A")`.
- Expected: One Bytes value holding the octet 0A.

## TC-STDTAG-008 Float tag

- Clause: 04 §4; 12 §1
- Input: `[@f64("nan"), @f64("inf"), @f64("-inf")]`.
- Expected: Float values NaN and both infinities.

## TC-STDTAG-009 Argument missing or not a string

- Clause: 04 §3; GBLD0303
- Input: `a: @duration`, `a: @duration()`, `a: @duration(5)`, `a: @uuid(null)`, `a: @ip(["x"])`.
- Expected: GBLD0303 at 1:4 for each.

## TC-STDTAG-010 Argument with a wrong format

- Clause: 04 §3, §4; 12 §1; GBLD0304
- Input: `@duration("5m")`, `@datetime("2026-12-12 09:30:00Z")`, `@date("2026-02-30")`, `@time("09:30")`,
  `@decimal("abc")`, `@uuid("6f1c2c4e0a3b4c559d521d1f0f6c9a11")`, `@ip("010.0.0.1")`, `@ip("fe80::1%1")`,
  `@ip("10.0.0.0/8")`, `@uri("a b")`, `@hex("abc")`, `@b64("Cg")`, `@b64("Cg ==")`, `@f64("NaN")`,
  `@duration("9999999999d")`, each as the value of `a`.
- Expected: GBLD0304 at the argument for each, which is 1:14 for `@duration`. A tag argument is GBLD0304 also where
  the same text as a literal has another code, such as a date that does not exist.
