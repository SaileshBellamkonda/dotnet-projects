# GoldBull.ServiceNow.Api.Client

A typed client for the ServiceNow Table, Import Set and Attachment REST APIs, for any .NET application. It reads
query results page by page for you and retries transient failures (429 and 5xx).

## Install

```bash
dotnet add package GoldBull.ServiceNow.Api.Client
```

## Usage

Configure an `HttpClient` with the address of your instance and its authentication, then register the client under a
key:

```csharp
using GoldBull.Http;
using GoldBull.ServiceNow.Api.Client;
using Microsoft.Extensions.DependencyInjection;

services.AddHttpClient("servicenow", client => client.BaseAddress = new Uri("https://example.service-now.com/"))
    .AddOAuth2TokenHandler("ServiceNow:OAuth2");
services.AddServiceNowTableApiClient("sn", "servicenow");

// later, from the service provider
IServiceNowTableApiClient tables = provider.GetRequiredKeyedService<IServiceNowTableApiClient>("sn");

await foreach (Dictionary<string, string> incident in tables.QueryAsync<Dictionary<string, string>>(
    "incident",
    new ServiceNowParmsExtended("active=true") { Fields = ["number", "short_description"], Limit = 100 }))
{
    Console.WriteLine(incident["number"]);
}
```

`QueryAsync` orders the records by `sys_created_on` and `number` and fetches page after page.

## What is there

- `AddServiceNowTableApiClient`, `AddServiceNowImportApiClient`, `AddServiceNowAttachmentApiClient`, and
  `AddServiceNowApiClient` for all three in one `IServiceNowApiClient`.
- `IServiceNowTableApiClient`: query, get, create, update, replace and delete records.
- `IServiceNowImportApiClient`: post to and read from import set staging tables.
- `IServiceNowAttachmentApiClient`: upload attachments.

The default serializer covers dictionaries and the types of this package. For record types of your own, pass your
`RefitSettings` to the registration.

## Metrics

The clients record on the meter `GoldBull.ServiceNow` (`ServiceNowTelemetry.METER_NAME`). Subscribe to it with
`AddMeter`.

| Instrument | Type | Tags |
|---|---|---|
| `servicenow.api.requests` | counter | `servicenow.method`, `servicenow.outcome` |
| `servicenow.api.retries` | counter | `servicenow.method` |
| `servicenow.api.duration` | histogram, ms, retries included | `servicenow.method`, `servicenow.outcome` |

A call counts once in `requests`, however often it was sent; its retries are counted apart in `retries`.
`servicenow.method` is the client method, such as `GetAsync`, or `other`. `servicenow.outcome` is `success`,
`client_error` (4xx), `server_error` (5xx) or `transport_error` (no response). A cancelled call, or one that
`HttpClient.Timeout` ends, is not counted in `requests` or `duration`. The instance, table, record id and URL are never
tags.

## What you also need

- A ServiceNow instance and an account or OAuth client for its REST API.
- `GoldBull.Http`, which provides the OAuth2 token handler, is installed with this package.
