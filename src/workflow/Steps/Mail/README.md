# GoldBull.Workflow.Steps.Mail

Ready-made workflow steps for email: send a message through SMTP, and render the same message as plain text (for an
audit record or a preview).

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Mail
```

## Usage

```csharp
using System.Net;
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Mail;

builder.Services.Configure<SmtpSettings>(settings =>
{
    settings.Host = "smtp.example.com";
    settings.Port = 587;
    settings.UseSSL = true;
    settings.Credential = new NetworkCredential("workflows@example.com", builder.Configuration["Smtp:Password"]);
});
builder.Services.AddWorkflowWorker(worker => worker.AddSmtpEmailSteps());

// Inside a workflow:
IEmailSteps mail = context.CreateClient<IEmailSteps>();
await mail.SendEmailV1Async(new EmailNotificationDataV1(
    From: "workflows@example.com",
    To: ["ada@example.com"],
    Subject: "Order confirmed",
    Body: "Your order is confirmed."));
```

- `Host` is required. `Port` defaults to `25` and `UseSSL` to `false`.
- A credential requires `UseSSL = true`, so that it is never sent in clear text.
- `EmailNotificationDataV1` also takes `IsBodyHtml`, `Cc` and `ReplyTo`. `EmailDataToTextV1Async` turns HTML into text.
- With `AddSmtpEmailSteps("TenantA")`, configure the settings under that name and call
  `context.CreateClient<IEmailSteps>("TenantA")`.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- An SMTP server.

## Documentation

[Step libraries: Mail](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/workflow/step-libraries.md#4-mail)
