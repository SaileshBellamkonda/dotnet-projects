# Lode: conformance levels and versions

This chapter says what a reader has to implement to claim Lode, and how versions are declared and read. The words MUST,
MUST NOT, SHOULD and MAY in capitals have the meanings of BCP 14. Examples are non-normative.

## 1. Levels

| Level | Reads | Builds on |
|---|---|---|
| Core | data-profile documents | nothing |
| Expressions | full-profile documents and evaluates them | Core |
| Schema | schema documents and validates values | Expressions |

A reader claims one level and every level it builds on. Each is complete in itself: a program that needs no evaluation can
stop at Core.

### 1.1 Core

A Core reader implements [the lexical rules](02-lexical-rules.md), the data profile of [the grammar](03-grammar.md),
[the data model](04-data-model.md) with the [standard and user tags](12-tags-and-polymorphism.md),
[the limits](05-profiles-and-safety.md#2-limits) that apply to reading, the
[canonical forms](09-interop-and-canonical-form.md#4-canonical-forms) if it writes, and the diagnostics of groups `00`
to `03` and `06`, together with `GBLD0515`.

It records `%schema` and does not load it. Where a request body carries the directive, it reports the warning
`GBLD0515`, as [the HTTP rules](10-http-and-aspnetcore.md#2-requests) require. It reports a full-profile construct, and `%profile full`, as
`GBLD0301`. A library that converts to or from JSON follows
[the mappings](09-interop-and-canonical-form.md#1-json-to-lode).

### 1.2 Expressions

An Expressions reader adds [evaluation](06-expressions.md): the full profile, references, `let`, imports, the standard
functions and the limits and `04` diagnostics of evaluation. It reads `type` declarations and leaves them out of the
result, and it does not validate.

### 1.3 Schema

A Schema reader adds [validation](07-schema-and-constraints.md), the `%schema` reference with its
[resolving rules](05-profiles-and-safety.md#4-resolving-schemas-and-imports) and the `05` diagnostics. Schema documents
use expressions in defaults and `where` clauses, which is why the level builds on Expressions.

### 1.4 Claiming a level

A conforming reader passes every vector of the conformance corpus whose `level` and `since` it covers. It MUST NOT accept
a document that a vector of its level rejects, and it MUST report the listed codes with their positions.

## 2. Versions

A document declares its version with the header `%lode <major>[.<minor>]`, as the first directive. `%lode 1` means
`%lode 1.0`, and a document without a header is version 1.0, permanently.

```lode
%lode 1.1
name: "api"
```

A reader declares the highest `major.minor` that it implements.

| Document | Reader of 1.0 | Code |
|---|---|---|
| no header, `%lode 1`, `%lode 1.0` | reads | none |
| `%lode 1.1` | rejects, unless the lenient option is set | `GBLD0225` |
| `%lode 1.1` with the lenient option | reads and warns, and fails at the first construct it does not know with the code of that error | `GBLD0602` |
| `%lode 2` | rejects, the version is never guessed | `GBLD0226` |
| a malformed header such as `%lode one` | rejects | `GBLD0224` |

The code of the failure is the one a reader of that version gives the construct, such as `GBLD0201` or `GBLD0220`. The
option has no effect on a different major version.

### 2.1 Changing versions

- A minor version is additive: it adds syntax or standard tags and never changes the meaning of a document that was valid
  under an earlier minor of the same major. It may add diagnostic codes, and a code is never reused.
- A major version may break documents.
- A writer declares the lowest version that covers the constructs it writes.

## 3. Constructs and their versions

Every construct of the specification exists since a version, and the vectors of the corpus carry the version they need.

| Constructs | Since |
|---|---|
| lexical rules, grammar of both profiles, directives | 1.0 |
| data model and standard tags | 1.0 |
| expressions, standard functions, imports | 1.0 |
| types, constraints, `%schema` | 1.0 |
| canonical forms and JSON mappings | 1.0 |
| all diagnostic codes of [the catalogue](08-diagnostics.md) | 1.0 |

A later minor version marks each construct that it adds at the place where the construct is defined, and adds a row here.
