# Lode: expressions

The full profile computes values: it refers to other entries, combines them with operators and functions, and imports
other documents. This chapter defines what those constructs mean. Their syntax is in
[the grammar](03-grammar.md#8-the-full-profile), the limits are in [profiles and safety](05-profiles-and-safety.md#2-limits)
and the codes are in [the diagnostics](08-diagnostics.md#6-expressions). The words MUST, MUST NOT, SHOULD and MAY in
capitals have the meanings of BCP 14. Examples are non-normative.

## 1. Evaluation

Evaluating a document produces a data-profile document: every expression, reference and interpolation is replaced by its
value, and `let`, `import` and `type` entries are left out.

```lode
%profile full

let base-port: 8000
replicas: 3
listen {
  host: "0.0.0.0"
  port: (base-port + replicas)
}
url: t"http://${listen.host}:${listen.port}/"
```

The result is:

```lode
replicas: 3
listen: { host: "0.0.0.0"; port: 8003 }
url: "http://0.0.0.0:8003/"
```

Expressions stand only inside `( … )`, inside `${ … }`, as a tag payload and inside `where ( … )`. Inside a map or a
list, also one in a tag payload, each entry or element is a value, so a computation there needs its own parentheses, as
in `@Circle({ r: (size * 2) })`.

A reader first checks every expression of a document, including the branches that evaluation will skip, for unknown
names (`GBLD0401`), unknown functions (`GBLD0404`) and unregistered host functions (`GBLD0405`). So
`(false ? nosuch : 1)` is an error. A [`where` clause](#12-where-clauses) is the exception for unknown names: its
names are the fields of the value that it checks, so an unknown one is reported when the clause runs. Errors of kinds,
access, arithmetic, arguments and cycles arise only from what is evaluated.

It then evaluates entries in document order, operands from left to right, and follows each reference when it needs it.
Every entry is evaluated, including a `let` that nothing uses. The first error in this order stops the operation. The
order of the entries does not change the value of a successful result.

## 2. Names and references

### 2.1 Lookup

A name is looked up from the inside out. The reader takes the first of these that declares it:

1. the variable of an enclosing comprehension, the innermost first;
2. the keys, `let` names and `import` aliases of the map that holds the expression;
3. the same in each enclosing map, up to the root.

Only keys that are written in a map are found by name, not keys that a spread adds. A name that none of them declares is
error `GBLD0401`. `$` is the root map of the document, or its root value.

A lookup finds the entry being defined like any other, so `port: (port + 1)` is a cycle. To take a value of the same name
from further out, give the path from the root, as in `$.defaults.port`.

### 2.2 Steps

After a name or `$`, `.name` reads a key of a map and `[index]` reads a list element or a map key. A map takes a String
and a list an Integer counted from 0. A key that is not an identifier is read as `$["content type"]`. A missing key, a
negative index or one past the end, an index of the wrong kind and a step on another kind of value are `GBLD0408`; they do
not give `null`.

Steps see the data of a map only. A `let` name or an import alias is found by its bare name, not through `.name`.

### 2.3 Cycles

A value that depends on itself, directly or through other entries, is error `GBLD0402`. That includes a reference to a map
that contains the referring entry. Only the references that evaluation follows count: a branch that `?:`, `??`, `&&` or
`||` skips follows none.

```text
let a: (b + 1)
let b: (a + 1)
```

## 3. `let`

`let name: value` declares a local binding. Expressions of its map and of the maps inside it can use it, and the result
omits it. The value is written like any other value, so a computation needs parentheses. The
[scope rule](03-grammar.md#8-the-full-profile) says what a `let` name may not repeat (`GBLD0414`).

```lode
%profile full

let endpoints: ["orders", "customers"]
paths: ([for e in endpoints: t"/${e}"])
```

## 4. Spread

`...` adds the content of another value where it stands: the entries of a map inside a map, or the elements of a list
inside a list. It takes a reference or a parenthesized expression. Any other kind is `GBLD0409`. A key that the spread
and the map both give is a duplicate key, `GBLD0302`; use [`merge`](#8-standard-functions) to replace values.

```lode
%profile full

let common: { retries: 3 }
let extra: ["eu"]
service { ...common; name: "orders" }
tags: ["prod", ...extra]
```

## 5. Interpolation

In a `t"…"` string, `${ expr }` is replaced by the text of the value of `expr`.

| Value | Text |
|---|---|
| String | the string |
| Boolean | `true` or `false` |
| Integer, Number | the number's digits, without a tag |
| Timestamp, Date, Time, Duration | the canonical literal |
| Uuid, IpAddress, Uri | the canonical string of the tag argument |

Null, Float, Bytes, List, Map and Tagged values have no text and are `GBLD0403`. The result is a String; its size is
checked before it is built. A plain string never interpolates.

## 6. Operators

From the loosest binding to the tightest:

| Operators | Meaning |
|---|---|
| `c ? a : b` | `a` when `c` is true, else `b` |
| `a ?? b` | `b` when `a` is `null`, else `a` |
| `\|\|` | or |
| `&&` | and |
| `==`, `!=` | equal, not equal |
| `<`, `<=`, `>`, `>=`, `=~` | order and pattern match |
| `+`, `-` | add, subtract, join |
| `*`, `/`, `%` | multiply, divide, remainder |
| `!`, unary `-` | not, negate |
| `.name`, `[index]`, `name(…)` | access and call |

Binary operators of one level group from left to right, and `?:` from right to left. The binary `-` needs
whitespace, a line ending or a comment [on each side](02-lexical-rules.md#41-the-minus-sign-in-identifiers).

`?:`, `&&`, `||` and `??` evaluate only what they need. `==` and `!=` take any two values and are never an error. The conditions of `?:`, `&&`, `||`, `!` and a comprehension are
Boolean values. An operator that does not apply to the kinds it gets is `GBLD0403`; no operator converts a value
silently, except between Integer and Number.

`==` and `!=` use [the equality of the data model](04-data-model.md#6-equality), so `1 == 1.0` and `19.9 == 19.90` are
false. `<`, `<=`, `>` and `>=` compare two numbers by value, two strings by code point, two durations, two dates, two
times, or two timestamps by instant. Anything else, a Float included, is `GBLD0403`.

The two differ on purpose: `==` asks whether two values are the same value of the data model, and the order operators
compare what they measure. So `1 <= 1.0` and `1 >= 1.0` are true while `1 == 1.0` is false.

`s =~ p` is true when the pattern `p` matches anywhere in the string `s`. The pattern follows the rules of
[profiles and safety](05-profiles-and-safety.md#23-work).

### 6.1 Arithmetic

| Left | Operator | Right | Result |
|---|---|---|---|
| Integer | `+ - * / %` | Integer | Integer |
| Number or Integer, one a Number | `+ - * / %` | Number or Integer | Number |
| String | `+` | String | String |
| List | `+` | List | List |
| Duration | `+ -` | Duration | Duration |
| Duration | `* /` | Integer or Number | Duration |
| Integer or Number | `*` | Duration | Duration |
| Duration | `/` | Duration | Number |
| Timestamp | `+ -` | Duration | Timestamp with the same offset |
| Timestamp | `-` | Timestamp | Duration |

- Integer `/` truncates towards zero. `%` is the left operand minus the right one times the quotient truncated towards
  zero, so it takes the sign of the left operand; on a Number it is exact. Unary `-` negates an Integer, a Number or a
  Duration.
- Float values take part in no arithmetic and are `GBLD0403`.
- A Number result keeps digits as decimal arithmetic does: `+` and `-` keep the longer fraction, `*` adds the fraction
  lengths. A quotient that does not end within 34 significant digits is rounded to 34, half to even.
- An Integer and a Number have no range of their own. A computed one obeys `MaxNumberChars` (`GBLD0015`), checked before
  the result is built, also before digits are aligned for operands whose exponents are far apart. A comparison does not
  write out the digits that an exponent stands for.
- A Duration is a count of 100 nanosecond ticks in a signed 64-bit integer, and a Timestamp lies in the years 0001 to 9999. A
  result outside these ranges, a duration that is not a whole number of ticks and a division by zero are `GBLD0407`.

## 7. Comprehensions

A comprehension builds a list from a list: `[for x in xs: e]`, or with a filter `[for x in xs if c: e]`. It stands inside
an expression. `xs` MUST be a list (`GBLD0403` otherwise), `x` is visible in `c` and `e` only, and the result holds the
value of `e` for each element where `c` is true, in order. Use `keys` to walk a map.

```lode
%profile full

let ports: [8000, 8001, 9000]
listeners: ([for p in ports if p < 9000: { port: p }])
```

## 8. Standard functions

The standard functions are always available. An unknown name is `GBLD0404`. A wrong number or kind of arguments is
`GBLD0406`.

| Signature | Result |
|---|---|
| `len(String \| Bytes \| List \| Map) -> Integer` | scalar values, octets, elements or entries |
| `keys(Map) -> List` | the keys, in map order |
| `merge(Map, Map…) -> Map` | one or more maps, later values replacing earlier ones |
| `join(List, String) -> String` | the strings with the separator between them |
| `split(String, String) -> List` | the parts of the first string around the second |
| `lower(String) -> String`, `upper(String) -> String` | case converted |
| `trim(String) -> String` | without leading and trailing blanks |
| `string(value) -> String` | the text that [interpolation](#5-interpolation) would give |

- `merge` does not merge deeper, and keeps each key at the position where it first appears.
- `join` of an empty list is the empty string. An element that is not a String is `GBLD0406`.
- `split` compares code points. Without a match the result holds the whole string, adjacent separators give empty strings,
  and an empty separator is `GBLD0406`.
- `lower` and `upper` use the simple case mappings of Unicode, which map one scalar value to one and do not depend on a
  culture. So `upper` leaves `ß` unchanged.
- `trim` removes spaces, tabs, carriage returns and line feeds.
- `string` takes the kinds that have a text; any other is `GBLD0406`.

In a call, the name before `(` is looked up among functions only, never among keys and `let` names. A key named `len` or
`host` therefore does not hide a function.

## 9. Host functions

A program MAY offer functions of its own, such as reading an environment variable. None is available unless the program
registers it. A registered name MUST start with `host.`, and a registry MUST reject any other. A call of an unregistered
`host.` name is `GBLD0405`.

```lode
%profile full

env: (host.env("DEPLOY_ENV") ?? "dev")
replicas: (env == "prod" ? 3 : 1)
```

A host function returns a Lode value, which counts towards the limits like any other. A function that fails, or returns
something that is not a Lode value, is `GBLD0415`; the diagnostic does not carry the failure text of the function, which
may hold a secret. A program that registers a function
gives every document it evaluates that access, except [schema documents](07-schema-and-constraints.md#1-schema-documents)
and [HTTP request bodies](10-http-and-aspnetcore.md#2-requests).

Each call costs 100 steps plus its argument and result sizes. The evaluator passes the function a cancellation token that
is cancelled when `HostTimeout` is spent, and reports `GBLD0029`. It cannot stop a function that ignores the token.

## 10. Imports

`import "reference" as name` reads another document and binds its evaluated value to `name`. The entry is left out of the
result.

```lode
%profile full

import "./defaults.lode" as defaults
service { ...defaults; name: "orders" }
```

- Only an `ILodeImportResolver` that the program registers loads an import, in every document, under the rules of
  [resolving](05-profiles-and-safety.md#4-resolving-schemas-and-imports). Without one, or when it cannot load the
  reference, the error is `GBLD0410`; a reference outside its allow-list is `GBLD0413`.
- The resolver is told the most bytes that the document may have, and SHOULD read no more than one byte above it.
- An [HTTP request body](10-http-and-aspnetcore.md#2-requests) is read without a resolver.
- A relative reference is read against the folder or address of the importing document.
- The imported document is read and evaluated with the same profile, host functions and limits, so what the program
  registers is open to imported content too.
- In a [schema document](07-schema-and-constraints.md#1-schema-documents) an import also brings the types of the imported
  document into scope.
- It sees no name of the importing document, and only its data is visible to the importer, except
  in a schema document.
- A document that imports itself, directly or through others, is `GBLD0411`.
- A diagnostic inside an imported document names it in `Source`.

## 11. Termination and limits

Every evaluation terminates, provided that each registered host function returns:

- there are no user functions and no recursion;
- a comprehension walks a list that is already finite;
- a reference cycle is an error when evaluation follows it, so no chain of references goes on for ever;
- imports cannot form a cycle, and their number and depth are limited.

Ending is not the same as being cheap, so the [limits](05-profiles-and-safety.md#2-limits) bound the cost:

| Bounds | Limits |
|---|---|
| work | `MaxExpressionSteps`, `HostTimeout` |
| nesting and recursion | `MaxDepth`, `MaxEvaluationDepth`, `MaxExpressionOperators` |
| output | `MaxNodes`, `MaxStringBytes`, `MaxKeyBytes`, `MaxNumberChars`, `MaxComputedBytes` |
| patterns | `MaxPatternBytes`, `MaxPatternSize`, `MaxPatterns` |
| imports | `MaxImports`, `MaxImportDepth`, `MaxTotalBytes`, `ResolveTimeout` |

The budgets cover the whole evaluation, imports included.

## 12. `where` clauses

A `where ( … )` clause belongs to a [type declaration](03-grammar.md#8-the-full-profile) and is a rule over the values of that type.

- It runs during validation, after evaluation and after defaults are filled, on each value of the type whose fields passed
  their own checks.
- On a map, it sees the fields of that value by name. On any other value, a scalar, list or tagged value of a union
  included, the value is named `value`. The validated document is `$`.
- An optional field that is absent reads as `null` by its bare name. A path to the same key, such as `$.field`, follows
  [the rule for steps](#22-steps) and is `GBLD0408`.
- It sees no `let` name and no import, and calls only standard functions.
- Its value MUST be a Boolean (`GBLD0403`). `false` is `GBLD0507`.
- Its work is charged to `MaxValidationSteps`, and its nesting to `MaxEvaluationDepth`.
