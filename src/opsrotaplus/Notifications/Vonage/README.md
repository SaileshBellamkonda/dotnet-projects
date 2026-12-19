# GoldBull.OpsRotaPlus.Notifications.Vonage

On-call SMS and voice alerts through Vonage. It implements `IOpsRotaPlusSmsNotificationService` (Vonage SMS API) and
`IOpsRotaPlusPhoneCallNotificationService` (Voice API, with a text-to-speech action sent inline).

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Vonage
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusVonageOptions>(options =>
{
    options.ApiKey = builder.Configuration["Vonage:ApiKey"];
    options.ApiSecret = builder.Configuration["Vonage:ApiSecret"];
    options.ApplicationId = builder.Configuration["Vonage:ApplicationId"];
    options.ApplicationPrivateKey = builder.Configuration["Vonage:PrivateKey"];
    options.FromPhoneNumber = "+14155550100";
});
builder.Services.AddOpsRotaPlusVonage();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? callId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All five options are required. SMS uses the API key and secret; voice uses the application id and its private key.

- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.
- `SendSmsAsync` returns `null` when Vonage does not accept the message.
- Vonage registers no `IOpsRotaPlusSmsStatusService`: it reports SMS delivery only through its delivery-receipt
  webhook, so there is no status lookup to call. `GetPhoneCallStatusAsync` works.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Vonage account, a Vonage number, and a Vonage application with voice enabled.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
