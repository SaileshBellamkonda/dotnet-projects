# Test cases: host functions and imports

A clause names a chapter and section of `docs/guide/lode/` by number or a diagnostic code of chapter 08. Documents are
read under the full profile. The resolver is an in-memory double with an allow-list that records its calls. In inputs `⏎`
is LF.

Code spans that a bullet lists side by side are separate documents, each read on its own.

## TC-IMPORT-001 Host function

- Clause: 06 §9
- Preconditions: `host.env` returns `"prod"` for `DEPLOY_ENV`.
- Input: The sample document of chapter 06 section 9.
- Expected: `env` is `prod` and `replicas` is 3.

## TC-IMPORT-002 Registry accepts only the host prefix

- Clause: 06 §9
- Input: Register `env`, `host.` and `len`.
- Expected: Each registration is refused with an `ArgumentException`.

## TC-IMPORT-003 Unregistered host function

- Clause: 06 §1, §9; GBLD0405
- Input: `a: (host.env("X"))`, `a: (false ? host.env("X") : 1)`, with no function registered.
- Expected: GBLD0405 at the function name.

## TC-IMPORT-004 Failing host function

- Clause: 06 §9; GBLD0415
- Preconditions: A function that throws with the text `secret-token`; one that returns no Lode value.
- Input: `a: (host.f())`.
- Expected: GBLD0415 for both, and no diagnostic text holds `secret-token`.

## TC-IMPORT-005 Host results count towards limits

- Clause: 06 §9; 05 §2.2; GBLD0013
- Preconditions: `MaxStringBytes` is 4; a function returns a 5 byte string.
- Input: `a: (host.f())`.
- Expected: GBLD0013.

## TC-IMPORT-006 Host time limit

- Clause: 05 §5; 06 §9; GBLD0029
- Preconditions: `HostTimeout` is 100 ms; the function waits for its cancellation token.
- Input: `a: (host.slow())`.
- Expected: GBLD0029 at the function name, and the token was cancelled.

## TC-IMPORT-007 Import binds the evaluated value

- Clause: 06 §10
- Preconditions: `./defaults.lode` is `port: (80 + 1)`.
- Input: `import "./defaults.lode" as d⏎service { ...d; name: "o" }`.
- Expected: `{service: {port: 81, name: "o"}}`, without `d`.

## TC-IMPORT-008 No resolver and unknown reference

- Clause: 06 §10; 05 §4; GBLD0410
- Input: `import "a.lode" as a` without a resolver, then with a resolver that cannot load the allowed reference.
- Expected: GBLD0410 at the reference.

## TC-IMPORT-009 Reference outside the allow-list

- Clause: 05 §4; GBLD0413
- Input: The same with an empty allow-list.
- Expected: GBLD0413, and the resolver loads nothing.

## TC-IMPORT-010 Imported document sees nothing of the importer

- Clause: 06 §10; GBLD0401
- Preconditions: `b.lode` is `v: (x)`.
- Input: `x: 1⏎import "b.lode" as b`.
- Expected: GBLD0401 with `Source` naming `b.lode`.

## TC-IMPORT-011 Only data of the import is visible

- Clause: 06 §10
- Preconditions: `b.lode` declares `let h: 1` and `k: 2`.
- Input: `import "b.lode" as b⏎v: (b.h)`.
- Expected: GBLD0408.

## TC-IMPORT-012 Import cycle

- Clause: 06 §10; 05 §4; GBLD0411
- Preconditions: `a.lode` imports `b.lode`, which imports `a.lode`.
- Input: `a.lode`, and a document that imports itself.
- Expected: GBLD0411.

## TC-IMPORT-013 Number of imports

- Clause: 05 §2; GBLD0017
- Preconditions: `MaxImports` is 2.
- Input: Three imports of the same reference under three names.
- Expected: GBLD0017 at the third `import` entry, and the resolver was called at most twice.

## TC-IMPORT-014 Import depth

- Clause: 05 §2; GBLD0018
- Preconditions: `MaxImportDepth` is 2.
- Input: A chain of three nested imports.
- Expected: GBLD0018, and the third document is not loaded.

## TC-IMPORT-015 Total input bytes

- Clause: 05 §2; GBLD0019
- Preconditions: `MaxTotalBytes` is 100; the imported document is 200 bytes.
- Input: One import.
- Expected: GBLD0019 at the `import` entry.

## TC-IMPORT-016 Resolve time limit

- Clause: 05 §2, §4; GBLD0025
- Preconditions: `ResolveTimeout` is 100 ms; the resolver waits for its token.
- Input: One import.
- Expected: GBLD0025 at the reference, and the token was cancelled.

## TC-IMPORT-017 The resolver is told the most bytes

- Clause: GoldBull design; 05 §2
- Preconditions: `MaxDocumentBytes` 200 and `MaxTotalBytes` 300; a schema with `MaxSchemaBytes` 500.
- Input: A document of 41 bytes that imports `a.lode` (150 bytes) and `b.lode`; a schema that imports a schema.
- Expected: The resolver is given 200, then 109 (what is left of the total); for the schema, 500. An answer of
  400 bytes with `MaxDocumentBytes` 100 is GBLD0010 in the imported document, not GBLD0019.
