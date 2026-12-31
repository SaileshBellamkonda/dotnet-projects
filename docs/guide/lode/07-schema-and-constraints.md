# Lode: schema and constraints

A schema says what a document has to look like. It is written in Lode itself, with `type` declarations. A validator checks
a value against a type, fills in defaults and reports every violation. The syntax is in
[the grammar](03-grammar.md#8-the-full-profile), the limits are in [profiles and safety](05-profiles-and-safety.md#2-limits)
and the codes are in [the diagnostics](08-diagnostics.md#7-schema-and-validation). The words MUST, MUST NOT, SHOULD and
MAY in capitals have the meanings of BCP 14. Examples are non-normative. Everything in this chapter is part of version
1.0.

## 1. Schema documents

A schema document declares types. It is read under the full profile. Its evaluator is given no host functions, whatever
the program registers, so a `host.` call in a schema is `GBLD0405`. Only its `type`, `let` and `import` entries matter to
validation. A type declaration constrains nothing by itself: a validator checks one value
against one type that the program or a [`%schema` reference](#8-schema-references) names.

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
}

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  listen: Listen
  tags: list<string & =~"^[a-z-]+$">
}
where (env != "prod" || replicas >= 2)
```

A document that satisfies `Config`:

```lode
name: "orders-api"
env: "prod"
replicas: 3
listen { port: 8080 }
tags: ["eu"]
```

A type name is looked up like [a value name](06-expressions.md#21-lookup): in the map that holds the declaration, then in
the enclosing maps. In a schema document an `import` entry does more than bind its alias: the `type` declarations at the
root of the imported document also become visible, under their own names, in the map that holds the entry. What that
document imports is not passed on. A type name that is declared twice in one map is `GBLD0414`, and so is a declaration
that uses a built-in name, such as `type int:`, because a built-in name counts as declared. A name that is not found is
`GBLD0510`.

## 2. Built-in types

| Name | Matches |
|---|---|
| `any` | every value |
| `bool` | Boolean |
| `int` | Integer |
| `number` | Integer or Number |
| `float` | Float: only `@f64` values, infinity and not-a-number |
| `string` | String |
| `bytes` | Bytes |
| `datetime`, `date`, `time`, `duration` | Timestamp, Date, Time, Duration |
| `uuid`, `ip`, `uri` | Uuid, IpAddress, Uri |

A validator converts nothing: the string `"30s"` is not a `duration`, and `1.0` is not an `int`. A value of another kind
is `GBLD0501`.

## 3. Constraints

A constraint is a type term. `&` requires all of its terms, and each failing term is reported.

| Term | Holds when | Code |
|---|---|---|
| `"prod"`, `8080`, `null` | the value equals the literal | `GBLD0508` |
| `a..b` | the value lies between `a` and `b`, both included | `GBLD0502` |
| `>= x`, `> x`, `<= x`, `< x` | the comparison holds | `GBLD0502` |
| `!= x` | the value does not equal `x` | `GBLD0520` |
| `len(…)` | the size is in the range or meets the bound | `GBLD0504` |
| `=~ "p"` | the pattern `p` matches somewhere in the string | `GBLD0503` |

- Literal terms and `!=` use [data equality](04-data-model.md#6-equality), so `!= 0` allows `0.0`.
- `a..b` and the order comparisons compare as [the order operators](06-expressions.md#6-operators) do, on numbers, strings
  by code point, durations, timestamps, dates and times. A value of another kind is `GBLD0501`.
- A range whose lower bound is above its upper bound is `GBLD0517`. Bounds of different or unordered kinds are
  `GBLD0518`.
- The size is what the `len` function counts. `len(5)` requires exactly that size. A kind without a size is `GBLD0501`.
- A pattern follows [the pattern rules](05-profiles-and-safety.md#23-work). A value that is not a String is `GBLD0501`.

## 4. Records, lists and maps

A record type `{ … }` matches a map. Its fields are separated like entries.

- A field is required unless it has `?` or a default. A required field that is absent is `GBLD0505`.
- A record is closed: a key that the type does not declare is `GBLD0506`. Use `map<string, T>` for open keys.
- `list<T>` matches a list whose elements all match `T`.
- `map<K, V>` matches a map whose keys match `K` and values match `V`. Keys are Strings, so a `K` that no String can
  satisfy is `GBLD0518`.

## 5. Defaults

`field: T = value` gives the value of an absent field. A key that is present with `null` is not absent.

- A default is a value of the schema document. It is evaluated once, when the schema is loaded, and it MUST satisfy the
  type of its field.
- Validation returns a new value with the defaults filled in; the input is not changed. Filled fields follow the written
  ones, in the order of their declaration.
- A default that is a record is completed with the defaults of its own type. When completing a default would fill the same
  field of the same record type again, as in `type Tree: { child: Tree = {} }`, loading reports `GBLD0519`.
- Filled values count towards `MaxNodes` and `MaxDepth`.

## 6. Unions and tags

`A | B` matches when one of its alternatives matches. `&` binds tighter than `|`.

- A union of literals is an enumeration, such as `"dev" | "staging" | "prod"`.
- `@Name(T)` matches a tagged value with that tag whose payload matches `T`. `@Name` matches the tag without a payload.
  A tag type only constrains values and does not [register a program type](12-tags-and-polymorphism.md#7-security). A
  standard tag name in a tag type is `GBLD0518`, because standard tags never give a tagged value.
- When the value is tagged and an alternative has its tag, that alternative alone is checked, and its violations are
  reported. A tagged value that no alternative of a tagged union names is `GBLD0509`.
- Otherwise the alternatives are tried from left to right and the first that matches is used, with its defaults. When none
  matches, the error is one `GBLD0508`; the violations inside the alternatives are not reported. The defaults that a failed
  alternative filled are discarded with it.

```lode
type Handler: {
  path: string & =~"^/"
  handler: string & len(1..64)
}
type Route: @Get(Handler) | @Post(Handler)
type Routes: list<Route> & len(>= 1)
```

A type MAY refer to itself only through a record field, a list element, a map value or a tag payload. Another cycle of
type names is `GBLD0516`.

## 7. `where` rules

`where ( … )` after a type declaration is a rule over the values of that type. A declaration MAY have several, and each
that fails is reported as `GBLD0507`. [The expressions chapter](06-expressions.md#12-where-clauses) says what a clause
sees: the fields of a map by name, any other value as `value`, the validated document as `$`, and no `let`, import or host
function.

The names of a clause are the fields of the value it checks, not keys of the schema document, so an unknown name in a
`where` clause is `GBLD0401` when the clause runs.

```lode
type Port: int
where (value % 2 == 0)

type Scale: {
  replicas: int
  env: string
}
where (env != "prod" || replicas >= 2)
where (replicas <= 50)
```

## 8. Schema references

`%schema "reference"` names the schema a document is meant to satisfy. The reference is a URL or a local file path,
with an optional `#TypeName` fragment that selects the type at the root of the schema, and an optional pin of the
content. Without a fragment the program names the type; when neither does, the error is `GBLD0510`.

```lode
%schema "./orders.schema.lode#Config"
name: "orders-api"
```

```lode
%schema "https://schemas.example.com/orders.schema.lode#Config" sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08
name: "orders-api"
```

A reader only records the directive. Loading is done by an `ILodeSchemaResolver` that the program registers; none is
registered by default. A validator MUST NOT load a reference that a request body names: it reports the warning
`GBLD0515` and uses the schema that the program chose.

The resolver follows [the resolving rules](05-profiles-and-safety.md#4-resolving-schemas-and-imports). The cases in which
nothing is loaded are these.

| Case | Code |
|---|---|
| no resolver is registered, or the reference cannot be read | `GBLD0511` |
| a relative reference in a document without a location | `GBLD0511` |
| an `https` response that is not served with a Lode media type | `GBLD0511` |
| the reference is not on the allow-list, or the allow-list is empty | `GBLD0512` |
| a path outside the allowed roots, also through `..` or a symbolic link | `GBLD0512` |
| an address that is not `https`, except a loopback address that the program turned on | `GBLD0512` |
| a loopback, private or link-local address that the list does not name | `GBLD0512` |
| a host name whose connected address is loopback, private or link-local and not listed | `GBLD0512` |
| a redirect to another host | `GBLD0512` |
| the content does not match the `sha256` pin | `GBLD0513` |
| the content is larger than `MaxSchemaBytes` | `GBLD0514` |
| resolving takes longer than `ResolveTimeout` | `GBLD0025` |

Each entry of the `AllowedHosts` list of an address resolver is a host name or an IP address alone, without a port, a
path or user information.

A schema document that the program loads itself MAY import others. As in any document, an `ILodeImportResolver` loads an
import, not the `ILodeSchemaResolver`, which loads only the schema that `%schema` names. An imported schema follows the
same rules, obeys `MaxSchemaBytes`, counts towards `MaxImports`, `MaxImportDepth` and `MaxTotalBytes`, and reports
`GBLD0410`, `GBLD0413` or `GBLD0411`.

A schema fetched through `%schema` cannot import. An `import` in it is `GBLD0410`, or `GBLD0017` first when `MaxImports`
is used up, so that a fetched schema cannot drive the program's import resolver. The diagnostics that come from a fetched
schema keep their code and position, name the reference as their source, and carry no excerpt, path or text of that
schema, because the sender of the document chose what was fetched.

A `%schema` directive in a schema document is ignored. A resolver MAY cache what it loads; the pin is checked on cached
content too.

## 9. Loading and validation

A schema is loaded before anything is checked. Loading reports unknown type names, duplicate names, type cycles, empty
ranges, invalid type terms and patterns, and defaults that do not satisfy their field. A schema with an error validates
nothing. The names inside a `where` clause are not checked when the schema loads: an unknown one is reported when the
clause runs.

Validation then returns:

- the value with its defaults, when there is no error;
- the list of diagnostics, with **every** violation and not only the first, up to `MaxDiagnostics`.

Each diagnostic points at the value in the validated document, carries its data `Path`, and its message names the
constraint that failed. A missing field points at the map that lacks it. A `where` clause does not run on a value whose
fields failed. For the following document and the type `Config` of section 1:

```lode
name: "orders-api"
replicas: 100
listen { port: 70000 }
tags: ["eu"]
```

a validator reports both of these:

```text
orders.lode:2:11    GBLD0502  replicas: 100 is outside 1..50
orders.lode:3:16    GBLD0502  listen.port: 70000 is outside 1..65535
```

`GBLD0518` is an invalid type term: a standard tag as a tag type, bounds that cannot be ordered or a map key type that no
string satisfies.

## 10. Limits

| Bounds | Limits |
|---|---|
| work | `MaxValidationSteps` |
| recursion | `MaxDepth`, `MaxEvaluationDepth` |
| filled and computed values | `MaxNodes`, `MaxStringBytes`, `MaxNumberChars`, `MaxComputedBytes` |
| evaluating defaults | `MaxExpressionSteps`, `MaxExpressionOperators`, `MaxComputedBytes` |
| patterns | `MaxPatternBytes`, `MaxPatternSize`, `MaxPatterns` |
| schema loading | `MaxSchemaBytes`, `MaxTotalBytes`, `MaxImports`, `MaxImportDepth`, `ResolveTimeout` |
| report | `MaxDiagnostics` |

All patterns of a schema are compiled when it is loaded, so `MaxPatterns` counts them all. A validator MUST NOT copy the
value to try a union alternative, and MUST NOT keep the diagnostics of an alternative that it discards. Trying
alternatives is charged to `MaxValidationSteps` like any other check, which also bounds a union of recursive types.
