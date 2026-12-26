# GoldBull.Workflow.Steps.Http

Ready-made workflow steps that call HTTP APIs. `Http/Send` sends text, JSON, form or multipart requests through a named
connection. The `JsonHttp*` steps call JSON APIs with `GET`, `POST`, `PUT`, `PATCH` and `DELETE`, and can pick one value
out of the response with a JMESPath expression.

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
- A body above `HttpStepOptions.MaxInlineBytes` (256 KiB) fails the step.
- A file part is read only from below `HttpStepOptions.AllowedRoots`.
- Secrets of the connection that the service sends back are replaced with `[redacted]`, and response headers that carry
  credentials or cookies are left out.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- `GoldBull.Connections` for `Http/Send`.

## Documentation

[HTTP requests from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/http.html) and
[Step libraries: Http](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#3-http)
