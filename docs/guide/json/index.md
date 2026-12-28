# JSON: JMESPath queries and JSON Logic rules

`GoldBull.Json` (`src/foundation/Json/`) holds two engines written on System.Text.Json: a [JMESPath](https://jmespath.org/)
engine that queries and reshapes a JSON document, and a [JSON Logic](https://jsonlogic.com/) engine that evaluates a rule
written as JSON against data. Both are immutable and thread-safe, take custom functions or operators through dependency
injection or a constructor, enforce limits on hostile input, and are compatible with native AOT. The package references
only `Microsoft.Extensions.DependencyInjection.Abstractions`.

The package also has `JsonPointer`, an [RFC 6901](https://www.rfc-editor.org/rfc/rfc6901) path to one value in a document
(section 5), and `JsonPatch` and `JsonMergePatch`, which change a document as RFC 6902 and RFC 7396 describe (section 6).
Beyond the specifications, the JMESPath engine adds functions (section 1.3), keeps parsed expressions (section 1.8) and
analyzes an expression without running it (section 1.9), and the JSON Logic engine has opt-in extension operators
(section 2.6).

```bash
dotnet add package GoldBull.Json
```

| Namespace | Holds |
|---|---|
| `GoldBull.Json` | `JsonEvaluate`, the one-call JMESPath extension on `string` |
| `GoldBull.Json.JmesPath` | `IJmesPathEngine`, `JmesPathEngine`, `JmesPathExpression`, `IJmesPathFunction`, `JmesPathArguments`, `JmesPathOptions`, `JmesPathException`, `JmesPathErrorType`, `JmesPathAnalysis`, `AddJmesPath`, `AddJmesPathFunction` |
| `GoldBull.Json.Logic` | `JsonLogic`, `IJsonLogicEngine`, `JsonLogicEngine`, `JsonLogicRule`, `JsonLogicVariable`, `IJsonLogicOperator`, `JsonLogicArguments`, `JsonLogicEngineOptions`, `JsonLogicException`, `JsonLogicTextTransforms`, `TextLineMatchMode`, `AddJsonLogic`, `AddJsonLogicOperator` |
| `GoldBull.Json.Pointer` | `JsonPointer`, `JsonPointerException` |
| `GoldBull.Json.Patch` | `JsonPatch`, `JsonPatchOperation`, `JsonPatchOperationKind`, `JsonPatchOptions`, `JsonPatchException`, `JsonMergePatch` |

The registration examples below use `ServiceCollection` and `GetRequiredService`, which are in `Microsoft.Extensions.DependencyInjection`.

## 1. JMESPath

### 1.1 Querying

```csharp
using GoldBull.Json;
using GoldBull.Json.JmesPath;

string json = """{ "users": [ { "name": "ann", "active": true }, { "name": "bob", "active": false } ] }""";

// One call: JSON text in, JSON text out
string names = json.JsonEvaluate("users[?active].name");               // ["ann"]

// A parsed expression is immutable and can be evaluated many times, on text, a JsonNode or a JsonElement
JmesPathExpression expression = JmesPathExpression.Parse("users[?active].name");
JsonNode? result = expression.Evaluate(JsonNode.Parse(json));
string text = expression.EvaluateJson(json);
```

To read a result as a `string`, `bool` or number, see [1.10](#110-reading-a-result-as-a-value).

`JsonEvaluate` and `JmesPathExpression.Parse` use `JmesPathEngine.Default`: the built-in functions and the default limits.
An invalid document throws `JsonException`. An expression that cannot be parsed or evaluated throws `JmesPathException`,
whose `ErrorType` says why (`Syntax`, `InvalidType`, `InvalidArity`, `UnknownFunction`, `InvalidValue`, `UndefinedVariable`,
`NotANumber`, `LimitExceeded`) and whose `Position` is the offset of a syntax error, which includes a surrogate without its pair in
the expression. `IJmesPathEngine.TryParse` returns the
exception instead of throwing it.

### 1.2 What it follows

The engine follows the jmespath.org specification wherever the specification states a behaviour: the grammar, the type
rules of every function, `null` and projection semantics, and the error cases. Where the specification is silent (for
example how `group_by` treats an item that is not an object), the behaviour is the one of the established .NET JMESPath library, and the
engine's case files pin it. On top of the specification it accepts the community extensions:

- **Arithmetic**: `+`, `-`, `*`, `/`, `%` and the integer division `//` on numbers, with the usual precedence.
- **The root reference** `$`: the whole document, also inside a projection or filter (`list[?id == $.k].g`).
- **`let` expressions**: `let $x = k, $y = a.b in [$x, $y]`; a binding does not see the other bindings of the same `let`, so
  nest a second `let` to build on an earlier one.
- **Strings** can be sliced like arrays, and `<`, `<=`, `>`, `>=` also order two strings, by code point.
- **25 more functions**, listed below.

### 1.3 Functions

| Group | Functions |
|---|---|
| Specification: numbers | `abs`, `avg`, `ceil`, `floor`, `max`, `min`, `sum`, `to_number` |
| Specification: text and values | `contains`, `ends_with`, `starts_with`, `join`, `length`, `reverse`, `to_string`, `to_array`, `type`, `not_null` |
| Specification: objects and arrays | `keys`, `values`, `merge`, `map`, `sort`, `sort_by`, `max_by`, `min_by` |
| Extensions: text | `lower`, `upper`, `trim`, `trim_left`, `trim_right`, `pad_left`, `pad_right`, `replace`, `split`, `find_first`, `find_last`, `index_of` |
| Extensions: objects and arrays | `items`, `from_items`, `group_by`, `zip`, `unique`, `chunk`, `range`, `pick`, `omit`, `flatten_deep` |
| Extensions: numbers | `round`, `pow`, `sqrt` |

`round`, `pow`, `sqrt`, `index_of`, `unique`, `chunk`, `range`, `pick`, `omit` and `flatten_deep` are extensions of this
engine that the specification does not define. Their names are taken: an engine can no longer be built with a custom
function of one of these names. A `format` function is not provided.

- `round(number)` and `round(number, places)` round the number as it is written, so ``round(`1.005`, `2`)`` is `1.01`. A tie
  goes away from zero and negative places round to tens, hundreds and so on. The number must be within the range of
  `decimal`, and `places` a whole number from -28 to 28; anything else is `InvalidValue`.
- `pow(base, exponent)` and `sqrt(number)` compute in `double`, as arithmetic does. A result that is not a finite number,
  such as ``sqrt(`-1`)``, is `NotANumber`.
- `index_of(subject, search)` gives the position, counted from 0, of the first occurrence of a string in a string (in code
  points) or of an item equal to `search` in an array, and `null` when there is none. An empty string is found at 0.
- `unique(array)` keeps the first of the items that are equal, as `==` compares them, in their order.
- `chunk(array, size)` splits an array into arrays of `size` items; the last one can be shorter. `size` is a whole number
  of at least 1.
- `range(start, stop)` and `range(start, stop, step)` list whole numbers from `start` up to, not including, `stop`. A
  negative `step` counts down. The arguments must be whole numbers within a 64-bit integer and `step` not 0.
- `pick(object, keys)` keeps the members named in `keys` and `omit(object, keys)` the others, in the order of the object.
  A name that the object does not have is ignored.
- `flatten_deep(array)` flattens arrays inside arrays at every level; objects are left as they are.

### 1.4 Numbers

A number keeps its JSON text, and two numbers are compared by their exact value: `` `1` == `1.0` ``, `` `1e2` == `100` ``
and `` `-0` == `0` `` are all true, and no integer loses digits however large it is. Arithmetic, `sum` and `avg` compute in
`double`; a result that is not a finite number is a `NotANumber` error. A computed number that is whole and within 2^53 is
written without a decimal point, any other in the shortest form that reads back as the same value. The result text is
written with relaxed escaping, so `+`, `<`, `>`, `&`, `'` and non-ASCII characters appear as they are.

### 1.5 Limits

A hostile expression or document cannot exhaust the process: every limit fails with a `JmesPathException` of type
`LimitExceeded`, with one exception. A document given as JSON text that is nested deeper than `MaxDocumentDepth` is refused
while it is read, with a `JsonException`; a document given as a `JsonNode` or `JsonElement` fails with `LimitExceeded`. Set
the limits with `JmesPathOptions`; a value below one is rejected when the engine is built.

With `MaxDocumentDepth` raised above 1,000, a `JsonNode` is read without recursion. A parsed one that repeats a member name
in an object is then refused as `InvalidValue`, and one nested many thousands of levels deep is slow to read, because the
time grows with the square of the depth. Give such a document as JSON text instead.

| Option | Default | Limits |
|---|---|---|
| `MaxExpressionLength` | 8,192 | characters of the expression |
| `MaxDepth` | 64 | nesting of the expression, when parsed and when run |
| `MaxDocumentDepth` | 64 | nesting of the document |
| `MaxWork` | 1,000,000 | work of one evaluation: each node run, item read and value written counts one unit, a lookup by index or name in a document also counts the items or properties it passes (one unit for eight), and a shared structure is counted as often as it is used |
| `MaxCachedExpressions` | 256 | parsed expressions the engine keeps (section 1.8); at this limit the least recently used one is dropped and nothing fails |

`MaxWork` applies to one evaluation. When input decides how many expressions run against one document, as the
placeholders of a template do, evaluate them through a `JmesPathEvaluationSession` so that they share the limit:

```csharp
JmesPathEvaluationSession session = new(document.RootElement);   // document is a JsonDocument
foreach (JmesPathExpression expression in expressions)
{
    JsonNode? value = session.Evaluate(expression);
}
```

### 1.6 Your own functions

Implement `IJmesPathFunction` and register it. A function has a unique name that is not a built-in one (a built-in cannot be
replaced), a minimum and maximum argument count, and an `Evaluate` over `JmesPathArguments`. Value arguments are read by
index as fresh `JsonNode` values; an expression argument (`&expression`) is run with `Apply`.

```csharp
internal sealed class ShoutFunction : IJmesPathFunction
{
    public string Name => "shout";
    public int MinArguments => 1;
    public int MaxArguments => 1;

    public JsonNode? Evaluate(JmesPathArguments arguments)
        => JsonValue.Create(arguments[0]?.GetValue<string>()?.ToUpperInvariant());
}

using Microsoft.Extensions.DependencyInjection;

services.AddJmesPathFunction<ShoutFunction>();       // constructed by the container
services.AddJmesPathFunction(new ShoutFunction());   // or an instance
```

```csharp
IJmesPathEngine engine = provider.GetRequiredService<IJmesPathEngine>();
string shouted = engine.Parse("shout(name)").EvaluateJson("""{"name":"ada"}""");   // "ADA"
```

A function is a singleton: keep it thread-safe, synchronous and free of I/O. An exception it throws, other than a
`JmesPathException` or a cancellation, reaches the caller as a `JmesPathException` of type `InvalidValue` with the cause
attached. The limits apply to custom functions as to any other part of the expression.

### 1.7 Where it differs from jmespath.org

| Point | Behaviour |
|---|---|
| Numbers | Compared exactly by value, as text; `` `1` == `1.0` `` is true |
| Quoted identifier | `""` (no character) is a syntax error, as the grammar requires |
| Community extensions | Arithmetic, `$`, `let`, string slices, string ordering and 25 functions (section 1.3) |
| Limits | Expression length, depth, document depth and work (section 1.5); the specification has none |
| Errors | One `JmesPathException` with a typed `ErrorType` for every failure |

### 1.8 Parsed-expression cache

`Parse` and `TryParse` keep what they have parsed. Asking an engine for the same text again returns the same
`JmesPathExpression` without parsing it, so a host does not need a cache of its own. The HTTP workflow steps and the Durable
Task HTTP activities, which parse the `PathExpression` of every request, benefit without any change.

- Every engine has its own cache, so engines with different custom functions never share an expression. The cache lives as
  long as the engine: a host that builds a new engine for each request gets nothing from it.
- The key is the text as written. `a.b` and `a . b` are two entries.
- The cache holds `MaxCachedExpressions` expressions, 256 by default. When it is full, the one that was asked for longest ago
  is dropped.
- A text that fails to parse is not kept.
- The limit counts entries, not memory. With the default limits the cache can hold 256 texts of 8,192 characters each, plus
  their syntax trees. Lower either limit when expressions come from a source you do not trust and memory is tight.

### 1.9 Checking and analyzing an expression

`TryParse` is the validation of an expression: a syntax error, an unknown function, a wrong number of arguments and a broken
limit are all found when the text is parsed, and nothing has to be evaluated. A workflow designer, for example, can check an
expression when a definition is saved:

```csharp
using GoldBull.Json.JmesPath;

string Check(IJmesPathEngine engine, string pathExpression)
{
    if (!engine.TryParse(pathExpression, out JmesPathExpression? expression, out JmesPathException? error))
    {
        return $"Rejected ({error.ErrorType}): {error.Message}";
    }

    return $"Accepted, uses: {string.Join(", ", expression.Analysis.Functions)}";
}
```

`Analysis` describes a parsed expression without running it. It is computed when first read and then kept.

| Member | Holds |
|---|---|
| `Functions` | the functions the expression calls, built-in and custom, each once, in ordinal order |
| `IsConstant` | whether no part of the expression reads the document |
| `NodeCount` | the number of nodes of the parsed expression: its size, not the work of evaluating it |

`IsConstant` is about reading, not about the result, so it is conservative: `false` does not mean that the result has to
vary. `` `[1,2]`[0] `` and `length('abc')` are constant. ``a | `1` `` and
``let $x = a in `1` `` are not, although their result is always `1`, because a part of them reads `a`. A call of a custom
function is never constant, whatever its arguments, because what the function reads is not known. A constant expression gives
the same result for every document, and that result can be an error. Evaluation can still fail on a document that the
limits or the JSON model refuse, such as one nested too deeply.

### 1.10 Reading a result as a value

`JmesPathExpression` and `JsonLogicRule` can return a result as a .NET value, so that no `JsonNode` has to be unpacked.
The methods are `TryEvaluateString`, `TryEvaluateBoolean`, `TryEvaluateInt32`, `TryEvaluateInt64`, `TryEvaluateDouble` and
`TryEvaluateDecimal`.

```csharp
using GoldBull.Json.JmesPath;
using GoldBull.Json.Logic;

JsonNode document = JsonNode.Parse("""{ "name": "ann", "age": 30 }""")!;

bool found = JmesPathExpression.Parse("name").TryEvaluateString(document, out string? name);    // true, "ann"
bool number = JmesPathExpression.Parse("name").TryEvaluateInt32(document, out int value);       // false, 0

JsonLogicRule adult = JsonLogic.Parse(JsonNode.Parse("""{ ">": [ { "var": "age" }, 18 ] }"""));
bool read = adult.TryEvaluateBoolean(document, out bool isAdult);                               // true, true
```

A method returns `false` when the result is not of its type, `null` included. Nothing is converted: `"1"` is not a number,
`1` is not a boolean and a number is not a string. An expression or rule that cannot be evaluated still throws.

| Method | Returns `true` for |
|---|---|
| `TryEvaluateInt32`, `TryEvaluateInt64` | a number without a fraction, within the range of the type; `1.0` and `1e2` are such numbers |
| `TryEvaluateDecimal` | a number that `decimal` holds without rounding away a digit |
| `TryEvaluateDouble` | any finite number; the result is the nearest `double`, so digits can be lost, and a number too small for `double` is zero |

A value that a custom function or operator, or data built in code, puts in a node is read as the JSON it writes: a
`DateTime` or a `char` is a string. `NaN` and the infinities are not JSON values and are never read.

## 2. JSON Logic

### 2.1 Applying a rule

```csharp
using GoldBull.Json.Logic;

JsonNode? rule = JsonNode.Parse("""{ "and": [ { ">": [ { "var": "age" }, 18 ] }, { "==": [ { "var": "country" }, "NL" ] } ] }""");
JsonNode? data = JsonNode.Parse("""{ "age": 30, "country": "NL" }""");

JsonNode? value = JsonLogic.Apply(rule, data);     // true

// Parse once, evaluate many times
JsonLogicRule parsed = JsonLogic.Parse(rule);
bool match = parsed.IsMatch(data);                 // the truthiness of the result
JsonNode? again = parsed.Evaluate(data);
```

To read a result as a `string`, `bool` or number, see [1.10](#110-reading-a-result-as-a-value).

`JsonLogic` uses `JsonLogicEngine.Default`: the built-in operators and the default limits. A rule that cannot be parsed or
evaluated throws `JsonLogicException`, whose `Operator` and `Path` say where; `JsonLogicEngine.TryParse` returns it instead.
A parsed `JsonLogicRule` reports what it uses, without evaluating anything: `Operators` (the operator names),
`Variables` (each `var` path and whether it reads the current element of `map`, `filter` or `reduce`) and
`ReadsDataDynamically` (whether some operator reads data in a way the rule cannot list in advance).

### 2.2 What it follows

The engine behaves as the jsonlogic.com reference wherever that defines a behaviour, including the places where other
packages differ:

- Only an object with exactly one key is an operation; any other object is plain data and nothing inside it is evaluated.
- Falsy values are `false`, `0`, NaN, `""`, `null` and the empty array; `"0"`, `"false"`, `{}` and a non-empty array are truthy.
- `==` and `!=` are JavaScript loose equality (a boolean counts as 0 or 1, text beside a number is read as a number,
  `null` equals only `null`); `===` and `!==` convert nothing.
- `max` and `min` evaluate every item, an unknown operator is an error, and a name that is missing inside `map`, `filter`,
  `reduce`, `all`, `some` or `none` does not fall back to the data outside.
- `and`, `or` and `if` evaluate lazily; `and` and `or` return the deciding value itself.
- `<` and `<=` accept a third argument (`between`); `var` reads dotted paths, array indexes and `length`.

The repository adds operators of its own and aliases: the text operators `~=` (alias `regex`), `toUpperCase`,
`includeLines`, `excludeLines`, `extract`, `extractAll` and `replace`, described with their arguments in the
[ITSM ticket dedup guide](../itsm-ticket-dedup/06-comparison-rule-and-descriptions.md#73-operator-reference), and the alias names `eq`, `ne`, `gt`, `ge`, `lt`,
`le`, `greaterThan`, `greaterThanOrEqual`, `lessThan`, `lessThanOrEqual`, `add`, `subtract`, `multiply`, `divide`, `mod`,
`not`, `&&`, `||` and `?:`. An alias behaves exactly as the operator it names.

### 2.3 Limits

A rule or an evaluation that exceeds a limit fails with a `JsonLogicException`. Set the limits with `JsonLogicEngineOptions`.

| Option | Default | Limits |
|---|---|---|
| `MaxDepth` | 64 | nesting of the rule |
| `MaxNodes` | 10,000 | nodes of the rule |
| `MaxWork` | 1,000,000 | work of one evaluation |
| `EnableExtensions` | `false` | not a limit: adds the [extension operators](#26-extension-operators) |
| `Log` | none | the delegate the `log` operator writes to; `log` returns its first argument unchanged either way |

The text operators also refuse a text longer than 1,000,000 characters, and every regular expression has a one-second match
timeout. `includeLines`, `excludeLines`, `extract`, `extractAll` and `replace` build non-backtracking expressions, so a pattern
cannot cause catastrophic backtracking, but it cannot use look-ahead or look-behind, back-references or atomic groups
([Regular-expression limits](../itsm-ticket-dedup/06-comparison-rule-and-descriptions.md#76-regular-expression-limits)); `~=` keeps the backtracking engine.

### 2.4 Your own operators

Implement `IJsonLogicOperator` and register it. Only `Name` and `Evaluate` are required; `Aliases`, `MinArguments`,
`MaxArguments` and `ReadsData` have defaults. The argument counts are checked when the rule is parsed. Arguments are lazy:
each is evaluated when `arguments[index]` is read, so an operator can skip one, and it should read each argument once.

```csharp
internal sealed class ShoutOperator : IJsonLogicOperator
{
    public string Name => "shout";
    public int MinArguments => 1;
    public int MaxArguments => 1;

    public JsonNode? Evaluate(JsonLogicArguments arguments)
        => JsonValue.Create(arguments[0]?.GetValue<string>()?.ToUpperInvariant());
}

using Microsoft.Extensions.DependencyInjection;

services.AddJsonLogicOperator<ShoutOperator>();       // constructed by the container
services.AddJsonLogicOperator(new ShoutOperator());   // or an instance
```

An operator that must see the current data returns `true` from `ReadsData`; it may then use `arguments.Data` and
`arguments.Evaluate(index, otherData)`. Rules that use it report `ReadsDataDynamically`, because the fields it reads are not
visible in the rule. The name and aliases of an operator must differ from every built-in one and from each other.

An operator is a singleton: keep it thread-safe, synchronous and free of I/O. An exception it throws other than a
`JsonLogicException` or a cancellation reaches the caller as a `JsonLogicException` with that exception as its cause.

### 2.5 Where it differs from jsonlogic.com

| Point | Behaviour |
|---|---|
| Numbers | Arithmetic is `decimal`, not a floating-point `double`, so `0.1 + 0.2` is `0.3`; a computed result is written with its own digits (`1/3` has 28), where JavaScript would shorten it |
| Number range | A number in a rule, or one read from text or data, outside the range of `decimal` fails (`JsonLogicException`); so does an overflow while computing |
| NaN and infinity | They exist inside an evaluation as in JavaScript (NaN compares false and is falsy); a NaN or infinite final result, also inside a returned array, is `null` |
| Content equality | Two arrays or two objects are equal by content in `==`, `===` and `in`, where JavaScript compares identity |
| Extra operators | The text operators and aliases of section 2.2, and on request the operators of section 2.6 |
| Limits | Depth, nodes and work (section 2.3); the reference has none |
| Errors | Unknown operator, invalid regular expression and wrong argument count of an operator that checks it are `JsonLogicException`s |

Two behaviours of the reference are worth knowing because they surprise: `in` with an empty text as the needle finds it in
any text (`{"in":["", "abc"]}` is `true`), and hexadecimal, octal and binary text and `"Infinity"` convert as numbers
in `-`, `/`, `%`, `max`, `min`, the orderings and `==` (`{"-":["0x10", 0]}` is `16`), while `+` and `*` read only the leading
decimal number of a text (`{"+":["0x10", 0]}` is `0`). A rule that compares fields which can be empty should test the field
first, for example with `{"!!":[{"var":"field"}]}`.

### 2.6 Extension operators

The default engine is the jsonlogic.com one described above. `JsonLogicEngineOptions.EnableExtensions` adds operators that
jsonlogic.com does not define. Without the switch their names are unknown operators.

```csharp
JsonLogicEngine engine = new(options: new JsonLogicEngineOptions { EnableExtensions = true });
JsonNode? data = JsonNode.Parse("""{ "user": { "tags": [ "a", "b" ] } }""");

JsonNode? tag = engine.Parse("""{ "val": [ "user", "tags", 1 ] }""").Evaluate(data);             // "b"
JsonNode? safe = engine.Parse("""{ "try": [ { "throw": "none" }, { "val": "type" } ] }""").Evaluate(); // "none"
```

| Operator | Arguments | Result |
|---|---|---|
| `val` | the segments of a path, each one argument | the value at the path, the whole data for `{"val":[]}`, `null` when the path is not there |
| `exists` | as `val` | `true` when the path is there, also when its value is `null` |
| `try` | one or more rules | the first that does not fail; the rules after it are not evaluated |
| `throw` | a text or an object | fails the evaluation with that value |
| `length` | a text, an array or an object | the UTF-16 code units of a text, the items of an array or the keys of an object |
| `sort` | an array, then optionally a direction and a key rule | a new array in order |
| `slice` | an array or a text, a start, then optionally an end and a step | the part from the start up to, and without, the end |
| `abs` | a value | the number without its sign |
| `round` | a value, then optionally the digits after the point, 0 to 28 (default 0) | the nearest number |
| `ceil` | a value | the smallest whole number that is not below it |
| `floor` | a value | the largest whole number that is not above it |

A segment of `val` and `exists` is not split on dots, so `{"val":"a.b"}` reads the key `a.b`, and `{"val":["a","b"]}`
reads `b` inside `a`. A number is a position in an array or a key of an object. As with `var`, `length` reads the length of an
array or a text, and inside `map`, `filter` and `reduce` the path starts at the current item. A first segment that is an array
is refused: other engines write paths that leave the current data that way (`{"val":[[1],"a"]}`), and the form is
reserved. A segment that is `null`, a boolean or an object finds nothing: `val` gives `null` and `exists` gives `false`,
while `var` with a `null` path reads the whole data.

`sort`, `slice` and the number operators:

- `sort` descends only when the direction is `false`. The key rule runs with each item as its data, as the rule of `map`
  does. The order of the kinds is `null`, `false`, `true`, numbers, texts (by code unit), arrays, objects. Arrays compare
  equal to each other, and so do objects. Items with equal keys keep their order in both directions. Anything but an array,
  also `null`, is refused.
- A sort costs about n log n work units, plus the length of the texts it orders by, so the default `MaxWork` allows about
  50,000 numbers. Raise it for larger arrays.
- In `slice` a negative start or end counts from the end, and a negative step walks backward; a step of `0` is refused. A
  bound that is left out or `null` means the first or last item in the direction of the step, and any other bound converts
  as for `substr`. Anything but an array or a text, also `null`, is refused.
- `length` and `slice` count text in UTF-16 code units, as `substr` and JavaScript do, so a cut or a negative step can split
  a character outside the Basic Multilingual Plane (an emoji, for example).
- `abs`, `round`, `ceil` and `floor` refuse an array or an object. Any other value converts to a number as for `-` and `/`, so
  `null` is `0` and a text that is no number gives a `null` result. The digits of `round` must be a number from 0 to 28.
- `round` takes a tie away from zero on `decimal` numbers: `{"round":-2.5}` is `-3` where the JavaScript `Math.round` gives
  `-2`, and `{"round":[1.005,2]}` is `1.01`.

The last of two or more rules of `try` does not read the data: it reads `{"type": ...}` of the failure before it, where `type`
is the text or object that `throw` raised, or the message of a failure of the engine. When every rule fails, the failure of the
last one reaches the caller. A limit of the engine (section 2.3), a stack that runs out and the time limit of a regular
expression are never caught, nor is running out of memory, also when one of your operators or the `log` delegate
reports it. A text that `throw` raises has the same limit of 1,000,000 characters as other texts. Outside
`try`, a thrown text is the message of the `JsonLogicException`.

`Variables` lists a `val` or `exists` path, its segments joined with dots, when each segment is written in the rule as a text or
number without a dot and not empty; otherwise the path is `null`. A read in the key rule of `sort`, or in the last of two or
more rules of `try`, is marked as reading an element, because it does not read the data of the rule.

With the switch on, a custom operator cannot take the name of an operator in the table above.

## 3. Registration and engines without DI

`AddJmesPath` and `AddJsonLogic` register the engine as a singleton (`IJmesPathEngine`, `IJsonLogicEngine`) together with
every registered function or operator, and accept the options (the first registration of the options wins). Registering a
function or operator calls the matching `Add…` for you, in any order. The same type registered twice with the generic overload is
registered once; an instance registered twice, or two with one name, fails when the engine is first resolved. The engine is built
when it is first resolved, so a host registers every function and operator before it builds the provider.

```csharp
using Microsoft.Extensions.DependencyInjection;

services.AddJmesPath(new JmesPathOptions { MaxWork = 200_000 });
services.AddJsonLogic(new JsonLogicEngineOptions { MaxNodes = 2_000 });
```

Without a container, build an engine yourself; it is immutable and safe to share:

```csharp
JmesPathEngine jmes = new([new ShoutFunction()], new JmesPathOptions { MaxDepth = 32 });
JsonLogicEngine logic = new([new ShoutOperator()], new JsonLogicEngineOptions { Log = Console.WriteLine });
```

The constructors reject a null, unnamed or duplicate entry, and a limit below one.

The workflow HTTP steps and the Durable Task HTTP activities register `AddJmesPath` themselves and evaluate the
`PathExpression` of a request with the registered engine, so a function you add with `AddJmesPathFunction` applies there too
(see [Workflow step libraries](../workflow/step-libraries.md)). The ITSM ticket dedup registrations do the same with the JSON
Logic engine and its operators ([ITSM ticket dedup](../itsm-ticket-dedup/06-comparison-rule-and-descriptions.md#62-custom-operators)).

## 4. Trimming and native AOT

`GoldBull.Json` claims native AOT and trimming compatibility: neither the engines nor `JsonPointer`, `JsonPatch` and `JsonMergePatch` use reflection, `System.Linq.Expressions` or
runtime code generation, and the built-in operators and functions are plain code. The only reflection-flavoured API is the
generic `AddJmesPathFunction<T>()` and `AddJsonLogicOperator<T>()`, which keep the public constructors of `T`. A published
program that runs both engines, `JsonPointer`, `JsonPatch`, `JsonMergePatch`, a custom operator and a custom function with and without dependency injection is built
and compared with its expected output in CI as the
JSON AOT smoke host (`test/foundation/JsonAotSmoke`).

## 5. JSON Pointer

A JSON Pointer names one value in a document, as [RFC 6901](https://www.rfc-editor.org/rfc/rfc6901) defines it.
`JsonPointer` reads that value, and sets or removes it in a `JsonNode` document.

```csharp
using GoldBull.Json.Pointer;

JsonNode document = JsonNode.Parse("""{ "users": [ { "name": "ann" } ], "a/b": 1 }""")!;

JsonPointer name = JsonPointer.Parse("/users/0/name");
string? value = name.Get(document)?.GetValue<string>();             // "ann"
bool found = JsonPointer.Parse("/users/1").TryGet(document, out _); // false

name.TrySet(document, "bob");                                       // replaces the name
JsonPointer.Parse("/users/-").TrySet(document, new JsonObject());   // appends to the array
JsonPointer.Create(["a/b"]).TryRemove(document);                    // removes the member "a/b"
```

### 5.1 Parsing and escaping

The text of a pointer is empty, which means the whole document (`JsonPointer.Root`), or a sequence of tokens that each start
with `/`. In a token, `~1` stands for `/` and `~0` for `~`; a `~` followed by anything else is an error. `ToString` writes
the escaped text, and `Segments` holds the unescaped tokens. `Create` builds a pointer from unescaped tokens, `Append` adds
a member name or an array index, and `Parent` drops the last token. Two pointers with the same tokens are equal.

`ParseUriFragment` and `ToUriFragment` handle the fragment form of RFC 6901 section 6, such as `#/a%20b`, with UTF-8
percent-encoding. A character that was left unencoded in a fragment is taken as it is.

`Parse` and `ParseUriFragment` throw `JsonPointerException`; `TryParse` returns it instead. Its `Position` is the offset of
the offending character in the pointer text. It is `null` when no single character is at fault, such as a text that is too
long, and always `null` for a failure of `Create` or `Append`.

A pointer text is at most 8,192 characters (`JsonPointer.MaxLength`), counted after escaping, and holds no unpaired
surrogate.

### 5.2 Reading

`TryGet` returns `false` when the document has no value at the pointer, and `Get` throws `JsonPointerException`. A JSON
`null` is a value: it is found, and the node is `null`. An array token is `0` or digits without a leading zero; a sign, a
fraction or `-` matches nothing on a read.

A token names the object member whose name is the same code point by code point. This also holds for a `JsonObject` that
was created with case-insensitive names: another casing does not match. Nothing is found in an object that was parsed with
a repeated member name.

### 5.3 Setting and removing

`TrySet` and `TryRemove` change the document in place and never replace its root.

- `TrySet` replaces an object member or array item, adds a missing member to an object, and appends to an array when the last
  token is `-` or equals the array length. A value that already belongs to a document is copied first.
- `TryRemove` removes an object member or an array item; later items move down.

Both return `false`, and change nothing, for the root pointer, a missing or scalar parent, or a token that does not fit the
parent. On a case-insensitive object that holds the name in another casing, `TrySet` returns `false`, because the object
cannot hold both names.

`TrySet` does not insert between array items, so it is not the `add` operation of JSON Patch.

## 6. Patching documents

### 6.1 JSON Patch

A JSON Patch, [RFC 6902](https://www.rfc-editor.org/rfc/rfc6902), is an array of operations (`add`, `remove`, `replace`,
`move`, `copy` and `test`) that change a document. `JsonPatch` reads a patch, applies it and computes one from two documents.

```csharp
using GoldBull.Json.Patch;

JsonNode document = JsonNode.Parse("""{ "name": "ann", "tags": ["a"] }""")!;
JsonPatch patch = JsonPatch.Parse("""
    [
      { "op": "test", "path": "/name", "value": "ann" },
      { "op": "add", "path": "/tags/-", "value": "b" },
      { "op": "move", "from": "/name", "path": "/who" }
    ]
    """);

JsonNode? result = patch.Apply(document);                            // {"tags":["a","b"],"who":"ann"}
JsonPatch difference = JsonPatch.CreateDiff(document, result);
string operations = difference.ToJsonArray().ToJsonString();         // removes /name, adds /who, appends "b"
```

**Reading.** `Parse` takes JSON text or a `JsonNode`. Members that an operation does not define are ignored. A patch that is
not valid, or that exceeds a limit, throws `JsonPatchException`, whose `OperationIndex` and `Path` name the operation when
one is at fault; text that is not JSON throws `JsonException`. `TryParse` returns a `JsonPatchException` for all of these. A patch keeps its own
copy of every value, so it can be shared between threads and used any number of times.

**Applying.** `Apply` and `TryApply` never change the document they are given. They work on a copy and return it, or nothing
when an operation fails, so a patch takes effect as a whole or not at all. The exception names the failing operation.
`test` compares numbers by value (`1` equals `1.0`) and objects regardless of the order of their members. Paths are JSON
Pointers (section 5): member names match code point by code point, also on a case-insensitive `JsonObject`. On such an
object, `add`, `copy` or `move` to a name that differs only in case from a member fails, because the object cannot hold
both. A document with a repeated member name is refused.

**Computing a patch.** `CreateDiff(source, target)` returns a patch that turns the source into the target. It is correct
but not minimal: object members are removed, added or changed one by one, array items are compared by index, and no `move`
or `copy` is detected. An item inserted at the front of an array therefore changes every item after it. When the patch
would have more than `MaxOperations` operations, `CreateDiff` throws `JsonPatchException`. It also throws when a
case-insensitive object of the source would need two names that differ only in case; renaming a member by case works.

**Limits.** Pass `JsonPatchOptions` to the method that does the work; each limit failure is a `JsonPatchException`, and a
value below one is rejected.

| Option | Default | Limits |
|---|---|---|
| `MaxOperations` | 10,000 | operations of a patch, read or computed |
| `MaxDocumentDepth` | 64 | nesting of a document and of the value of one operation, also of every document an operation produces |
| `MaxWork` | 1,000,000 | work of one `Apply` or `CreateDiff`: a unit for each node copied or compared, each operation applied and each array item that an insert or a removal moves |

With the default limit on work, a document of about a million nodes is already too large to patch.

### 6.2 JSON Merge Patch

A JSON Merge Patch, [RFC 7396](https://www.rfc-editor.org/rfc/rfc7396), looks like the document it changes: its members
replace those of the document, objects are merged member by member, and `null` removes a member. A patch that is not an
object replaces the whole document.

```csharp
using GoldBull.Json.Patch;

JsonNode document = JsonNode.Parse("""{ "name": "ann", "role": "admin", "address": { "city": "x", "zip": "1" } }""")!;
JsonMergePatch patch = JsonMergePatch.Parse(JsonNode.Parse("""{ "role": null, "address": { "city": "y" } }"""));

JsonNode? result = patch.Apply(document);    // {"name":"ann","address":{"city":"y","zip":"1"}}
JsonMergePatch difference = JsonMergePatch.CreateDiff(document, result);
JsonNode? changes = difference.ToJsonNode(); // {"role":null,"address":{"city":"y"}}
```

| | JSON Patch (6.1) | JSON Merge Patch |
|---|---|---|
| Form | an array of operations | a document with the changes |
| Arrays | items are added, removed and replaced | replaced as a whole |
| Setting a member to `null` | yes | no, `null` removes it |
| Checking a value first | `test` | no |

`Apply` never changes the document it is given. Member names match code point by code point; on a case-insensitive
`JsonObject`, adding a name that differs only in case from a member that stays fails.

`CreateDiff` cannot express every change. When the target has a `null` member that the source does not have, `CreateDiff`
throws `JsonPatchException` and `TryCreateDiff` returns `false`; use a JSON Patch then. This concerns members reached
through objects only: an array is taken as it is, `null` members of its objects included.

There is no patch either when a case-insensitive object of the source would need two names that differ only in case.
Renaming a member by case works. An object that the patch adds is case-insensitive when the object around it is.

The limits are those of `JsonPatchOptions`, and a failure is a `JsonPatchException`. `MaxOperations` and `OperationIndex`
have no meaning here. `MaxDocumentDepth` bounds the patch and the document, and `MaxWork` counts a unit for each of their
nodes, plus those `CreateDiff` compares in arrays and other values.
