# GoldBull.OpsRotaPlus.Api.Client

A typed .NET client for the OpsRotaPlus REST API, built on Refit, with the request and response records and the names of
the authorization policies. It does not depend on the rest of the product.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Api.Client
```

## Usage

```csharp
using GoldBull.OpsRotaPlus.Api.Client;
using Refit;

builder.Services.AddTransient<MyCredentialHandler>();
builder.Services
    .AddOpsRotaPlusApiClient(new Uri("https://rota.example.com"))
    .AddHttpMessageHandler<MyCredentialHandler>(); // your DelegatingHandler that adds the bearer token

// In a service that receives IOpsRotaPlusApiClient as "client":
ApiResponse<AlertPageResponse> open = await client.ListAlertsAsync(status: ["Open"]);
if (open.IsSuccessStatusCode)
{
    foreach (AlertResponse alert in open.Content!.Alerts)
    {
        Console.WriteLine($"{alert.Severity} {alert.DedupKey}");
    }
}
```

- No authentication is added for you.
- A refused or failed request is a response with its status code, not an exception.
- Without a host's container, `OpsRotaPlusApiClientFactory.Create(httpClient)` makes a client over your own `HttpClient`.

## Documentation

[Calling the API](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/alert-sources.html#calling-the-api)
