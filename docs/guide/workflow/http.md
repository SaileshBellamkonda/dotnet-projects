# HTTP requests from a workflow

> **Scope**: the `Http/Send`, `Http/Download`, `Http/Upload`, `Http/GraphQL` and `Http/Soap` steps of
> `GoldBull.Workflow.Steps.Http`, which call a service through a named [connection](connections.md). The `JsonHttp*` steps
> of the same package are described in [Step libraries](step-libraries.md#3-http).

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

`AddHttpSteps` takes a key. The options of the steps have that name, and the steps run as `api/Http/Send`,
`api/Http/Download` and so on, which are the names an `AllowedSteps` list of a connection has to hold. The host does
not start without `AddConnections`. See [Workflow connections](connections.md) for how to declare and protect a connection.

| Option | Default | Meaning |
|---|---|---|
| `AllowedRoots` | empty | Folders the steps may read files from and write downloads to. With none, every local path is refused. |
| `MaxInlineBytes` | 262,144 | The largest answer body a step keeps, and the most XML `Http/Soap` takes. |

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
- The input of a step and its result are kept in the workflow history, including GraphQL variables and SOAP XML. Put a
  credential into a connection, not into a header or a body.
- A failure of `Http/GraphQL` or `Http/Soap` for errors or a fault quotes text of the service, which can repeat what the
  workflow sent. Secrets of the connection are replaced first.

## 6. Download a file

`Http/Download` sends a `GET` and writes the body of the answer to a file on the worker, without holding it in memory.

```csharp
HttpDownloadResultV1 report = await http.DownloadV1Async(
    new HttpDownloadRequestV1("crm", "v1/reports/7", "/srv/uploads/report.csv") { Overwrite = true });
```

`HttpDownloadRequestV1` takes these values. `Path`, `Query` and `Headers` follow the rules of `Http/Send`.

| Member | Meaning |
|---|---|
| `Connection`, `Path` | The `http` connection, and the path below its address. |
| `LocalPath` | The absolute path of the file to write. |
| `Query`, `Headers` | As in `Http/Send`. |
| `Overwrite` | `false` by default: an existing file fails the step. |
| `Timeout` | A time limit that replaces the one of the connection. |
| `MaxResponseBytes` | Lowers the download limit of the connection. |

The result, `HttpDownloadResultV1`, holds `StatusCode`, `Headers`, `ContentType`, the resolved `LocalPath`, `ByteCount` and
`Sha256` (lower case hexadecimal). The history keeps these, not the content of the file. Secrets of the connection are
replaced with `[redacted]` in the headers, but the file holds what the service sent.

### 6.1 Folders and file permissions

`LocalPath` has to lie below one of the `AllowedRoots`, symbolic links included, and its folder has to exist. A folder, a
configured root and, without `Overwrite`, an existing file are refused. All of this is checked before anything is sent.

The body goes into a temporary file beside the target, readable by the worker's account only, which replaces the target
when it is complete. A failed download removes it and leaves an existing file as it was; a worker that is killed can leave
it behind. On Linux and macOS a replaced file keeps its permission bits, and a new file gets the usual ones of its folder.
Only the permission bits are kept: the new file has the owner and the group that any new file of the worker gets there, and
none of the access lists of the file it replaces.

`AllowedRoots` covers reading and writing, and whoever controls the input of the workflow picks the path. Allow only
folders that hold nothing but the files these steps move. The file exists on the worker that ran the step only, so a later
step that reads it needs the same worker or a shared folder.

### 6.2 Limits, failures and retries

- The body is limited to the `MaxResponseBytes` of the connection, 1 MiB by default. Raise it on the connection for larger
  files. `MaxInlineBytes` does not apply.
- A status outside 2xx, a body above the limit and an unreachable service fail the step. There is no `FailOnError`.
- The body has its own time limit, `Timeout` or else that of the connection, which starts after the headers. A download can
  therefore take up to twice that time.
- The connection retries the `GET` only up to the headers. A failure while the body is read fails the step.
- A run that repeats after a successful one fails without `Overwrite`, because the file exists. Set `Overwrite` when the
  step has to be safe to retry.

## 7. Upload a file

`Http/Upload` sends a file of the worker as the body of one request. For a multipart form, use a file part of `Http/Send`.

```csharp
HttpResultV1 sent = await http.UploadV1Async(
    new HttpUploadRequestV1("crm", "v1/files/report.csv", "/srv/uploads/report.csv"));
```

| Member | Meaning |
|---|---|
| `Connection`, `Path` | The `http` connection, and the path below its address. |
| `LocalPath` | The absolute path of an existing file below `AllowedRoots`. |
| `Method` | `PUT` by default. |
| `Query`, `Headers` | As in `Http/Send`. |
| `ContentType` | `application/octet-stream` by default. |
| `Timeout`, `IdempotencyKey`, `FailOnError` | As in `Http/Send`. |

The result is an `HttpResultV1`, handled as for [`Http/Send`](#3-the-answer): the answer is limited by `MaxInlineBytes`
and by the connection. The history keeps the input, with the path, and the answer, not the content of the file.

- A connection with authentication (`Auth:Kind`) keeps the body in memory, so an upload through it is limited to 4 MiB. A
  larger file fails the step and nothing is sent.
- The `Retry:AttemptTimeout` of the connection, 30 seconds by default, covers the sending of the file. `Timeout` does not
  raise it, so raise it on the connection for large or slow uploads.
- The connection repeats an upload only with an `IdempotencyKey`, and only for a file of up to 4 MiB. A workflow retry
  reads the file and sends it again.
- A refused path, a missing file, an unreachable service and, with `FailOnError`, a status outside 2xx fail the step.

## 8. GraphQL

`Http/GraphQL` posts one query or mutation as JSON.

```csharp
HttpGraphQLResultV1 order = await http.GraphQLV1Async(new HttpGraphQLRequestV1(
    "shop",
    "query Order($id: ID!) { order(id: $id) { total } }",
    new JsonObject { ["id"] = "42" },
    Path: "graphql"));
```

| Member | Meaning |
|---|---|
| `Connection`, `Path` | The `http` connection, and the path below its address, empty by default. |
| `Query` | The GraphQL document. |
| `Variables` | A `JsonObject` with the values of the variables. |
| `OperationName` | Needed when the document holds more than one operation. |
| `Headers` | As in `Http/Send`. |
| `Timeout`, `IdempotencyKey`, `MaxResponseBytes` | As in `Http/Send`. |
| `AllowErrors` | `false` by default: an answer with errors fails the step. |

The result, `HttpGraphQLResultV1`, holds `StatusCode`, `Headers`, `Data` and `Errors`. Each error has a `Message`, and
`Path` and `Extensions` when the service sends them. With `AllowErrors`, check `Errors` in the workflow, since `Data` can be
incomplete or `null`.

The step fails when:

- the answer holds errors and `AllowErrors` is not set, whatever the status. The failure gives their number and the first
  message, cut to 500 characters.
- the status is outside 2xx and the answer holds no GraphQL errors, or the status is 401 or 403.
- the answer is not a GraphQL answer, even with `AllowErrors`. JSON nested about 60 levels deep counts as that.
- the body is larger than `MaxInlineBytes` or the limit of the connection.
- the answer holds more than 1,000 errors, also with `AllowErrors`.

A request is a `POST`, so the connection repeats it, a query too, only with an `IdempotencyKey` (and once after a 401 with
new credentials). A workflow retry sends it again either way. The history keeps the document, the variables, the data and
the errors.

## 9. SOAP

`Http/Soap` builds a SOAP envelope around your XML, posts it and returns what is inside the reply's body.

```csharp
HttpSoapResultV1 reply = await http.SoapV1Async(new HttpSoapRequestV1(
    "erp",
    "services/orders",
    "<m:Get xmlns:m=\"urn:orders\"><m:Id>42</m:Id></m:Get>",
    Action: "urn:orders/get"));
```

| Member | Meaning |
|---|---|
| `Connection`, `Path` | The `http` connection, and the path below its address. |
| `Body` | The XML elements for the SOAP body. |
| `SoapHeader` | The XML elements for the SOAP header, optional. |
| `Action` | The SOAP action, printable ASCII without `"` and `\`. |
| `Version` | `Soap11` (default) or `Soap12`. |
| `Headers` | As in `Http/Send`; `SOAPAction` is refused, since `Action` sets it. |
| `Timeout`, `IdempotencyKey`, `MaxResponseBytes` | As in `Http/Send`. |
| `FailOnError` | `true` by default: a fault or a status outside 2xx fails the step. |

`Body` and `SoapHeader` are one or more elements, each declaring the namespaces it uses. Text outside an element is
refused.

The result, `HttpSoapResultV1`, holds `StatusCode`, `Headers`, `Body` and `Fault`. `Body` is the XML inside the SOAP body,
with the namespace declarations it needs, or `null` when there is none. With `FailOnError = false`, a fault arrives as
`Fault`, with `Code`, `Reason`, `Role` and `Detail`, and an error status without an envelope gives the status and headers
only. An empty 2xx answer is a success without a body.

### 9.1 Limits and failures

| Limit | Value |
|---|---|
| `Body` and `SoapHeader` together | `MaxInlineBytes`, in UTF-8 bytes |
| Reply | `MaxInlineBytes` and the limit of the connection |
| XML returned | `MaxInlineBytes` characters |
| Nesting, in the input and the reply | 64 elements |
| Namespace declarations around the returned elements | 64 |

A document type definition is refused in the input and the reply, and no external resource is read. Input that breaks
these rules fails the step before anything is sent. The step also fails for a 2xx answer that is not a readable SOAP
envelope, even with `FailOnError = false`, and for a reply that quotes a secret of the connection in an element, attribute
or namespace name. The failure for a fault holds its code and reason, each cut to 500 characters.

WSDL, MTOM and WS-Security are not supported.

### 9.2 Retries and history

The connection repeats a call only with an `IdempotencyKey` (and once after a 401 with new credentials). A workflow retry
calls the service again, so make sure the operation can be repeated. The history keeps the XML you pass and the XML that
comes back, so put no password into either header or body.

