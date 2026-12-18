# GoldBull.OpsRotaPlus.Notifications.Webhook

Delivers on-call alerts to any HTTP endpoint: it POSTs your payload, as `application/json`, to a URL you pass with each
call. It implements `IOpsRotaPlusWebhookNotificationService` and imposes no payload schema.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Notifications.Webhook
```

## Registration and use

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;

builder.Services.AddOpsRotaPlusWebhook(configure: options => options.AllowedHosts.Add("hooks.example.com"));

// In a service that receives IOpsRotaPlusWebhookNotificationService as "webhook":
await webhook.SendWebhookAsync("https://hooks.example.com/alerts", """{"title":"Disk full","host":"db-01"}""");
```

| Option | Default | Meaning |
|---|---|---|
| `RequireHttps` | `true` | Plain `http` URLs are refused. |
| `AllowedHosts` | empty | Empty refuses every URL. Entries are host names, `*.example.com`, or `*` for any host. |

List the hosts you post to, above all when a URL can come from user or ticket data. Redirects are not followed, except when the list is `*` alone.

A refused URL, a malformed URL, a non-success status or a transport failure throws. A webhook URL often carries a
secret, so the registration turns off the HTTP client's request logging.

To keep several configurations apart, pass `serviceKey` as well.

## Works with

- Any endpoint that accepts an HTTP POST.
- `GoldBull.OpsRotaPlus.Abstractions` (installed with this package).

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
