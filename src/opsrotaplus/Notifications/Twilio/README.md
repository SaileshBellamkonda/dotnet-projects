# GoldBull.OpsRotaPlus.Notifications.Twilio

On-call SMS and voice alerts through Twilio. It implements `IOpsRotaPlusSmsNotificationService` and
`IOpsRotaPlusPhoneCallNotificationService`; a phone call reads the message out with inline TwiML, so no callback
endpoint of your own is needed.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Twilio
```

## Registration and use

Register the Twilio client yourself (`ITwilioRestClient`), then the services:

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;
using Twilio.Clients;

string accountSid = builder.Configuration["Twilio:AccountSid"]!;
string authToken = builder.Configuration["Twilio:AuthToken"]!;

builder.Services.AddSingleton<ITwilioRestClient>(new TwilioRestClient(accountSid, authToken));
builder.Services.Configure<OpsRotaPlusTwilioOptions>(options =>
{
    options.AccountSid = accountSid;
    options.AuthToken = authToken;
    options.FromPhoneNumber = "+14155550100";
});
builder.Services.AddOpsRotaPlusTwilio();

// In a service that receives both interfaces as "sms" and "calls":
string? smsId = await sms.SendSmsAsync("+14155550123", "Disk full on db-01");
string? callId = await calls.MakePhoneCallAsync("+14155550123", "Disk full on db 01");
```

All three options are required. The requests are made with the credentials of the registered client. Use the
`twilioServiceKey` argument to pick a keyed client.

- Numbers must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.
- The send methods return `null` when Twilio reports the message or call as failed or canceled.
- `GetSmsStatusAsync` and `GetPhoneCallStatusAsync` query the current status by id.

Without a service key, the first SMS provider and the first phone provider registered win.

## Works with

- A Twilio account and a Twilio number to send from.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
