# Sending and reading mail from a workflow

The email steps send messages through an SMTP server, and the mailbox steps find, read, save and move messages over
IMAP. Which sender you register decides how the worker signs in; the workflows stay the same.

## 1. Packages

| Package | Gives |
|---|---|
| `GoldBull.Workflow.Steps.Mail` | `IEmailSteps` and the sender on `System.Net.Mail.SmtpClient` |
| `GoldBull.Workflow.Steps.Mail.MailKit` | The sender on MailKit with OAuth2, and `IMailboxSteps` |
| `GoldBull.Connections` | [Connections](connections.md), for OAuth2 and for the mailbox steps |

## 2. Register a sender

```csharp
builder.Services.Configure<SmtpSettings>(settings =>
{
    settings.Host = "smtp.example.com";
    settings.Port = 587;
    settings.UseSSL = true;
    settings.Credential = new NetworkCredential("workflows@example.com", builder.Configuration["Smtp:Password"]);
    settings.AllowedRoots.Add("/srv/invoices");
});

// One of the two:
builder.Services.AddWorkflowWorker(worker => worker.AddSmtpEmailSteps());
// builder.Services.AddWorkflowWorker(worker => worker.AddMailKitEmailSteps());
```

Both senders register the same steps and read the same `SmtpSettings`. A service key takes one of them: the second
registration under a key throws an `InvalidOperationException`. Different keys can use different senders.

| Setting of `SmtpSettings` | Default | Meaning |
|---|---|---|
| `Host` | none | The SMTP server, required |
| `Port` | `25` | The port |
| `UseSSL` | `false` | Require `STARTTLS` |
| `Credential` | none | User name and password, only with `UseSSL` |
| `SendTimeout` | none | How long one send may take |
| `AllowedRoots` | none | Absolute folders that attachment files are read from |
| `MaxAttachmentBytes` | 10 MiB | All attachments of one message together |

The host does not start without a `Host`, with a credential while `UseSSL` is `false`, or with a relative folder in
`AllowedRoots`.

With `AddSmtpEmailSteps("TenantA")`, configure the settings under the name `TenantA` and call
`context.CreateClient<IEmailSteps>("TenantA")`.

**Give every worker of a hub the same registrations, settings, connections and files.** A step runs on any of them.

## 3. Encryption and signing in

With `UseSSL = true` both senders require `STARTTLS`: a server that does not offer it gets no message and no
credential. With `false` the connection is not encrypted. A port that expects TLS from the first byte, usually 465, is
not supported; use the submission port, usually 587. The certificate of the server has to be trusted.

| Settings | `SmtpClient` sender | MailKit sender |
|---|---|---|
| `Credential` | Signs in with it | Signs in with it |
| No `Credential`, on Windows | Signs in as the Windows account of the process | Sends without signing in |
| No `Credential`, elsewhere | Sends without signing in | Sends without signing in |
| OAuth2 connection | ❌ Not supported | ✅ Supported |

### OAuth2

The MailKit sender can sign in with the access token of a [connection](connections.md) (`XOAUTH2`):

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<MailKitEmailOptions>(options =>
{
    options.OAuth2Connection = "mail";
    options.UserName = "workflows@example.com";
});
```

```json
{
  "Connections": {
    "mail": {
      "Type": "smtp",
      "AllowedSteps": [ "Email/SendNotification" ],
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.example.com/oauth2/token",
        "ClientId": "workflow-mail",
        "ClientSecret": "secret:file:mail/client-secret",
        "Scope": "mail.send"
      }
    }
  }
}
```

The token URL, the client and the scope come from your identity provider. The server itself is still `Host` and `Port`
of `SmtpSettings`.

- `UseSSL` has to be `true`, `UserName` set and `Credential` left out, and the connection services registered. Otherwise
  the host does not start.
- The step asks for the connection under its own name. `AllowedSteps` has to admit `Email/SendNotification`, or
  `TenantA/Email/SendNotification` under the service key `TenantA`.
- A token the server refuses is replaced once.
- With a keyed registration, configure `MailKitEmailOptions` under the same key.

## 4. Exchange Online

Microsoft is turning off Basic sign-in (user name and password) for SMTP AUTH client submission in Exchange Online. The
change begins rolling out toward the end of January 2027, and the rollout is gradual. A temporary exemption for up to 50
mailboxes, until 31 March 2027, is requested through a diagnostic in the Microsoft 365 admin center. Setting
`SmtpClientAuthenticationDisabled` to `false` does not exempt a mailbox. OAuth is the supported method.

Microsoft's posts do not fully agree on what stays possible after the change, and the dates have moved before. Check the
current position in the
[reminder of the rollout](https://techcommunity.microsoft.com/blog/exchange/reminder-smtp-auth-basic-authentication-will-be-disabled-by-default-soon/4583078)
and the
[deprecation timeline](https://techcommunity.microsoft.com/blog/exchange/updated-exchange-online-smtp-auth-basic-authentication-deprecation-timeline/4489835).

The `SmtpClient` sender cannot sign in with OAuth2. A worker that sends to Exchange Online with a `Credential` should
move to `AddMailKitEmailSteps` with `OAuth2Connection`, or send through another relay. The workflows do not change.

## 5. Send a message

`Email/SendNotification` has two versions:

| | `V1` | `V2` |
|---|---|---|
| Method | `SendEmailV1Async` | `SendEmailV2Async` |
| Request | `EmailNotificationDataV1` | `EmailNotificationDataV2` |
| `To`, `Cc`, `ReplyTo`, HTML body | ✅ Supported | ✅ Supported |
| `Bcc`, attachments, `MessageId` | ❌ Not supported | ✅ Supported |
| Returns | nothing | the `Message-ID` |
| Address entry that cannot be read whole | sent as far as it is read | refused |

```csharp
IEmailSteps mail = context.CreateClient<IEmailSteps>();
EmailNotificationResultV2 sent = await mail.SendEmailV2Async(new EmailNotificationDataV2(
    From: "Workflows <workflows@example.com>",
    To: [input.RecipientEmail],
    Subject: "Your invoice",
    Body: "The invoice is attached.",
    Bcc: ["archive@example.com"],
    Attachments: [new EmailAttachmentV1(LocalPath: "/srv/invoices/42.pdf", ContentType: "application/pdf")]));
