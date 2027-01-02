# GoldBull.Json

Two engines on System.Text.Json: a [JMESPath](https://jmespath.org/) engine that queries and reshapes a JSON document, and a
[JSON Logic](https://jsonlogic.com/) engine that evaluates a rule written as JSON against data. Both take your own
functions or operators, enforce limits on hostile input and are compatible with native AOT. The package also has
`JsonPointer`, an [RFC 6901](https://www.rfc-editor.org/rfc/rfc6901) path that reads, sets and removes one value of a
document, `JsonPatch`, which applies and computes [RFC 6902](https://www.rfc-editor.org/rfc/rfc6902) patches, and
`JsonMergePatch`, which does the same for [RFC 7396](https://www.rfc-editor.org/rfc/rfc7396) merge patches.

The JMESPath engine adds functions of its own to the specification, keeps the expressions it has parsed, and says what an
expression reads without running it. The JSON Logic engine has further operators, such as `try`, `val` and `sort`, that are
off unless `JsonLogicEngineOptions.EnableExtensions` is set.

## Install

```bash
dotnet add package GoldBull.Json
```

## Usage

```csharp
using GoldBull.Json;
using GoldBull.Json.Logic;
using GoldBull.Json.Patch;
using GoldBull.Json.Pointer;

string json = """{ "users": [ { "name": "ann", "active": true }, { "name": "bob", "active": false } ] }""";

string names = json.JsonEvaluate("users[?active].name");
// a JSON array holding "ann"

JsonNode? rule = JsonNode.Parse("""{ "==": [ { "var": "name" }, "ann" ] }""");
bool match = JsonLogic.Parse(rule).IsMatch(JsonNode.Parse("""{ "name": "ann" }"""));
// true

JsonNode? first = JsonPointer.Parse("/users/0/name").Get(JsonNode.Parse(json));
// "ann"

JsonNode? patched = JsonPatch.Parse("""[{ "op": "remove", "path": "/users/1" }]""").Apply(JsonNode.Parse(json));
// the document without its second user
```

The result of `JsonEvaluate` is itself a JSON string. An invalid document throws `JsonException`, and so does a document text nested deeper than `MaxDocumentDepth`; an expression that cannot be
parsed or evaluated, or that exceeds any other limit, throws `JmesPathException`, whose `ErrorType` says why. A rule that cannot be
parsed or evaluated throws `JsonLogicException`.

Register the engines with `AddJmesPath` and `AddJsonLogic`, and your own functions and operators with
`AddJmesPathFunction` and `AddJsonLogicOperator`; the [JSON guide](https://saileshbellamkonda.github.io/dotnet-projects/json/index.html)
describes the behaviour, the limits and where the engines differ from the specifications.

`JsonSchema` in `GoldBull.Json.Schema` validates a value against a subset of JSON Schema: `type`, `properties`,
`required`, `enum`, `items`, `additionalProperties`, `minLength`, `maxLength`, `minimum`, `maximum`, `title`,
`description` and `writeOnly`. A schema with another keyword is refused. A violation names the path and the rule, not
the value.

## What you also need

Nothing beyond this package and `Microsoft.Extensions.DependencyInjection.Abstractions`, which it brings. It is marked
compatible with trimming and native AOT.
