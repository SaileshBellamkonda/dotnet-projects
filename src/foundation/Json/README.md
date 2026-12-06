# GoldBull.Json

Two engines on System.Text.Json: a [JMESPath](https://jmespath.org/) engine that queries and reshapes a JSON document, and a
[JSON Logic](https://jsonlogic.com/) engine that evaluates a rule written as JSON against data. Both take your own
functions or operators, enforce limits on hostile input and are compatible with native AOT.

## Install

```bash
dotnet add package GoldBull.Json
```

## Usage

```csharp
using GoldBull.Json;
using GoldBull.Json.Logic;

string json = """{ "users": [ { "name": "ann", "active": true }, { "name": "bob", "active": false } ] }""";

string names = json.JsonEvaluate("users[?active].name");
// a JSON array holding "ann"

JsonNode? rule = JsonNode.Parse("""{ "==": [ { "var": "name" }, "ann" ] }""");
bool match = JsonLogic.Parse(rule).IsMatch(JsonNode.Parse("""{ "name": "ann" }"""));
// true
```

The result of `JsonEvaluate` is itself a JSON string. An invalid document throws `JsonException`, and so does a document text nested deeper than `MaxDocumentDepth`; an expression that cannot be
parsed or evaluated, or that exceeds any other limit, throws `JmesPathException`, whose `ErrorType` says why. A rule that cannot be
parsed or evaluated throws `JsonLogicException`.

Register the engines with `AddJmesPath` and `AddJsonLogic`, and your own functions and operators with
`AddJmesPathFunction` and `AddJsonLogicOperator`; the [JSON guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/json.md)
describes the behaviour, the limits and where the engines differ from the specifications.

## What you also need

Nothing beyond this package and `Microsoft.Extensions.DependencyInjection.Abstractions`, which it brings. It is marked
compatible with trimming and native AOT.
