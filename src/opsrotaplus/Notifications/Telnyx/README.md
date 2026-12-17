# GoldBull.OpsRotaPlus.Notifications.Telnyx

On-call SMS and voice alerts through Telnyx. It implements `IOpsRotaPlusSmsNotificationService`,
`IOpsRotaPlusSmsStatusService` (both on the Messaging API) and `IOpsRotaPlusPhoneCallNotificationService` (Call Control
API).

**A phone call needs a webhook of yours.** This package only dials. The message travels as the call's Base64
`client_state`, and your endpoint at `WebhookUrl` must read it on `call.answered` and send the speak command.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Telnyx
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusTelnyxOptions>(options =>
{
    options.ApiKey = builder.Configuration["Telnyx:ApiKey"];
    options.ConnectionId = builder.Configuration["Telnyx:ConnectionId"];
    options.FromPhoneNumber = "+14155550100";
    options.WebhookUrl = "https://alerts.example.com/telnyx/events";
});
builder.Services.AddOpsRotaPlusTelnyx();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? callControlId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All four options are required.

- `GetPhoneCallStatusAsync` can only answer `InProgress` while the call is up and `Unknown` afterwards. Take the
  outcome of a call from your webhook events.
- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Telnyx account with a number, a Call Control connection and a public webhook endpoint.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
