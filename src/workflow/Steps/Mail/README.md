# GoldBull.Workflow.Steps.Mail

Ready-made workflow steps for email: send a message through SMTP, with copies, blind copies and attachments, and render
a message as plain text (for an audit record or a preview).

The package sends with `System.Net.Mail.SmtpClient`.
[GoldBull.Workflow.Steps.Mail.MailKit](https://saileshbellamkonda.github.io/dotnet-projects/workflow/mail.html) sends
the same steps through MailKit, can sign in with OAuth2 and adds steps that work on a mailbox over IMAP.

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
    settings.AllowedRoots.Add("/srv/invoices");
});
builder.Services.AddWorkflowWorker(worker => worker.AddSmtpEmailSteps());

// Inside a workflow:
IEmailSteps mail = context.CreateClient<IEmailSteps>();
EmailNotificationResultV2 sent = await mail.SendEmailV2Async(new EmailNotificationDataV2(
    From: "workflows@example.com",
    To: ["ada@example.com"],
    Subject: "Your invoice",
    Body: "The invoice is attached.",
    Attachments: [new EmailAttachmentV1(LocalPath: "/srv/invoices/42.pdf", ContentType: "application/pdf")]));
```

- `Host` is required. `Port` defaults to `25` and `UseSSL` to `false`.
- `UseSSL = true` requires `STARTTLS`. A port that expects TLS from the first byte (465) is not supported.
- A credential requires `UseSSL = true`, so that it is never sent in clear text.
- Without a `Credential` the sender signs in with the Windows credentials of the process on Windows, and does not sign
  in elsewhere. The MailKit sender never uses the Windows credentials.
- An attachment file has to lie below `AllowedRoots`. All attachments of a message together are limited by
  `MaxAttachmentBytes` (10 MiB).
- A step that is retried sends the message again.
- With `AddSmtpEmailSteps("TenantA")`, configure the settings under that name and call
  `context.CreateClient<IEmailSteps>("TenantA")`.
- A service key takes this sender or `AddMailKitEmailSteps`; registering both under one key throws.
- Give every worker of a hub the same registrations, settings and attachment files.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- An SMTP server.

## Documentation

[Sending and reading mail](https://saileshbellamkonda.github.io/dotnet-projects/workflow/mail.html)
