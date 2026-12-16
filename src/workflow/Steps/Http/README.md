# GoldBull.Workflow.Steps.Http

Ready-made workflow steps that call JSON HTTP APIs with `GET`, `POST`, `PUT`, `PATCH` and `DELETE`, and can pick one
value out of the response with a JMESPath expression.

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
`Options` and `Timeout` properties control error handling and duration. The JMESPath expression is evaluated with the JMESPath engine of the container (`AddJmesPath`, which the registration adds), so a function you register with `AddJmesPathFunction` applies there too; see the [JSON guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/json.md).

- `Path` is appended to the base address and cannot leave it: a scheme, a leading `//` or a `.` or `..` segment fails the step.
- Put query parameters in `Query`, not in `Path`.
- Requests and responses are recorded in the workflow history, so avoid passing secrets as step input.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.

## Documentation

[Step libraries: Http](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/step-libraries.md#3-http)
