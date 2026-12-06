# GoldBull.DTFx.Activities.Http

Lets a Durable Task Framework orchestration call a JSON REST API through ready-made GET, POST, PUT, PATCH and DELETE
activities. A request can carry a JMESPath expression, so only the part of the response you need is stored in the
orchestration history.

## Install

```bash
dotnet add package GoldBull.DTFx.Activities.Http
```

## Usage

The service key is required. It names both the activities and, by default, the `HttpClient` they use.

```csharp
using GoldBull.DTFx.Activities.Http;
using Microsoft.Extensions.DependencyInjection;

services.AddHttpClient("crm", client => client.BaseAddress = new Uri("https://api.example.com/"));
services.AddDurableTaskWorker(worker => worker.AddJsonHttpActivities("crm"));
```

Then, inside an orchestration:

```csharp
IJsonHttpActivities http = context.CreateClient<IJsonHttpActivities>("crm");
JsonHttpResponseV1 response = await http
    .GetV1Async(new JsonHttpRequestV1("customers/42", PathExpression: "name"))
    .ConfigureAwait(true);

if (response.IsSuccessCode())
{
    // response.Content is a Newtonsoft JToken
}
```

`JsonHttpRequestV1` also takes `Body`, `Query` and `Headers`. Register several keys to talk to several APIs. The JMESPath expression is evaluated with the JMESPath engine of the container (`AddJmesPath`, which the registration adds), so a function you register with `AddJmesPathFunction` applies there too; see the [JSON guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/json.md).

Headers and the request body are activity input, so they are stored in the orchestration history. Add credentials on
the `HttpClient` (for example with `AddOAuth2TokenHandler` from `GoldBull.Http`) and not in the request.

## What you also need

- `GoldBull.DTFx.Core`, `GoldBull.Http` and `GoldBull.Json` (installed with this package).
- An `LLL.DurableTask` backend for the worker.

## Documentation

- [DTFx overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/index.md)
- [Authoring guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/authoring.md)
