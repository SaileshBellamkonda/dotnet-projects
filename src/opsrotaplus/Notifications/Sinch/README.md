# GoldBull.OpsRotaPlus.Notifications.Sinch

On-call SMS and voice alerts through Sinch. It implements `IOpsRotaPlusSmsNotificationService`,
`IOpsRotaPlusSmsStatusService` (both on SMS batches) and `IOpsRotaPlusPhoneCallNotificationService` (text-to-speech
callout, with no callback endpoint of your own).

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Sinch
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusSinchOptions>(options =>
{
    options.ProjectId = builder.Configuration["Sinch:ProjectId"];
    options.KeyId = builder.Configuration["Sinch:KeyId"];
    options.KeySecret = builder.Configuration["Sinch:KeySecret"];
    options.ApplicationKey = builder.Configuration["Sinch:ApplicationKey"];
    options.ApplicationSecret = builder.Configuration["Sinch:ApplicationSecret"];
    options.FromPhoneNumber = "+14155550100";
});
builder.Services.AddOpsRotaPlusSinch();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? callId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All six options are required. SMS uses the project id and access key; voice uses the application key and secret.

- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.
- The id returned by `SendSmsAsync` is the batch id, which `IOpsRotaPlusSmsStatusService.GetSmsStatusAsync` accepts.
- Failures are thrown to the caller.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Sinch account with an SMS-capable number and a voice application.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
