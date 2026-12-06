# GoldBull.OpsRotaPlus.Notifications.Gmail

Sends on-call alert emails from a Google Workspace mailbox through the Gmail API. It implements
`IOpsRotaPlusEmailNotificationService` and authenticates with a service account that acts as the sender.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Gmail
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusGmailOptions>(options =>
{
    options.ServiceAccountEmail = "alerts@my-project.iam.gserviceaccount.com";
    options.PrivateKey = builder.Configuration["Gmail:PrivateKey"];
    options.SenderEmail = "oncall@example.com";
});
builder.Services.AddOpsRotaPlusGmail();

// In a service that receives IOpsRotaPlusEmailNotificationService as "email":
await email.SendEmailAsync("ada@example.com", "Disk full", "db-01 is at 98%.");
```

All three options are required. The body is sent as plain text. Failures are thrown to the caller.

Email has several providers. Without a service key the first registration wins, so pass a key to
`AddOpsRotaPlusGmail` (and configure the options under that name) to use more than one.

## Works with

- A Google Workspace domain with the Gmail API enabled, and a service account with domain-wide delegation for the
  `https://www.googleapis.com/auth/gmail.send` scope.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

This package is not marked as compatible with native AOT or trimming.

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
