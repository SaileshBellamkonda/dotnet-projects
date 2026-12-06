# GoldBull.DTFx.Activities.Mail

Lets a Durable Task Framework orchestration send email over SMTP, with plain-text or HTML bodies, and turn a message
into plain text.

## Install

```bash
dotnet add package GoldBull.DTFx.Activities.Mail
```

## Usage

```csharp
using System.Net;
using GoldBull.DTFx.Activities.Mail;
using Microsoft.Extensions.DependencyInjection;

services.Configure<SmtpSettings>(settings =>
{
    settings.Host = "smtp.example.com";
    settings.Port = 587;
    settings.UseSSL = true;
    settings.Credential = new NetworkCredential(userName, password);
});
services.AddDurableTaskWorker(worker => worker.AddSmtpEmailActivities());
```

Then, inside an orchestration:

```csharp
IEmailActivities email = context.CreateClient<IEmailActivities>();
await email.SendEmailV1Async(new EmailNotificationDataV1(
        "noreply@example.com",
        ["ops@example.com"],
        "Run finished",
        "<p>The run finished.</p>",
        IsBodyHtml: true))
    .ConfigureAwait(true);
```

`EmailDataToTextV1Async` returns the message as plain text. `EmailNotificationDataV1` also takes `Cc` and `ReplyTo`.

Settings that carry a credential require `UseSSL = true`, and `Host` must be set; the worker host fails at startup
otherwise. Pass a key to `AddSmtpEmailActivities(serviceKey)` and configure `SmtpSettings` under the same name to use
several SMTP servers.

## What you also need

- `GoldBull.DTFx.Core` (installed with this package).
- An SMTP server.
- An `LLL.DurableTask` backend for the worker.

## Documentation

- [DTFx overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/index.md)
- [Authoring guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/dtfx/authoring.md)
