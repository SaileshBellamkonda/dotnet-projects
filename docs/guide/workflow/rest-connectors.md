# Workflow REST connectors defined as data

A connector is a JSON document that lists the operations of one REST service: method, path, arguments, headers, paging
and what each response status means. Each operation runs as one workflow step with its own input schema in the step
catalogue, and you write no code for it. The base address and the credentials are not part of the document. They come
from a [connection](connections.md) that the workflow names.

## 1. Packages and two ways to add a connector

`GoldBull.Workflow.Steps.Rest` holds the steps, the loader and the OpenAPI importer.

| | Built in | Published |
|---|---|---|
| Added by | `AddRestConnector` on the worker | `AddRestPublishedConnectors` on the worker, then a publication to a task hub |
| Step name | `Rest/{connector}/{operation}` | `RestPublished/{connector}/{operation}` |
| A new version needs | a worker release | a publication, with no restart |
| Who decides | whoever builds the worker | a caller with `workflow.connectors.publish` |

A step's version is `V{n}`, where `n` is the `version` of the document. On a keyed worker both names get the key in
front: `{key}/Rest/...` and `{key}/RestPublished/...`.

## 2. The document

```json
{
  "format": 1,
  "name": "crm",
  "version": 1,
  "connectionType": "http",
  "title": "CRM",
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
    },
    "create-customer": {
      "method": "POST",
      "path": "v1/customers",
      "input": {
        "type": "object",
        "properties": { "name": { "type": "string" } },
        "required": [ "name" ]
      },
      "idempotencyHeader": "Idempotency-Key",
      "errors": { "409": { "outcome": "fail", "message": "error.message" } }
    }
  }
}
```

| Member | Meaning |
|---|---|
| `format` | `1`, the only format. |
| `name` | 1 to 64 letters, digits, `-` and `_`. `RestPublished` is reserved. |
| `version` | A number from 1. |
| `title`, `description` | Optional text, up to 100 and 1,000 characters. |
| `connectionType` | `http`. No other type is supported, and the `Type` of the connection has to be `http`. |
| `operations` | 1 to 1,000 operations. A name has 1 to 128 letters, digits, `-` and `_`. |

An operation has these members. All but `method` and `path` are optional.

