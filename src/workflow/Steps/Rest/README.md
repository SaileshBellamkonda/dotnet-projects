# GoldBull.Workflow.Steps.Rest

Runs a REST API that a JSON connector document describes. The document lists the operations of one service: method,
path, arguments, headers, paging and what each response status means. The base address and the credentials are not part
of it; they come from a named connection.

Each operation is one workflow step, `Rest/{connector}/{operation}` version `V{n}`, with its own input schema in the
step catalogue.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Rest
```

## Usage

Embed the document in your assembly and add it to the worker:

```json
{
  "format": 1,
  "name": "crm",
  "version": 1,
  "connectionType": "http",
  "operations": {
    "get-customer": {
      "method": "GET",
      "path": "v1/customers/{id}",
      "input": {
        "type": "object",
        "properties": { "id": { "type": "string" } },
        "required": [ "id" ]
      },
      "errors": { "404": { "outcome": "empty" } }
    }
  }
}
```

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Rest;

builder.Services.AddWorkflowWorker(worker => worker.AddRestConnector(typeof(Program).Assembly, "MyApp.crm.json"));
```

The connection is configured by the host, which also calls `AddConnections`:

```csharp
builder.Services.AddConnections(builder.Configuration);
```

A workflow passes the connection name, the arguments and, for a write that has an `idempotencyHeader`, an optional key:

```csharp
JsonElement result = await context.ScheduleStep<JsonElement>("Rest/crm/get-customer", "V1", "crm", new { id = "42" });
// { "status": 200, "body": { ... }, "pages": 1, "truncated": false }
```

## How a call behaves

- Arguments are checked against the operation's `input` schema before anything is sent. A path argument stays one
  segment, and a query value cannot add or repeat a parameter. A query or header argument is one value, not a list.
- `POST`, `PUT` and `PATCH` send the arguments that the path, query and headers do not use, unless `body` is set.
  Other methods send a body only when `body` is set.
- A status from 200 to 299 succeeds. 408, 429 and 5xx of a read, an `idempotent` operation or a call with a key fail
  as `RestOperationTransientException`; everything else fails as `RestOperationException`. `errors` changes this per
  status or range.
- A write that is neither `idempotent` nor called with a key is sent once: any failure after the send is not
  retriable. A worker that crashes can still send it again; only a key that the service honours prevents that.
- The result holds only the headers `content-type`, `content-length`, `etag`, `last-modified` and `retry-after` for
  `output.select`, the secrets of the connection are redacted, and a result over the connection's `MaxResponseBytes`
  fails instead of being cut. A response body is otherwise kept in the workflow history as the service sent it.

`AddRestConnector` also takes a `RestConnectorDefinition` that you build in code, and
`RestConnectorDefinition.Load(stream)` reads one without a worker. On a keyed worker pass the key, and
the steps are named `{key}/Rest/...`.

A definition is checked when it is added. A document with an unknown or repeated member, an unsafe path, a header or a
literal that looks like a credential, or a limit that is out of range throws `RestConnectorDefinitionException`, so the
host does not start. The message names the operation and the member and does not repeat the value. The check for
secrets is a guard against mistakes and not a proof: keep credentials in the connection.

## Import an OpenAPI document

`OpenApiConnectorImporter` turns an OpenAPI 3.0 or 3.1 document, in JSON or YAML, into a definition:

```csharp
using FileStream document = File.OpenRead("crm.yaml");
OpenApiImportResult result = OpenApiConnectorImporter.Import(
    document, new OpenApiImportOptions { Name = "crm", Operations = ["/customers*"] });
```

`result.Document` is the definition as JSON, `result.Warnings` says what was left out or is not checked, and
`result.AuthenticationHints` which `Auth` settings the connection needs; `result.Errors` says why there is no definition.

- Only the given document is read. A `$ref` is followed when it is `#/components/{section}/{name}`; any other is
  reported and not followed.
- The document is limited while it is read: 10 MiB, 64 levels, 200000 values, no YAML anchor or alias. Inlined
  references are limited to 100000 schema nodes.
- More than 100 operations need a pattern. A pattern that starts with `/` matches paths, any other the `operationId`;
  `*` stands for any characters.
- A JSON request body is one argument, `body`. A multipart or binary body, a cookie parameter, a list or object in a
  query or header, `TRACE`, callbacks and webhooks are not expressed. Paging is not guessed.
- Server addresses, examples and defaults are not taken into the definition.

## Published connectors

A worker can also run connectors that are published to its task hub, without a restart:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddRestPublishedConnectors());
```

Each operation is the step `RestPublished/{connector}/{operation}`, and `{key}/RestPublished/...` on a keyed worker,
which passes its key to `AddRestPublishedConnectors`. The store of the worker has to read connectors. A published step
uses a connection only when its `AllowedSteps` names the step and it sets both `Limits:AllowedMethods` and
`Limits:AllowedPathPrefixes`. A retired version still runs, a blocked one does not.

The guide is at
[REST connectors defined as data](https://saileshbellamkonda.github.io/dotnet-projects/workflow/rest-connectors.html).