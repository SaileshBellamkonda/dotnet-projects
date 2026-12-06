# GoldBull.OpsRotaPlus.Notifications.Outlook

Sends on-call alert emails from a Microsoft 365 mailbox through Microsoft Graph. It implements
`IOpsRotaPlusEmailNotificationService` with app-only (client secret) authentication.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Outlook
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusOutlookOptions>(options =>
{
    options.TenantId = builder.Configuration["Outlook:TenantId"];
    options.ClientId = builder.Configuration["Outlook:ClientId"];
    options.ClientSecret = builder.Configuration["Outlook:ClientSecret"];
    options.SenderUserPrincipalName = "oncall@example.com";
});
builder.Services.AddOpsRotaPlusOutlook();

// In a service that receives IOpsRotaPlusEmailNotificationService as "email":
await email.SendEmailAsync("ada@example.com", "Disk full", "db-01 is at 98%.");
```

All four options are required. The body is sent as plain text and the message is not saved to Sent Items. Failures are
thrown to the caller.

Email has several providers. Without a service key the first registration wins, so pass a key to
`AddOpsRotaPlusOutlook` (and configure the options under that name) to use more than one.

## Works with

- A Microsoft Entra ID app registration with the Microsoft Graph application permission `Mail.Send`, and a mailbox for
  the sender.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