| Member | Meaning |
|---|---|
| `label`, `description` | Text for the step catalogue, up to 100 and 1,000 characters. |
| `method` | `GET`, `HEAD`, `POST`, `PUT`, `PATCH`, `DELETE` or `OPTIONS`. |
| `path` | Relative to the base address, up to 2,048 characters, without query or fragment. `{name}` takes a required argument. |
| `input` | The JSON schema of the arguments, which are an object. |
| `query`, `headers` | Names and values, at most 100 each. A value is a literal or a whole `{name}` placeholder. |
| `body` | A JMESPath expression over the arguments that selects the request body. |
| `idempotencyHeader` | The header that carries an idempotency key the caller passes. |
| `idempotent` | `true` states that sending the call twice has the effect of sending it once. |
| `output` | `select`, a JMESPath expression over `{status, headers, body}`, and `schema`, what the selection looks like. |
| `errors` | What a status or a status range means, see [section 4](#4-what-a-call-does-and-how-it-fails). |
| `paging` | How to read a list, see [section 5](#5-paging). |

Arguments are checked against `input` before anything is sent. A path argument stays one segment, and a query value
cannot add or repeat a parameter. A query or header argument is one value, not a list or an object. `POST`, `PUT` and
`PATCH` send the arguments that the path, query and headers did not use, as a JSON body, unless `body` is set. Other
methods send a body only when `body` is set.

### Schema keywords

`input` and `output.schema` accept these keywords only: `type`, `properties`, `required`, `enum`, `items`,
`additionalProperties`, `minLength`, `maxLength`, `minimum`, `maximum`, `title`, `description` and `writeOnly`. A schema
with any other keyword, such as `pattern`, `format`, `$ref` or `oneOf`, is refused, so that nothing in it goes
unchecked. A schema is nested at most 32 levels deep. Only `input` is checked at run time: `output.schema` describes the
result in the step catalogue and does not check what the service returns.

### What the loader refuses

A definition is checked when it is added or published. A document larger than 1 MiB, one with an unknown or repeated
member, or one that breaks a rule above is refused, and so are:

- the headers `Authorization`, `Proxy-Authorization`, `Cookie`, `Host`, `Forwarded`, `X-Forwarded-*`,
  `X-HTTP-Method-Override`, `X-HTTP-Method`, `X-Method-Override`, `X-Original-URL`, `X-Rewrite-URL`, `Content-Length`,
  `Transfer-Encoding`, `Connection`, `Keep-Alive`, `TE`, `Trailer`, `Upgrade`, `Expect` and `Proxy-Connection`;
- a header whose name holds `authorization`, `token`, `secret`, `password`, `credential`, `api-key`, `apikey`,
  `api_key`, `access-key`, `private-key`, `subscription-key`, `session` or `signature`, except the one named by
  `idempotencyHeader`;
- a literal query value under such a name;
- a literal in `path`, `query`, `headers` or `body` that looks like a bearer or basic credential, a JSON Web Token, a
  private key or the key format of a common service.

**The check for secrets guards against mistakes and is no proof.** A credential in another form passes it. Keep
credentials in the connection.

## 3. Built-in connectors

Embed the document in the assembly of the worker and add it:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddRestConnector(typeof(Program).Assembly, "MyApp.crm.json"));
```

`AddRestConnector` also takes a `RestConnectorDefinition` that you build in code.
`RestConnectorDefinition.Load(stream)` reads one without a worker.

The host does not start when the document is refused, when the worker already has that name and version, when a step
name or schema does not fit the step catalogue, when the worker would publish more than 1,000 steps or 2 MiB of step
schemas, or when `AddConnections` is missing. The exception names the operation and the member and does not repeat the
value.

A workflow passes the connection name, the arguments and, for an operation with `idempotencyHeader`, an optional key:

```csharp
JsonElement result = await context.ScheduleStep<JsonElement>("Rest/crm/get-customer", "V1", "crm", new { id = "42" });
// { "status": 200, "body": { ... }, "pages": 1, "truncated": false }
```

On a keyed worker the key is part of the name that the workflow schedules: pass it to
`AddRestConnector(..., serviceKey: "eu")` and schedule `eu/Rest/crm/get-customer`.

## 4. What a call does and how it fails

A status from 200 to 299 succeeds. The result holds `status`, `body`, `pages` and `truncated`. With `output.select` the
body is what the expression selects. It sees only these response headers: `content-type`, `content-length`, `etag`,
`last-modified` and `retry-after`.

For any other status:

| Status | Read (`GET`, `HEAD`, `OPTIONS`), `idempotent` operation or call with a key | Other write |
|---|---|---|
| 408, 429, 5xx | `RestOperationTransientException`, which a retry policy repeats | fails, not retriable |
| anything else | `RestOperationException` | `RestOperationException`, not retriable |

`errors` changes this. A key is a status (`"404"`) or a range (`"500-599"`); where two apply, the narrower one wins, and
ranges that overlap without one holding the other are refused. `outcome` is:

- `fail`: the call fails;
- `retry`: the call fails as transient. It is allowed only on a read, or with `idempotent` or `idempotencyHeader`;
- `empty`: the call succeeds with a `null` body.

`message` is a JMESPath expression over the response body whose result, cut at 500 characters, is added to the error.

A result larger than the connection's `MaxResponseBytes` (1 MiB by default) fails as a whole. It is never cut.

**Response bodies are stored in the workflow history.** The secrets of the connection are redacted, and nothing else is.
Do not call an operation whose response holds data that the history must not keep.

### When a write can be sent twice

`POST`, `PUT`, `PATCH` and `DELETE` without a key are sent once by the connection, also when the operation says
`idempotent`. `idempotent` only makes a failure of the call retriable, so that a [retry
policy](authoring-guide-retries-entities-and-registration.md) of the workflow repeats it. A write that is neither
`idempotent` nor called with a key fails as not retriable after the request left, so a retry policy does not resend it.

It can still reach the service twice. A worker that crashes or loses its lease after sending, and a
[rerun](rest-api-and-clients.md) of the instance, send it again. **Only an idempotency key that the service honours
prevents a second effect.** With a key, the connection also retries the write itself, see
[Workflow connections](connections.md#4-use-a-connection-in-a-step).

A step that was delivered more often than the worker's `MaxDeliveryAttempts` (10 by default, 0 for no limit) refuses a
write that is neither `idempotent` nor called with a key: it fails as not retriable and sends nothing. Only a published
step gets that far, see [Steps that no worker can run](#steps-that-no-worker-can-run). Reads, `idempotent` operations and
writes with a key still run. The count includes deliveries to workers that could not run the step, so such a write can be
refused although nothing was sent.

## 5. Paging

Only a `GET` operation can page. `items` selects the list of one page, and the result body is the items of all pages.

| `style` | Also needs |
|---|---|
| `offset`, `pageNumber` | `parameter`, the query parameter that holds the offset or the page number |
| `cursor` | `parameter`, and `next`, an expression for the next cursor |
| `linkHeader` | nothing |
| `nextLink` | `next`, an expression for the address of the next page |

`maxPages` (1 to 1,000) and `maxItems` (1 to 100,000) are required, and `pageSize` is 1 to 1,000. When one of the two
maxima stops the reading, `truncated` is `true`. All pages together have to fit `MaxResponseBytes`, or the call fails. A
status other than 2xx on any page is treated as in section 4, and every failure of a `GET` may be retried. One
exception: `outcome: empty` applies only when the first page fails. When a later page fails, the call fails, because
items were already read.

`output.select` of a paged operation sees the status 200, empty `headers` and the items of all pages as `body`.

## 6. Import an OpenAPI document

`OpenApiConnectorImporter` drafts a definition from an OpenAPI 3.0 or 3.1 document in JSON or YAML:

```csharp
using FileStream document = File.OpenRead("crm.yaml");
OpenApiImportResult result = OpenApiConnectorImporter.Import(
    document, new OpenApiImportOptions { Name = "crm", Operations = ["/customers*"] });
```

- `result.Document` is the definition as JSON and `result.Definition` the same as an object. `result.Errors` says why
  there is none.
- `result.Warnings` says what was left out or is not checked. `result.AuthenticationHints` says which `Auth` settings the
  connection needs. The draft always has `connectionType` `http`.
- `Operations` holds patterns, where `*` stands for any characters: one that starts with `/` matches paths, any other the
  `operationId`. Without a pattern every operation is taken, of at most 100. A definition holds at most 1,000.
- The document is limited to 10 MiB, 64 levels and 200,000 values, and a YAML anchor or alias is refused. Inlined
  references are limited to 100,000 schema nodes, and the texts the import reads, counted at every use, to 32 million
  characters.
- Only the given document is read, and nothing is fetched. A `$ref` is followed when it is
  `#/components/{section}/{name}` of at most 512 characters; any other is reported and not followed.
- A JSON request body becomes one argument, `body`. A multipart or binary body, a cookie parameter, a list or object in a
  query or header, `TRACE`, callbacks and webhooks are not expressed. Paging is not guessed. Server addresses, examples
  and defaults are not taken over.

Read the draft and its warnings before you use it. The [Workflow screens](../ui/workflow-screens.md) and the API offer
the same import, see [section 7](#7-publish-connectors).

## 7. Publish connectors

A published connector is code that runs with the credentials of the connections that grant its steps. Treat the right to
publish like the right to deploy a worker.

### Enable it

Publishing is off until the hosts enable each part:

1. Run the database script `workflow/00010-connector-definitions.pgsql`, see
   [database setup](../database-setup.md#workflow-script-00010-connector-definitions).
2. Upgrade every worker of the hub. Each calls `AddRestPublishedConnectors` and `AddConnections`, over a store that
   reads connectors, which the PostgreSQL, HTTP and in-memory stores do. A worker with a service key passes that key.
   Every worker of a hub uses the same key, or none.
3. In the API host, register the validator and the importer and map the routes:

```csharp
builder.Services.AddRestConnectorPublishing();   // Validate, publish, test.
builder.Services.AddOpenApiConnectorImport();    // Import.
// ...
app.MapWorkflowConnectorApi();
```

4. Set `WorkflowApi:EnableConnectors`, which opens the list and the view, and `WorkflowApi:EnableConnectorPublishing`,
   which opens validate, import, publish, retire, block and test.

A route answers `404` while connectors are off, `403` while publishing is off and `501` when the store, the validator or
the importer it needs is missing. Publish and test answer `409` while a live worker of the hub cannot run published
connectors or the live workers use different service keys.

The sample hosts `Web.WorkflowApi` and `Web.WorkflowWorker` in `samples/Web` are wired this way.

### Routes

The paths are below `{prefix}/{taskHub}`, `/v1/api` by default. Reading takes `workflow.connectors.read`. The other
routes take `workflow.connectors.publish`, and a test also takes `workflow.workflows.create`.

| Route | Does |
|---|---|
| `GET /connectors` | The versions of the hub with their status. |
| `GET /connectors/{name}/versions/{version}` | One version with its document and step names. |
| `POST /connectors/validate` | Checks the document in the body. Stores nothing. |
| `POST /connectors/import` | Drafts a document from the OpenAPI document in the body. Stores nothing. |
| `POST /connectors/{name}` | Publishes the document in the body. `201`; `409` for a taken version or a full hub. |
| `POST /connectors/{name}/versions/{version}/retire` | Retires a version. |
| `POST /connectors/{name}/versions/{version}/block` | Blocks a version. |
| `POST /connectors/{name}/versions/{version}/operations/{operation}/test` | Runs one operation, see [Test a connector](#test-a-connector). |

A hub holds at most 500 versions, all connectors and statuses together, and the active ones have to fit the 1,000 steps
and 2 MiB of step schemas of a worker. A publication belongs to one task hub. Publish to each hub that needs it.

In the screens you can paste or upload a document. Upload a document larger than 16 KiB instead of pasting it: with a
server render mode a large paste can end the circuit.

A caller who is [restricted to some workflow names](rest-api-and-clients-planes-and-authorization.md#3-authorization-model)
manages only the connectors whose step names, with the service key, match the patterns. It needs a live worker that can
run published connectors: without one the list is empty and a publication is refused.

### Grant a connection

A published step uses a connection only when the connection names the step and states what it may do. All three are
required:

```json
"crm": {
  "Type": "http",
  "BaseAddress": "https://crm.example.com/api/",
  "AllowedSteps": [ "RestPublished/crm/get-customer", "RestPublished/crm/create-customer" ],
  "Limits": {
    "AllowedMethods": [ "GET", "POST" ],
    "AllowedPathPrefixes": [ "v1/customers" ]
  },
  "Auth": { "Kind": "Bearer", "Token": "secret:file:crm/token" }
}
```

- `AllowedSteps` has to hold the step names. An empty list does not admit a published step. **A pattern such as
  `RestPublished/crm/*` admits every later publication under that name**, so list exact names.
- Set both `Limits:AllowedMethods` and `Limits:AllowedPathPrefixes`. A publication cannot widen them.
- On a keyed worker the name is `{key}/RestPublished/...`, and a grant for the key of one hub does not cover another. A
  pattern that starts with `*` covers all.

A built-in connector follows the ordinary [rules of a connection](connections.md#which-steps-may-use-a-connection), with
`Rest/...` names.

### Retire and block

A version is `Active`, `Retired` or `Blocked`. A retired version leaves the step catalogue and still runs, so that
running instances finish. A blocked version fails every call, including calls of running instances, and cannot be
unblocked. A published document is not changed: publish a higher version.

A caller restricted to name patterns gets `404` on retire and block while no live worker that runs published connectors
is registered, or while the live ones use different service keys, because the step names cannot be checked against the
patterns. To block a version then, use an unrestricted caller.

### Steps that no worker can run

A published step that no worker resolves, for example during a rolling upgrade, is not failed at once. It is left for
redelivery for about a day and then fails as poisoned, with the reason. While it waits, the metric
`work_item.abandoned` counts it and the worker logs a warning with event id 1109.

### Test a connector

A test starts the workflow `RestPublished/ConnectorTest` on a worker with the connection and the arguments you give:
`{"connection": "crm", "arguments": {"id": "42"}}`. **It sends a real request**, and its input and result stay in the
history of the instance. Use a connection and arguments that are safe to run.

Only the test route starts that workflow. Starting it by name and running a test instance again are refused.

The test instances are ordinary instances of one workflow. A caller who is allowed to run connector tests on a hub can
read the history of every test run of that hub.
