# GoldBull.OpsRotaPlus.Notifications.AzureNotificationHubs

Push notifications for on-call alerts through Azure Notification Hubs. It implements
`IOpsRotaPlusPushNotificationService` by sending a template notification to the devices registered with one tag.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.AzureNotificationHubs
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusAzureNotificationHubsOptions>(options =>
{
    options.ConnectionString = builder.Configuration["NotificationHubs:ConnectionString"];
    options.HubName = "on-call";
});
builder.Services.AddOpsRotaPlusAzureNotificationHubs();

// In a service that receives IOpsRotaPlusPushNotificationService as "push":
bool accepted = await push.SendPushNotificationAsync("user:ada", "Disk full on db-01");
```

Both options are required, and a host does not start without them.

- `recipientId` must be a single tag. Tag expressions (`|`, `&`, `!`, parentheses) and whitespace are rejected.
- The message is sent as the template property `message`, so device registrations need a template that uses it.
- Failures are thrown to the caller.

To use several configurations, pass a service key to `AddOpsRotaPlusAzureNotificationHubs` and configure the options
under the same name.

## Works with

- An Azure Notification Hubs hub, with your app's devices registered and tagged.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
