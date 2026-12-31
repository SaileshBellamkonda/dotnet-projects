# Test cases: conformance corpus, hostile input and AOT

A clause names a chapter and section of `docs/guide/lode/` by number, a diagnostic code of chapter 08 or a section of
[the specification internals](../spec-internals.md) (`INT`). Where a case bounds allocation, it measures the bytes
allocated by the reading thread.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-CORPUS-001 Every vector passes

- Clause: 13 §1.4; INT Corpus
- Input: All vectors of level `core` in the corpus folder, read byte for byte with their `profile`,
  `options` and the setup members of `FORMAT.txt`: `schema`, `type`, `validate`, `schemas`, `imports`, `hostFunctions`,
  `registry`, `requestBody` and `convert`.
- Expected: For success the compact output equals the expected file (JSON compared by value); otherwise the listed
  codes and positions, all of them, in order.

## TC-CORPUS-002 Every vector has a test

- Clause: INT Corpus; GoldBull design: the coverage check
- Input: The files of the corpus folder.
- Expected: The test fails when a vector of a covered level is not run, when a file belongs to no vector, or when a
  vector lacks its description or input.

## TC-CORPUS-003 Vector descriptions are well formed

- Clause: INT Corpus
- Input: Every `case.json`.
- Expected: `since` and `level` are present with allowed values, no unknown member, no expected file beside an Error
  diagnostic.

## TC-HOSTILE-001 Deep nesting of every kind

- Clause: 05 §3; GBLD0011
- Input: Four documents on a thread with a 256 KiB stack: 1000000 `[`; 1000000 `{a:`; 1000000 `@a(`; and
  `a.` 1000000 times followed by `a: 1`.
- Expected: GBLD0011 for each, at the 65th level: 1:65, 1:193, 1:192 and 1:127; no crash.

## TC-HOSTILE-002 Many keys and one duplicate

- Clause: 05 §3; GBLD0302
- Input: 200000 distinct keys, the first repeated at the end, `MaxNodes` default.
- Expected: GBLD0302 within 5 seconds.

## TC-HOSTILE-003 Keys chosen to collide

- Clause: 05 §3
- Input: 50000 keys of equal length that differ only in the middle, and 50000 dotted keys under one prefix.
- Expected: Both read without diagnostics within 5 seconds, giving 50000 entries.

## TC-HOSTILE-004 Huge single tokens

- Clause: 05 §2; GBLD0013; GBLD0014; GBLD0015
- Input: Six documents of 15 MiB, one each: an unterminated string; an unterminated raw string; an
  unterminated `/*` comment; a key; a tag name after `a: @`; a number after `a: `.
- Expected: GBLD0013, GBLD0013, GBLD0107 at 1:1, GBLD0014 at 1:1, GBLD0014 at 1:4 and GBLD0015 at 1:4, each within
  5 seconds with less than 32 MiB allocated by the reader.

## TC-HOSTILE-005 Invalid UTF-8 anywhere

- Clause: 02 §1; GBLD0001
- Input: `‹C0›‹AF›`, a truncated sequence at the end of input, and a lone continuation byte, each in a key, string,
  comment and between tokens.
- Expected: GBLD0001 each time.

## TC-HOSTILE-006 Every prefix and random mutations

- Clause: 05 §3; 08 §11
- Input: Every prefix of a document that uses every construct, and 10000 seeded byte mutations of it.
- Expected: Data or diagnostics for each, no exception, no data beside an Error, and positions inside the input.

## TC-HOSTILE-007 Type confusion through tags

- Clause: 12 §7; 05 §3; GBLD0306; GBLD0303
- Preconditions: `RejectUnknownTags` is off.
- Input: Typed reads with `@System.IO.FileInfo("x")`, a tag of another registry, and `@uri(["x"])`.
- Expected: GBLD0306, GBLD0306, GBLD0303; no object is constructed.

## TC-AOT-001 The smoke host output

- Clause: 11 §5
- Input: Run `Lode.AotSmoke`, which reads, writes, transcodes and binds a generated sample.
- Expected: Exit 0 and output equal to `expected-output.txt`, line endings aside. The same after a native publish, with
  no trim or AOT warning. No unit test carries this case.
