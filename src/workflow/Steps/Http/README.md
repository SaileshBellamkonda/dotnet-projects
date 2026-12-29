# GoldBull.Workflow.Steps.Http

Ready-made workflow steps that call HTTP APIs. `Http/Send`, `Http/Download`, `Http/Upload`, `Http/GraphQL` and
`Http/Soap` work through a named connection. The `JsonHttp*` steps call JSON APIs with `GET`, `POST`, `PUT`, `PATCH` and
`DELETE`, and can pick one value out of the response with a JMESPath expression.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Http
```

## Usage

Each API is registered under a key. The key names the `HttpClient`, so set its base address under the same name:

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Http;

builder.Services.AddHttpClient("orders-api", client => client.BaseAddress = new Uri("https://orders.example.com/"));
builder.Services.AddWorkflowWorker(worker => worker.AddJsonHttpSteps("orders-api"));

// Inside a workflow, pass the same key:
IJsonHttpSteps http = context.CreateClient<IJsonHttpSteps>("orders-api");
JsonHttpResponseV1 response = await http.GetV1Async(new JsonHttpRequestV1(Path: "v1/orders/42"));
bool found = response.IsSuccessCode();
```

`JsonHttpRequestV1` takes `Path`, and optionally `PathExpression` (JMESPath), `Body`, `Query` and `Headers`; the
`Options` and `Timeout` properties control error handling and duration. The JMESPath expression is evaluated with the JMESPath engine of the container (`AddJmesPath`, which the registration adds), so a function you register with `AddJmesPathFunction` applies there too; see the [JSON guide](https://saileshbellamkonda.github.io/dotnet-projects/json/index.html).

- `Path` is appended to the base address and cannot leave it: a scheme, a leading `//` or a `.` or `..` segment fails the step.
- Put query parameters in `Query`, not in `Path`.
- Requests and responses are recorded in the workflow history, so avoid passing secrets as step input.

## Http/Send

The connection holds the address and the credentials, so a workflow passes only its name and a path below the address:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddHttpSteps("api"));
builder.Services.Configure<HttpStepOptions>("api", options => options.AllowedRoots.Add("/srv/uploads"));

// Inside a workflow:
IHttpSteps http = context.CreateClient<IHttpSteps>("api");
HttpResultV1 result = await http.SendV1Async(
    new HttpSendRequestV1("crm", "POST", "v1/orders", Body: new HttpBodyV1(Json: order)) { IdempotencyKey = key });
```

- The host does not start without the connection services.
- `Path` cannot leave the address of the connection: a full address, a leading `//` or a `.` or `..` segment is refused.
- `Headers` refuses the common credential headers (such as `Authorization`, `Cookie` and `X-Api-Key`), the headers of the
  HTTP connection and every `Content-` header. The guide lists them. A credential under another name is not recognized.
- The connection may repeat `GET` and other safe requests, and a write only when it has an `IdempotencyKey`. A workflow
  retry sends the request again either way.
- A status outside 2xx fails the step unless `FailOnError` is `false`. A failure holds the status, never the body.
- A body above `HttpStepOptions.MaxInlineBytes` (256 KiB) fails the step. This holds for the answers of `Http/Upload`,
  `Http/GraphQL` and `Http/Soap` too.
- A file part is read only from below `HttpStepOptions.AllowedRoots`.
- Secrets of the connection that the service sends back are replaced with `[redacted]`, and response headers that carry
  credentials or cookies are left out.

## Http/Download and Http/Upload

Both move a file without holding it in memory, to or from a path below `HttpStepOptions.AllowedRoots`:

```csharp
HttpDownloadResultV1 report = await http.DownloadV1Async(
    new HttpDownloadRequestV1("crm", "v1/reports/7", "/srv/uploads/report.csv") { Overwrite = true });
HttpResultV1 sent = await http.UploadV1Async(new HttpUploadRequestV1("crm", "v1/files/report.csv", report.LocalPath));
```

- A download is limited to the `MaxResponseBytes` of the connection, 1 MiB by default. The request can only lower it.
- A download with a status outside 2xx fails and writes nothing. A failed download leaves an existing file as it was.
- Without `Overwrite`, a download that runs again after it succeeded fails because the file exists.
- Reading the body of a download has a time limit of its own (`Timeout`, else that of the connection), which starts after
  the headers. A download can therefore take up to twice that time.
- An upload through a connection with authentication is limited to 4 MiB.
- The `Retry:AttemptTimeout` of the connection (30 seconds by default) covers the sending of an upload, and the request
  `Timeout` does not raise it.

## Http/GraphQL

```csharp
HttpGraphQLResultV1 order = await http.GraphQLV1Async(new HttpGraphQLRequestV1(
    "shop", "query Order($id: ID!) { order(id: $id) { total } }", new JsonObject { ["id"] = "42" }, Path: "graphql"));
```

- The result holds `Data` and `Errors`. Errors fail the step unless `AllowErrors` is set; the failure holds their number
  and the start of the first message.
- A status outside 2xx without GraphQL errors fails the step, as does `401` or `403` in any case.
- A mutation is repeated by the connection only when it has an `IdempotencyKey`. A workflow retry sends it again either way.

## Http/Soap

```csharp
HttpSoapResultV1 reply = await http.SoapV1Async(new HttpSoapRequestV1(
    "erp", "services/orders", "<m:Get xmlns:m=\"urn:orders\"><m:Id>42</m:Id></m:Get>", Action: "urn:orders/get")
{
    FailOnError = false,
});
```

- `Version` selects SOAP 1.1 (the default) or 1.2. `Body` and `SoapHeader` are XML elements that declare the namespaces
  they use. Together they take up to `HttpStepOptions.MaxInlineBytes`.
- `Body` of the result is the XML inside the SOAP body, with the namespace declarations it needs.
- A fault or a status outside 2xx fails the step unless `FailOnError` is `false`; the result then holds `Fault`.
- A document type definition is refused in the request and in the reply, and nothing outside the text is read. XML nested
  more than 64 elements deep is refused too.
- A reply that quotes a secret of the connection in an element, attribute or namespace name fails the step.
- A retry calls the service again, so make sure the operation can be repeated or give it an `IdempotencyKey`.
- WSDL, MTOM and WS-Security are not supported. The input is kept in the history, so put no password into the XML.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- `GoldBull.Connections` for the `Http/*` steps.

## Documentation

[HTTP requests from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/http.html) and
[Step libraries: Http](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#3-http)