```

`Email/MsgToText` (`EmailDataToTextV1Async`) returns the sender, the recipients in `To` and `Cc`, the subject and the
body as plain text, with every sender.

### Addresses

`From` is one mailbox. An entry of `To`, `Cc`, `Bcc` or `ReplyTo` is one mailbox or several separated by commas, and a
mailbox is an address alone or `name <address>`. `V2` refuses a value of which a part would be lost:

- `a@example.com b@example.com`, two addresses without a comma
- `Ada ada@example.com`, a name without angle brackets
- a name that holds `@` and is not in double quotes
- text after the `>`, other than a comment, or a comment that holds `@`

`V1` takes such a value as the mail library reads it: `a@example.com b@example.com` goes to `b@example.com` only.

`V2` also refuses a message without a recipient, a line break in an address, the subject, the `MessageId`, a file name
or a content type, and a `MessageId` that is not one `left@right` in printable ASCII. No sender sends to an address with
a non-ASCII local part (the part before `@`).

### Attachments

An attachment is either `ContentBase64` with a `FileName`, or `LocalPath`, never both. `ContentType` is
`application/octet-stream` when you leave it out.

- `LocalPath` is a file on the worker below one of `SmtpSettings.AllowedRoots`. With no allowed root, no file can be
  attached. A link that leads out of the roots is refused.
- `MaxAttachmentBytes` limits all attachments together, measured before encoding.
- Attachments are checked and read before any connection to the server.
- `ContentBase64` is part of the step input, so it is stored in the workflow history. Use `LocalPath` for large files.

### Retries

**A send step that is retried sends the message again.** That also happens when the server accepted the message and the
worker stopped before the result was recorded. `V2` makes a new `Message-ID` for each send unless you pass one. Pass a
value that the workflow keeps, such as `<invoice-42@example.com>`, so that a mail system can tell that two copies are
one message. The step itself removes no duplicate.

## 6. Where the two senders differ

Besides signing in (see [section 3](#3-encryption-and-signing-in)):

| Case | `SmtpClient` sender | MailKit sender |
|---|---|---|
| The server refuses one recipient | Sends to the others, then fails | Sends to nobody and fails |
| One address in several of `To`, `Cc`, `Bcc` | Named once for each list | Named once |
| A `Credential`, but the server offers no authentication | Sends without signing in | Fails |

After a refused recipient, a retry of the `SmtpClient` sender delivers to the other recipients again. The MailKit sender
also checks the revocation of the server certificate.

## 7. Work on a mailbox

The mailbox steps are in the MailKit package. They do not depend on the sender: register them with either one, or with
none.

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<MailKitMailboxOptions>(options => options.AllowedRoots.Add("/srv/orders"));
builder.Services.AddWorkflowWorker(worker => worker.AddMailKitMailboxSteps());
```

### The `imap` connection

Each mailbox is a connection of type `imap`:

```json
{
  "Connections": {
    "orders-box": {
      "Type": "imap",
      "AllowedSteps": [ "Email/*", "Connections/Test" ],
      "Host": "imap.example.com",
      "Auth": { "UserName": "orders@example.com", "Password": "secret:file:imap/password" }
    }
  }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Host` | none | The IMAP server, required |
