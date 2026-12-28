# GoldBull.Workflow.Steps.Mail.MailKit

The email workflow steps of `GoldBull.Workflow.Steps.Mail`, sent through [MailKit](https://www.nuget.org/packages/MailKit)
instead of `System.Net.Mail.SmtpClient`. The step names, the requests and the settings are the same, so no workflow
changes.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Mail.MailKit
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
builder.Services.AddWorkflowWorker(worker => worker.AddMailKitEmailSteps());
```

A service key takes this sender or `AddSmtpEmailSteps`; registering both under one key throws.

## Signing in with OAuth2

Name a connection with `Auth:Kind` `OAuth2` to sign in with its access token (`XOAUTH2`) instead of a password:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<MailKitEmailOptions>(options =>
{
    options.OAuth2Connection = "mail";
    options.UserName = "workflows@example.com";
});
```

`UseSSL` has to be `true` and `Credential` left out; the host does not start otherwise. A token the server refuses is
replaced once.

## Where it differs from the SmtpClient sender

- Without a `Credential` it sends without signing in. The `SmtpClient` sender signs in with the Windows credentials of
  the process on Windows.
- With a `Credential` and a server that offers no authentication the send fails.
- When the server refuses one recipient, nobody receives the message. The `SmtpClient` sender delivers to the others and
  then fails the step.
- An address that is in several of `To`, `Cc` and `Bcc` is named once to the server.
- The revocation of the server certificate is checked.

## Documentation

[Step libraries: Mail](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#4-mail)
