# HTTP requests from a workflow

> **Scope**: the `Http/Send` step of `GoldBull.Workflow.Steps.Http`, which calls an HTTP API through a named
> [connection](connections.md). The `JsonHttp*` steps of the same package are described in
> [Step libraries](step-libraries.md#3-http).

## 1. Set up

The connection holds the address and the credentials. A workflow passes only its name and a path.

```json
{
  "Connections": {
    "crm": {
      "Type": "http",
      "BaseAddress": "https://crm.example.com/api/",
      "Auth": { "Kind": "Bearer", "Token": "secret:env:CRM_TOKEN" }
    }
  }
}
```

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddHttpSteps("api"));
builder.Services.Configure<HttpStepOptions>("api", options => options.AllowedRoots.Add("/srv/uploads"));
```

`AddHttpSteps` takes a key. The options of the steps have that name, and the step runs as `api/Http/Send`, which is the
name an `AllowedSteps` list of a connection has to hold. The host does not start without `AddConnections`. See
[Workflow connections](connections.md) for how to declare and protect a connection.

| Option | Default | Meaning |
|---|---|---|
| `AllowedRoots` | empty | Folders a file part may be read from. With none, every local path is refused. |
| `MaxInlineBytes` | 262,144 | The largest answer body a step keeps. |

## 2. Send a request

```csharp
IHttpSteps http = context.CreateClient<IHttpSteps>("api");
string key = context.NewGuid().ToString();
HttpResultV1 result = await http.SendV1Async(new HttpSendRequestV1(
    "crm",
    "POST",
    "v1/orders",
    Headers: new Dictionary<string, string> { ["Idempotency-Key"] = key },
    Body: new HttpBodyV1(Json: JsonNode.Parse("""{"sku":"A-1"}""")))
{
    IdempotencyKey = key,
});
```

`HttpSendRequestV1` takes these values.

| Member | Meaning |
|---|---|
| `Connection` | The name of an `http` connection. |
| `Method`, `Path` | The method, and the path below the address of the connection. The path may hold a query. |
| `Query` | Query parameters. The step escapes their names and values. |
| `Headers` | Request headers. |
| `Body` | Exactly one of `Text`, `Json`, `Form` and `Parts`. |
| `Timeout` | A time limit that replaces the one of the connection. |
| `IdempotencyKey` | Lets the connection repeat a write, see [section 4](#4-which-requests-may-repeat). |
| `FailOnError` | `true` by default: a status outside 2xx fails the step. |
| `MaxResponseBytes` | Lowers the download limit of the connection. |

`Text` is sent as `text/plain; charset=utf-8` and `Json` as `application/json`, unless `ContentType` says otherwise. `Form`
is sent URL encoded. `Parts` is a multipart body, and each part has exactly one of `Value`, `ContentBase64` and
`LocalPath`:

```csharp
new HttpBodyV1(Parts:
[
    new HttpPartV1("title", Value: "Report"),
    new HttpPartV1("file", LocalPath: "/srv/uploads/report.pdf", ContentType: "application/pdf"),
]);
```

A local path is read on the worker that runs the step, and only from below `AllowedRoots`, symbolic links included.

## 3. The answer

`HttpResultV1` holds `StatusCode`, `Headers`, `ContentType` and either `Json`, for a JSON answer, or `Text`. A header with
several values is joined with a comma. An answer that is not text is not kept faithfully: it is read as text.

With `FailOnError`, a status outside 2xx fails the step, and the failure holds the connection and the status, not the body.
Set `FailOnError = false` to read an error answer in the workflow. A body above `MaxInlineBytes` fails the step: the
connection limits what is downloaded, and `MaxInlineBytes` limits what the workflow history keeps.

## 4. Which requests may repeat

- The connection repeats `GET`, `HEAD`, `OPTIONS` and requests with an `IdempotencyKey`, after a network failure, a slow
  attempt, a rate limit and the statuses 408, 500, 502, 503 and 504. Any other write is sent once, except once more after
  a 401 when the authentication has new credentials.
- Set `IdempotencyKey` only for a service that honours it. The key does not add a header, so put the header the service
  expects into `Headers` too.
- A workflow retry, such as `CreateRetryableClient`, runs the step again, on top of the retries of the connection. A worker
  that stops in the middle of a step can also run it a second time.
- A key stays the same across those runs when the workflow makes it, with `context.NewGuid()`, and passes it in.

## 5. What is refused and what is hidden

- `Path` cannot leave the address of the connection. A full address, a leading `//`, a backslash and a `.` or `..` segment,
  also percent encoded, are refused, and nothing is sent.
- `Headers` cannot carry the headers listed below, or any `Content-` header. An `_` in a name counts as `-`.
  Credentials come from the connection, and the content type from the body.
  - Credentials and cookies: `Authorization`, `Proxy-Authorization`, `Authentication`, `Cookie`, `Cookie2`, `X-Api-Key`,
    `Api-Key`, `ApiKey`, `X-Api-Token`, `X-Auth-Token`, `X-Access-Token`, `Private-Token`, `X-Gitlab-Token`,
    `X-Vault-Token`, `X-Amz-Security-Token`, `X-Goog-Api-Key`, `Ocp-Apim-Subscription-Key`.
  - The HTTP connection: `Host`, `Transfer-Encoding`, `Connection`, `Proxy-Connection`, `Keep-Alive`, `Upgrade`, `TE`,
    `Trailer`, `Expect`.
- A service can use a credential header of another name, which the step does not recognize and would keep in the history.
  Set such a credential on the connection.
- The secrets of the connection that the service sends back are replaced with `[redacted]` in the answer and in logs.
  A value that the service changes in another way is not found.
- Response headers that carry credentials or cookies, such as `Set-Cookie`, are left out of the result.
- The input of a step and its result are kept in the workflow history. Put a credential into a connection, not into a
  header or a body.
