# GoldBull.Workflow.Steps.Webhook

The `Webhook/Send` workflow step, which posts a signed JSON payload through a named `http` connection.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Webhook
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Webhook;

builder.Services.AddWorkflowWorker(worker => worker.AddWebhookSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

The connection holds the signing secret as a `secret:` reference:

```json
{
  "Connections": {
    "crm": {
      "Type": "http",
      "BaseAddress": "https://crm.example.com/api/",
      "SigningSecret": "secret:env:CRM_WEBHOOK_SECRET",
      "IdempotentReceiver": "false"
    }
  }
}
```

## Request

`Webhook/Send` takes the connection, a path below its address, a JSON body and a message id, and returns the status
and the message id. The message id stays the same when the send is repeated, so make it with `context.NewGuid()`.

| Signing | Headers sent | Secret |
|---------|--------------|--------|
| `StandardWebhooks` (default) | `webhook-id`, `webhook-timestamp`, `webhook-signature` | Base64 key, with or without `whsec_` |
| `GitHub` | `X-Hub-Signature-256`, `X-GitHub-Delivery`, `X-GitHub-Event` | Any text |
| `None` | `webhook-id` | not read |

The signature covers the bytes that are sent. `EventType` becomes `X-GitHub-Event` with `GitHub`, and otherwise the
`type` member of the body, which then has to be an object without a different `type`.

Headers that carry a credential or a signature, and `Content-*` headers, are refused.

## Behavior

- A status outside the 2xx range fails the step. The body of the answer is not read.
- A repeated step sends the webhook again, so a receiver should drop a message id it has seen.
- With `IdempotentReceiver` set to `true` the message id is the idempotency key of the request, and the connection may
  repeat the `POST` itself.
- No secret is stored in history, logs or failures.

## Guide

[Cryptography steps and signed webhooks](https://saileshbellamkonda.github.io/dotnet-projects/workflow/crypto-and-webhook-send.html)
