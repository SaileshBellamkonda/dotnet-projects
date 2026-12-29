# GoldBull.Workflow.Steps.Mail.MailKit

Workflow steps for email built on [MailKit](https://www.nuget.org/packages/MailKit):

- the email steps of `GoldBull.Workflow.Steps.Mail`, with the same step names, requests and `SmtpSettings`, so no
  workflow changes
- signing in to the SMTP server with the OAuth2 access token of a connection
- the steps `Email/Search`, `Email/Read`, `Email/SaveAttachment` and `Email/Move`, which work on a mailbox over IMAP

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Mail.MailKit
```

OAuth2 and the mailbox steps use connections, so the host also needs `GoldBull.Connections`.

## Sending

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

`UseSSL = true` requires `STARTTLS`. A port that expects TLS from the first byte (465) is not supported.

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

`UseSSL` has to be `true`, `UserName` set and `Credential` left out; the host does not start otherwise. A token the
server refuses is replaced once.

## Where it differs from the SmtpClient sender

- Without a `Credential` it sends without signing in. The `SmtpClient` sender signs in with the Windows credentials of
  the process on Windows.
- With a `Credential` and a server that offers no authentication the send fails.
- When the server refuses one recipient, nobody receives the message. The `SmtpClient` sender delivers to the others and
  then fails the step.
- An address that is in several of `To`, `Cc` and `Bcc` is named once to the server. The `SmtpClient` sender names it
  once for each list.
- The revocation of the server certificate is checked.

## Working on a mailbox

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<MailKitMailboxOptions>(options => options.AllowedRoots.Add("/srv/orders"));
builder.Services.AddWorkflowWorker(worker => worker.AddMailKitMailboxSteps());
```

The server and the sign-in are a connection of type `imap`:

```json
{
  "Connections": {
    "orders-box": {
      "Type": "imap",
      "AllowedSteps": [ "Email/*" ],
      "Host": "imap.example.com",
      "Auth": { "UserName": "orders@example.com", "Password": "secret:file:imap/password" }
    }
  }
}
```

The mailbox steps are independent of the sender: they go with either one, or with none.

## Retries and workers

A send step that is retried sends the message again. Give every worker of a hub the same registrations, settings,
connections and folders, because a step can run on any of them.

## Documentation

[Sending and reading mail](https://saileshbellamkonda.github.io/dotnet-projects/workflow/mail.html)
