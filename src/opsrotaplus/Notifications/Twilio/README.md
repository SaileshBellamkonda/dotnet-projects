# GoldBull.OpsRotaPlus.Notifications.Twilio

On-call SMS and voice alerts through Twilio. It implements `IOpsRotaPlusSmsNotificationService`,
`IOpsRotaPlusSmsStatusService` and `IOpsRotaPlusPhoneCallNotificationService`; a phone call reads the message out with
inline TwiML, so no callback endpoint of your own is needed.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Twilio
```

## Registration and use

Set the options and register the services; the adapter builds the Twilio client from them:

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusTwilioOptions>(options =>
{
    options.AccountSid = builder.Configuration["Twilio:AccountSid"];
    options.AuthToken = builder.Configuration["Twilio:AuthToken"];
    options.FromPhoneNumber = "+14155550100";
});
builder.Services.AddOpsRotaPlusTwilio();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? callId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All three options are required. To use a Twilio client of your own, register an `ITwilioRestClient` under a key and
pass that key as `twilioServiceKey`; only `FromPhoneNumber` is then required.

- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.
- The send methods return `null` when Twilio reports the message or call as failed or canceled.
- `IOpsRotaPlusSmsStatusService.GetSmsStatusAsync` and `GetPhoneCallStatusAsync` query the current status by id.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Twilio account and a Twilio number to send from.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
