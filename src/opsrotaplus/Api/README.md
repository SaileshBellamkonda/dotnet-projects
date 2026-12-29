# GoldBull.OpsRotaPlus.Api

The OpsRotaPlus REST API as a library: users, groups, assignment groups, shifts, escalation levels, automation rules,
SLA targets, on-call, alerts and single use acknowledge links, under `/opsrotaplus/v1`. It has no composition root and
chooses no store: the host registers authentication, the store and the alert service.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Api
```

## Usage

```csharp
using GoldBull.OpsRotaPlus.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = "https://login.example.com";
        options.Audience = "opsrotaplus";
    });
builder.Services.AddOpsRotaPlusApi(new OpsRotaPlusApiOptions { UserClaimType = "sub" });
// Register IOpsRotaPlusDataOperations, IOpsRotaPlusSlaStore, IOpsRotaPlusAlertService, IOpsRotaPlusAlertQueries and
// IOpsRotaPlusAcknowledgeTokenStore, for example with the PostgreSQL store and the workflow package.

WebApplication app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapOpsRotaPlusApi();
```

## Rights

| Policy | Allows |
|--------|--------|
| `opsrotaplus.read` | reading users, groups, shifts, levels, SLA targets, on-call, alerts and the OpenAPI document |
| `opsrotaplus.respond` | opening, acknowledging, resolving and reassigning alerts, refreshing a deadline |
| `opsrotaplus.manage` | changing groups, shifts, escalation levels and SLA targets, linking a ticket |
| `opsrotaplus.admin` | changing users; everything about automation rules, reading them included |

Each policy requires an authenticated caller with the scope of its name. Add a policy of that name to replace it. One
set of rights serves every team: who may manage may manage every group.

The claim `UserClaimType` (`sub` by default) must hold the `UserId` of the caller. It is the audit actor of every change
and the actor of alert changes, and a change by a token without it is refused.

## Acknowledge link

`GET /opsrotaplus/v1/ack/{token}` shows a confirmation and changes nothing, `POST` acknowledges. Both are anonymous and
limited per client address (an IPv6 /64 counts as one) and in total. The link of a user who is missing or inactive
answers 404, like any link that cannot acknowledge.

The token is in the path, so the host has to keep it out of logs:

- Set `Microsoft.AspNetCore.Hosting.Diagnostics` and `Microsoft.AspNetCore.Routing` to `Warning` or higher, and do not
  turn on HTTP logging for this route. Log scopes carry the request path too: leave `IncludeScopes` off or filter it.
- Behind a proxy, configure forwarded headers, or every caller shares the proxy's limit. Keep the path out of the
  proxy's access log.

The route replaces the path tags of the request activity (`url.path`, `url.full` and the older names) with the route
template.

## Documentation

[OpsRotaPlus on-call service](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/service.html)
