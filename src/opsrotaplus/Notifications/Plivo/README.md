# GoldBull.OpsRotaPlus.Notifications.Plivo

On-call SMS and voice alerts through Plivo. It implements `IOpsRotaPlusSmsNotificationService`,
`IOpsRotaPlusSmsStatusService` and `IOpsRotaPlusPhoneCallNotificationService`. For a call, an endpoint that you host
tells Plivo what to say.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Plivo
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusPlivoOptions>(options =>
{
    options.AuthId = builder.Configuration["Plivo:AuthId"];
    options.AuthToken = builder.Configuration["Plivo:AuthToken"];
    options.FromPhoneNumber = "+14155550100";
    options.AnswerUrl = "https://alerts.example.com/plivo/answer";
});
builder.Services.AddOpsRotaPlusPlivo();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? requestId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All four options are required.

- When a call is answered, Plivo sends a GET to `AnswerUrl` with the message in the `text` query parameter. Your
  endpoint must return the Plivo XML that speaks it.
- `MakePhoneCallAsync` returns Plivo's request id, not the id of the call. It is not guaranteed to work with
  `GetPhoneCallStatusAsync`, which needs the call id that Plivo sends to your callback URLs.
- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Plivo account and number, and a public HTTPS endpoint for the answer URL.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