| `Tls` | `Implicit` | `Implicit` or `StartTls`; there is no unencrypted mode |
| `Port` | `993`, `143` with `StartTls` | The port |
| `Auth:UserName` | none | The account, required |
| `Auth:Kind` | `Basic` | `Basic` with `Auth:Password`, or `OAuth2` with [its settings](connections.md#authentication) |

The certificate of the server has to be trusted and name the host. The step connects to `Host` itself, so the address
rules, `Limits`, `Retry` and `Timeout` of a connection do not apply to it.

`Connections/Test` can [test the connection](connections.md#3-test-a-connection) by signing in.

### The steps

| Step | Method | Does |
|---|---|---|
| `Email/Search` | `SearchV1Async` | Returns the UIDs of matching messages, newest first |
| `Email/Read` | `ReadV1Async` | Returns addresses, subject, text and attachment names |
| `Email/SaveAttachment` | `SaveAttachmentV1Async` | Writes one attachment to a file |
| `Email/Move` | `MoveV1Async` | Moves one message to another folder |

All are version `V1`. `Folder` is `INBOX` unless you set it. A UID names a message only together with the
`UidValidity` of its folder: pass both from the search to the other steps, which fail when it has changed.

```csharp
IMailboxSteps mailbox = context.CreateClient<IMailboxSteps>();
MailboxSearchResultV1 found = await mailbox.SearchV1Async(new MailboxSearchRequestV1(
    Connection: "orders-box", Subject: "Order", UnseenOnly: true, MaxResults: 10));

foreach (uint uid in found.Uids)
{
    MailboxMessageV1 message = await mailbox.ReadV1Async(new MailboxReadRequestV1("orders-box", uid, found.UidValidity));
    if (message.Attachments.Count > 0)
    {
        await mailbox.SaveAttachmentV1Async(new MailboxSaveAttachmentRequestV1(
            "orders-box", uid, found.UidValidity, Attachment: 0, LocalPath: $"/srv/orders/{found.UidValidity}-{uid}"));
    }

    await mailbox.MoveV1Async(new MailboxMoveRequestV1("orders-box", uid, found.UidValidity, Destination: "Processed"));
}
```

- Search: the criteria `From`, `To`, `Subject`, `Text`, `Since`, `Before` and `UnseenOnly` all have to match. The dates
  are the days the server received the message: `Since` includes its day, `Before` does not. `Truncated` says that more
  messages match.
- Read: the steps other than `Email/Move` open the folder read-only, so reading does not mark a message as read. Move
  handled messages away, or `UnseenOnly` finds them again.
- `Body` is the plain text, or the HTML when there is no plain text. `Attachments` lists the parts marked as
  attachments, without their content.
- SaveAttachment: `Attachment` is the position in that list, from 0. `LocalPath` is below one of
  `MailKitMailboxOptions.AllowedRoots`, which are separate from those of `SmtpSettings`, and its folder has to exist.
  A file with other content is kept unless `Overwrite` is set; the same content succeeds, so the step can run again.
- The file is on the worker that ran the step. Use a shared folder when a later step needs it.

What a message holds was written by its sender, who can forge `From`. Treat every value as untrusted input, and do not
build a path from the file name of the sender. The results of search and read, the text included, are stored in the
workflow history.

### Move

The destination folder has to exist. A repeated move succeeds with `AlreadyDone`: the folder no longer holds the UID,
whether this step, a person or a rule took the message out.

A server with `MOVE` moves the message in one command. Without it, a server with `UIDPLUS` gets a copy, a delete mark
and an expunge of that one message. A failure between these leaves the message in both folders, and running the step
again can leave two copies in the destination, but the message is not lost. A server with neither is refused before
anything changes.

### Limits

`MailKitMailboxOptions` has these limits. A request can lower the first and third for one call, not raise them.

| Option | Default | Meaning |
|---|---|---|
| `MaxSearchResults` | `100` | UIDs a search returns, up to 10,000 |
| `MaxMessageBytes` | 10 MiB | Bytes of one message that are read, up to 256 MiB |
| `MaxBodyCharacters` | 262,144 | Characters of a body that a read returns |
| `Timeout` | 100 seconds | One step, at most a day |

- `Email/Read` returns the start of a larger message and sets `MessageTruncated`, so its attachment list can be
  incomplete. `BodyTruncated` says that the body was cut or may be incomplete.
- `Email/SaveAttachment` fails for a message over `MaxMessageBytes`.
- A step fails with `The server sent more than the step reads.` when the server sends more than `MaxMessageBytes` plus
  4 MiB in the session, or more than 200,000 opening parentheses, those in the message text included. Ordinary mail
  stays far below this. A large message full of parentheses, such as source code in its text, can exceed it and then
  cannot be read or have its attachments saved.
