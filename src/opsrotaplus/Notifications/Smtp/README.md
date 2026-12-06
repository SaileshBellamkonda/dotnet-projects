# GoldBull.OpsRotaPlus.Notifications.Smtp

Sends on-call alert emails through your own SMTP server or relay. It implements `IOpsRotaPlusEmailNotificationService`
on `System.Net.Mail.SmtpClient`, with no vendor SDK.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Smtp
```

## Registration and use

```csharp
using System.Net;
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.Configure<OpsRotaPlusSmtpOptions>(options =>
{
    options.Host = "smtp.example.com";
    options.FromAddress = "oncall@example.com";
    options.Credential = new NetworkCredential("oncall@example.com", builder.Configuration["Smtp:Password"]);
});
builder.Services.AddOpsRotaPlusSmtp();

// In a service that receives IOpsRotaPlusEmailNotificationService as "email":
await email.SendEmailAsync("ada@example.com", "Disk full", "db-01 is at 98%.");
```

| Option | Default | Notes |
|---|---|---|
| `Host` | required | |
| `Port` | `587` | |
| `UseSsl` | `true` | `SmtpClient` upgrades with STARTTLS, it does not do implicit TLS. |
| `Credential` | none | Without one, Windows default credentials are used on Windows. |
| `FromAddress` | required | |

The body is sent as plain text. Failures are thrown to the caller. Without a service key the first email provider
registered wins; pass a key to `AddOpsRotaPlusSmtp` to use more than one.

## Works with

- An SMTP server that accepts your sender.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
