# Lode: profiles and safety

A Lode document can come from a file that its owner wrote or from a sender nobody trusts. This chapter defines the two
profiles of the language, the limits every reader enforces and the rules for untrusted input. Errors are identified by
the codes of [the diagnostics chapter](08-diagnostics.md). The words MUST, MUST NOT, SHOULD and MAY in capitals have
the meanings of BCP 14. Examples are non-normative.

## 1. The two profiles

| Profile | Contains | Meant for |
|---|---|---|
| `data` | literals, tags, lists, maps, blocks and dotted keys | request and response bodies, stored data |
| `full` | the data profile plus expressions, references, `let`, `import`, `t"…"`, spread and types | configuration files |

A data-profile reader evaluates nothing. It reads no file, calls no function and resolves no name. It records a
`%schema` directive and does not load it; loading a schema is a [separate step](#4-resolving-schemas-and-imports) that
only a resolver registered by the program performs. The full profile is described by
[the grammar](03-grammar.md#8-the-full-profile).

### 1.1 Choosing the profile

The program that reads a document chooses the profile. A reader MUST use the data profile unless the program asks for the
full one. The `%profile` directive states what a document was written for; it never widens what the reader allows.

| Reader | `%profile` | Result |
|---|---|---|
| data | none or `data` | read as data |
| data | `full` | error `GBLD0301` at the directive |
| full | none or `full` | read and evaluated |
| full | `data` | read as data; full-profile syntax is an error |

A full-profile construct in a document that is read as data is error `GBLD0301`.

```lode
%profile data

retries: 3
```

### 1.2 Data is a subset of full

Every document that the data profile accepts MUST produce the same data under the full profile. The full profile adds
syntax and changes none:

- plain strings never interpolate, only `t"…"` does;
- the words `let`, `type`, `import` and `where` remain keys wherever the data profile allows a key;
- a `-` inside a name stays part of the name.

The result of evaluating a full-profile document is itself a data-profile document: it holds no expression, no reference
and no `let` or `type` entry.

## 2. Limits

A reader, evaluator and validator MUST enforce the limits below. The program MAY change them, to any positive value; it
cannot switch them off. Each limit is checked before the memory or the work that would breach it is spent, and a breach
stops the operation. The one exception is `MaxDiagnostics`, which only shortens the list of diagnostics. One operation is one read, evaluation or validation, with everything it imports and loads.

| `LodeLimits` member | Default | Bounds | Code |
|---|---|---|---|
| `MaxDocumentBytes` | 16777216 | bytes of one input | `GBLD0010` |
| `MaxTotalBytes` | 67108864 | bytes of all inputs of an operation | `GBLD0019` |
| `MaxSchemaBytes` | 1048576 | bytes of one loaded schema | `GBLD0514` |
| `MaxDepth` | 64 | nesting levels | `GBLD0011` |
| `MaxEvaluationDepth` | 512 | nested evaluations in progress | `GBLD0028` |
| `MaxNodes` | 1000000 | values | `GBLD0012` |
| `MaxStringBytes` | 4194304 | UTF-8 bytes of one string or bytes value | `GBLD0013` |
| `MaxKeyBytes` | 1024 | UTF-8 bytes of one key, label or tag name | `GBLD0014` |
| `MaxNumberChars` | 1024 | characters of one number, duration or `@decimal` or `@duration` argument | `GBLD0015` |
| `MaxExpressionOperators` | 1000 | operators of one expression or type | `GBLD0020` |
| `MaxExpressionSteps` | 1000000 | evaluation work | `GBLD0016` |
| `MaxComputedBytes` | 67108864 | bytes of the strings that evaluation creates | `GBLD0021` |
| `MaxPatternBytes` | 1024 | UTF-8 bytes of one pattern | `GBLD0022` |
| `MaxPatternSize` | 1000 | size of one pattern with repetitions written out | `GBLD0026` |
| `MaxPatterns` | 64 | distinct patterns of an operation | `GBLD0027` |
| `MaxValidationSteps` | 10000000 | validation work | `GBLD0023` |
| `MaxImports` | 16 | imported documents and loaded schemas | `GBLD0017` |
| `MaxImportDepth` | 8 | imports inside imports | `GBLD0018` |
| `ResolveTimeout` | 10 seconds | time spent in resolvers | `GBLD0025` |
| `HostTimeout` | 10 seconds | time spent in host functions | `GBLD0029` |
| `MaxDiagnostics` | 100 | diagnostics returned | `GBLD0024` |

An HTTP server uses smaller defaults for [request bodies](10-http-and-aspnetcore.md#2-requests).

A limit is breached when the count exceeds it; a count equal to the limit is allowed. `MaxImports`, `MaxTotalBytes`,
`MaxNodes`, the step and byte budgets, `ResolveTimeout` and `HostTimeout` count once for the whole operation, not per
document. A document imported twice counts twice.

### 2.1 Depth

The root is depth 1. Each of the following adds a level: a map, a list, a tag payload, a map that a label or a dotted key
implies, a parenthesized expression, the arguments of a call, an index step, an interpolation, a comprehension, a
record, list, map or tag type, and a `len(…)` term.

Block comment nesting is counted on its own, from 1 for the outermost comment, and compared with `MaxDepth`.

The depth of a computed value is checked like that of a written one.

`MaxExpressionOperators` counts the unary, binary and conditional operators, member steps and index steps of one
outermost expression, including those nested in it, and the steps of a reference used as a value. In a type it counts the
`|` and `&` operators of one outermost type. It bounds the size of one expression, not the depth of evaluation.

`MaxEvaluationDepth` bounds recursion in an evaluator and a validator. It counts every evaluation that is in progress
inside another: each operator of a chain such as `1 + 1 + 1` (so with the defaults a left-deep chain reaches this limit before
`MaxExpressionOperators`), each access, call, comprehension and bracket, each
reference followed, each type term and each type name followed. The count carries on through references and imports and
never starts again. A value that was computed earlier counts with the depth it had, so the order of the entries does not
change whether the limit is breached.

### 2.2 Values, bytes and numbers

- `MaxNodes` counts every value that is read or created, the root and intermediate results included. A value copied through a
  reference, a spread or a comprehension counts again each time, and the count is checked before the copy is made.
- Entries removed with `/-` count like other entries.
- While a schema is loaded, `MaxNodes` also bounds the tags of its types. For each declared type, imported ones included,
  count 1 for each tag term directly in its alternatives and, for each direct term that names a declared type, the number
  of distinct tags that type can carry. Terms inside records, lists, maps and tag payloads do not count. When the sum over
  all types exceeds `MaxNodes`, the error is `GBLD0012` at the term that passes it.
- `MaxNumberChars` counts every character of a number or duration literal: sign, prefix, point, `_` and units included.
- The schema that `%schema` names counts as one of `MaxImports`, like each schema that it imports.
- `MaxStringBytes`, `MaxKeyBytes` and `MaxNumberChars` apply to computed values as to written ones. An evaluator works
  out the size of a string or a product before it allocates it.
- `MaxNumberChars` also applies to the string argument of `@decimal` and `@duration`, and a reader checks it before it
  parses the argument.
- `MaxComputedBytes` counts the bytes of every string and bytes value that evaluation creates, whether or not it reaches
  the result.

### 2.3 Work

An evaluation step is one operation, plus one for every 64 bytes, list elements, map entries or digits that the operation
reads or produces. Compiling a pattern costs one step for each unit of its
size. Matching costs one step, plus the number of
64-byte blocks of input multiplied by the size of the pattern divided by 64, both rounded up.

A call of a host function costs 100 steps, plus the cost of its arguments and its result.

A validation step is one value checked against one type term, plus one for every 64 bytes, list elements or map entries
that the check reads. The `where` clauses of a type and pattern matching are
charged to the validation budget at the same rates.

A pattern is a .NET regular expression, and it MUST be matched as `RegexOptions.NonBacktracking` matches it, in time
that grows linearly with the input. A pattern that this option rejects, such as one with a backreference, a lookaround or
an atomic group, is invalid, and so is one that the engine cannot build.

That engine builds its automaton while it matches. Its own cap on the automaton, after which it simulates the states
instead, bounds that memory, and these limits bound what is given to it:

- The size of a pattern is 1 for each character, class or escape, except that a repeated item counts as many times as the
  largest count written for it: `x{5}`, `x{2,5}` and `x{5,}` each count 5 times the size of `x`, and nested repetitions
  multiply. A reader MUST check `MaxPatternSize` before it gives the pattern to the engine.
- `MaxPatterns` bounds the compiled patterns that one operation holds.

A type MAY refer to itself only through a record field, a list element, a map value or a tag payload. A cycle of type
names that reaches none of these is an error.

### 2.4 Reader options

| Option | Default | Effect |
|---|---|---|
| `Lenient` | off | accepts a newer minor version, see [codes](08-diagnostics.md#4-syntax-and-directives) |
| `RejectUnknownTags` | off | reports an [unknown tag](12-tags-and-polymorphism.md#4-resolution-order) as `GBLD0305` |

## 3. Untrusted input

A reader of input from an untrusted sender MUST:

- read it under the data profile;
- enforce the limits while it reads, before it allocates memory for the value that breaches them;
- bound its recursion by `MaxDepth` and `MaxEvaluationDepth`, so that nesting cannot exhaust the stack;
- find a repeated key in time that grows linearly with the number of keys, and reject it;
- return no data when it reports an error;
- resolve no `%schema` reference that the input names, and no import.

A tag name MUST NOT select a program type. Types behind tag names come only from a registry that the program declares.

A program SHOULD treat the excerpt and the names in a diagnostic as untrusted text, and SHOULD NOT write them to a log
that holds data of higher sensitivity than the document.

## 4. Resolving schemas and imports

A reference written in a document is an outbound request and a file read chosen by its author. A reader therefore never
resolves one by itself. Loading is done by a resolver that the program registers, and none is registered by default. A
request body never selects its schema.

A resolver MUST hold an allow-list, and an empty list allows nothing. A reference outside it is reported as `GBLD0512`
for a schema and `GBLD0413` for an import.

- A file resolver reaches only files under the allowed root folders. It first checks the path as written, with `..`
  removed, and refuses one outside the roots without looking at the file system, so that the answer does not reveal
  whether a file exists. It then resolves symbolic links and checks the result again.
- A relative reference is read against the folder or address of the document that holds it. A document without a location
  has no base, and its relative references cannot be resolved.
- An address resolver accepts `https` only, to allowed hosts, and only content served as
  `application/vnd.goldbull.lode` or a media type with the `+lode` suffix. It refuses loopback, private and link-local addresses
  unless the list names them, checking the address it connects to. It follows no redirect to another host. Plain `http`
  is possible only to a loopback address and only when the program turns it on.
- A resolver reads no more than the size limit of the content and stops at `ResolveTimeout`.
- A `sha256:` pin is checked over the bytes as received, before they are parsed. A mismatch is `GBLD0513`.
- An import cycle is `GBLD0411`.

## 5. Full-profile documents

Evaluation ends whenever every host function returns, because the language has no user functions and no recursion, and
the limits bound what the language itself costs. A document can still use them in full, so a program SHOULD use the full profile only for documents whose author it
trusts.

No host function and no import is available unless the program provides it. A program that allows a function such as
reading an environment variable gives every document it evaluates that access, except
[HTTP request bodies](10-http-and-aspnetcore.md#2-requests). What a host function returns counts
towards the limits. An evaluator passes each host function a cancellation token that is cancelled when `HostTimeout` is
spent, and cannot stop a function that ignores it.
