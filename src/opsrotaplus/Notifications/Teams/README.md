# GoldBull.OpsRotaPlus.Notifications.Teams

Posts on-call alerts to Microsoft Teams channels through Power Automate "Workflows" webhooks. It implements
`IOpsRotaPlusTeamsNotificationService` with a plain HTTP POST of `{"text": "..."}`, without the Graph API.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Teams
```

## Registration and use

You map your own channel names to webhook URLs:

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusTeamsOptions>(options =>
    options.ChannelWebhookUrls = new Dictionary<string, string>
    {
        ["network"] = builder.Configuration["Teams:NetworkWebhookUrl"]!,
    });
builder.Services.AddOpsRotaPlusTeams();

// In a service that receives IOpsRotaPlusTeamsNotificationService as "teams":
await teams.SendTeamsMessageAsync("network", "Disk full on db-01");
```

`ChannelWebhookUrls` is required. The first argument of `SendTeamsMessageAsync` is a key of that dictionary. A channel
with no entry, a rejected request or an unreachable webhook throws.

A webhook URL carries a secret, so keep it in your secret store. The registration turns off the HTTP client's request
logging for that reason.

## Works with

- A Teams "Workflows" webhook for each channel, whose trigger accepts the simple text body above.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
