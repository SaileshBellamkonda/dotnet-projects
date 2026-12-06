# GoldBull.OpsRotaPlus.Notifications.Slack

Posts on-call alerts to Slack channels. It implements `IOpsRotaPlusSlackNotificationService` by calling the Web API
method `chat.postMessage` over HTTP, with no Slack SDK.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Slack
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusSlackOptions>(options =>
    options.BotToken = builder.Configuration["Slack:BotToken"]);
builder.Services.AddOpsRotaPlusSlack();

// In a service that receives IOpsRotaPlusSlackNotificationService as "slack":
bool posted = await slack.SendSlackMessageAsync("C0123456789", "Disk full on db-01");
```

`BotToken` is required. The method returns `false` when Slack answers with `ok: false` (for example when the bot is not
in the channel). Transport failures and HTTP error statuses are thrown.

To post to several workspaces, pass a service key to `AddOpsRotaPlusSlack` and configure the options under the same
name.

## Works with

- A Slack app with a bot token that has the `chat:write` scope, added to the channels it posts to.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
