# OpsRotaPlus alert sources and API

How to connect Alertmanager, Grafana and other senders to the [on-call service](service.md), what the alerts they raise
look like, and how to call its API.

## Hooks

A sender posts to a hook of the [workflow webhook receiver](../workflow/webhooks.md):

```text
POST https://oncall.example.com/v1/api/default/webhooks/{hook}
```

`default` is the task hub. A hook is configured in `WorkflowApi:Webhooks:{hook}`, and a source of the same name under
`OpsRotaPlus:Intake:Sources` says how to read its bodies. The host fills in the task hub, the workflow
`OpsRotaPlus/IntakeAlert` and its version, so a hook needs its scheme, its secret and often a window:

```json
{
  "WorkflowApi": {
    "Webhooks": {
      "alertmanager": {
        "Scheme": "Bearer",
        "Secret": "secret:env:OPSROTAPLUS_ALERTMANAGER_TOKEN",
        "DeduplicationWindow": "00:05:00"
      }
    }
  }
}
```

The receiver answers `202` before the alert exists. The other answers, the schemes and the remaining settings are in
[Workflow webhooks](../workflow/webhooks.md). A hook of this service must not set `Input` or `Filter`.

### Token or signature

Prefer a signed scheme with a timestamp. `Bearer` and `Basic` say nothing about the body and have no replay check:
whoever holds a leaked token can raise and resolve alerts. Use them only over HTTPS, with a token of at least 32
characters that nothing else uses. Rotate it with `PreviousSecret`.

### The deduplication window

The receiver counts the same content once. For `Bearer`, `Basic` and an HMAC without a timestamp, a problem that is
reported again in the same words would be dropped, so a hook needs `DeduplicationWindow`; the host does not start without
it. Only `StandardWebhooks` and an `HmacHeader` that signs the timestamp need none.

Inside one window the same body is still dropped. With five minutes, the same words for firing, resolved and firing again
leave the alert resolved. Sign with a timestamp, or send a time in the body.

## Alertmanager

```yaml
receivers:
  - name: oncall
    webhook_configs:
      - url: https://oncall.example.com/v1/api/default/webhooks/alertmanager
        send_resolved: true
        max_alerts: 100
        http_config:
          authorization:
            type: Bearer
            credentials_file: /etc/alertmanager/oncall-token
```

Use the hook above with a source of format `Alertmanager` (payload version 4).

### Body size and `max_alerts`

A body above `MaxBodyBytes` of the hook (1 MiB, at most 4 MiB) is refused with `413` and not sent again, so the alert is
lost. Set `max_alerts` so that a full group stays below it, and set it above the largest group you expect.

**With `GroupBy: Group`, a resolved delivery that says alerts were cut keeps the alert open.** Alertmanager works out the
status after it cut the group, so an alert that was cut may still be firing. If every delivery of a group is cut, somebody
has to resolve its alert by hand.

**With `GroupBy: Alert`, a cut delivery resolves the alerts it lists as resolved.** An alert that was cut stays open until
a delivery lists it as resolved, or somebody resolves it.

The same holds for a delivery with more than 500 alerts, of which the service keeps 500. Group by more labels when groups
get that large.

## Grafana

Set up the contact point and the hook as under [Grafana](../workflow/webhooks.md#grafana), with the timestamp header, and
add a source of format `Grafana` (payload version 1). The sample configuration has both.

- The title and message of the notification become the annotations `title` and `message`, unless the alerts share
  annotations of those names.
- The organisation id is part of the source name, so two organisations do not share alerts.
- A delivery that failed is tried again only when the same signed content arrives again, at most `MaxStartAttempts` times
  (3), and then answered `422`. With a timestamp, a notification that Grafana sends again is signed anew and counts as a
  new delivery.

## Other senders

A source of format `Generic` reads any JSON object through JMESPath paths. One delivery is one alert.

```json
{
  "OpsRotaPlus": {
    "Intake": {
      "Sources": {
        "generic": {
          "Format": "Generic",
          "DefaultAssignmentGroup": "00000000-0000-4000-8000-000000000001",
          "Generic": {
            "KeyPath": "id",
            "StatusPath": "state",
            "ResolvedValues": [ "resolved" ],
            "LabelsPath": "tags",
            "AnnotationsPath": "details",
            "StartsAtPath": "since"
          }
        }
      }
    }
  },
  "WorkflowApi": {
    "Webhooks": {
      "generic": {
        "Scheme": "HmacHeader",
        "Secret": "secret:env:OPSROTAPLUS_GENERIC_SECRET",
        "Hmac": {
          "Header": "X-Signature",
          "TimestampHeader": "X-Timestamp",
          "SignedContent": "{timestamp}.{body}"
        }
      }
    }
  }
}
```

A sender signs with HMAC-SHA256, written as hex:

```bash
body='{"id":"backup-db01","state":"firing","since":"2030-01-15T08:00:00Z","tags":{"alertname":"BackupFailed","severity":"high"},"details":{"summary":"Nightly backup failed"}}'
timestamp=$(date +%s)
signature=$(printf '%s.%s' "$timestamp" "$body" | openssl dgst -sha256 -hmac "$OPSROTAPLUS_GENERIC_SECRET" -hex | sed 's/^.* //')
curl https://oncall.example.com/v1/api/default/webhooks/generic \
  -H 'Content-Type: application/json' \
  -H "X-Timestamp: $timestamp" \
  -H "X-Signature: $signature" \
  --data-binary "$body"
```

| `Generic` setting | Meaning |
|---|---|
| `KeyPath` | The field that identifies the problem. Required. |
| `StatusPath`, `ResolvedValues` | The state and the values that mean resolved (`resolved` and `ok` by default). Without a value the alert is firing. |
| `Labels`, `LabelsPath` | Labels by name, each with its own path, or an object whose members become labels. |
| `Annotations`, `AnnotationsPath` | The same for annotations. |
| `StartsAtPath`, `EndsAtPath`, `GeneratorUrlPath` | Start, end and source address. Times are written as `2030-01-15T08:00:00Z`. |

- **Map an `alertname` label or a `summary` annotation.** Pages name the problem by it, else by the dedup key, which is a
  hash.
- **`StartsAtPath` must be the start of this occurrence.** With a constant, such as when a check was created, every firing
  after a resolve by the source is taken for a late copy and ignored.

## Source settings

| Setting | Meaning | Default |
|---|---|---|
| `Format` | `Alertmanager`, `Grafana` or `Generic` | `Alertmanager` |
| `DefaultAssignmentGroup` | the group of an alert that no rule matches | none |
| `Rules` | routing rules, tried in order | none |
| `GroupBy` | `Group`: one alert for each group of the sender. `Alert`: one for each member alert | `Group` |
| `SeverityLabel`, `SeverityMap` | where the severity is and what its values mean | `severity`; `critical`, `high`, `medium`, `low` |
| `DefaultSeverity` | severity of an alert without a known one | `Escalation:DefaultSeverity` (`High`) |
| `TicketLabel` | the label that holds a ticket reference | none |

A rule has a `Condition`, a [JSON Logic](../json/index.md) object with one operator written as a string, and an
`AssignmentGroupId`. It reads the labels, which for `GroupBy: Group` are those all alerts of the group share:

```json
"Rules": [
  { "Condition": "{\"==\":[{\"var\":\"labels.team\"},\"db\"]}", "AssignmentGroupId": "00000000-0000-4000-8000-000000000003" }
]
```

A source needs a default group or a rule. A repeat of an open alert updates it, whether or not it matches a group. A new
alert with no matching group raises a
[failure alert](service.md#the-fallback-group-and-failure-alerts).

### Severity and ticket reference

The severity is read from the shared labels, else the highest of the firing alerts. A repeat can raise the severity of an
open alert and never lowers it. The ticket reference (at most 255 characters) is set when the alert opens and a later
delivery does not change it.

## What a delivery does

| Delivery | Effect |
|---|---|
| Firing, no open alert with its key | Opens an alert, which starts the [escalation](escalation.md). |
| Firing, open alert | Updates its data. No second escalation, unless the alert [repeats as described](escalation.md#open-acknowledge-and-resolve). |
| Resolved, open alert | Resolves it as `source:{hook}` and ends the escalation. |
| Resolved, no open alert | Nothing, unless the source resolved the last alert although the problem had started again: then an alert opens for it. |
| Firing again, only alerts with the fingerprint and start time of ones the source resolved | Nothing: it is a late copy. |

An alert with no start time is never taken for a late copy. After a person resolved an alert, a later firing opens a new
one. **A resolve that arrives before its firing** does nothing, so the alert that the firing opens stays open until
somebody resolves it.

### Recovery

A delivery that failed is applied only when it arrives again; the receiver restarts nothing by itself. It is tried at most
`MaxStartAttempts` times (3), then answered `422`. Applying a delivery twice changes nothing that the first time did.

## The alert data

[Level conditions](escalation.md#levels-delays-and-conditions), automation rules and page texts read this shape:

```json
{
  "source": "alertmanager",
  "groupKey": "{}:{alertname=\"DiskFull\"}",
  "labels": { "alertname": "DiskFull", "team": "db" },
  "annotations": { "summary": "Disk almost full" },
  "members": [
    {
      "fingerprint": "0a1b2c3d4e5f6789",
      "status": "firing",
      "labels": { "alertname": "DiskFull", "team": "db", "host": "db01" },
      "annotations": { "summary": "Disk almost full" },
      "startsAt": "2030-01-15T08:00:00+00:00",
      "generatorURL": "https://prometheus.example.com/graph"
    }
  ],
  "memberCount": 1,
  "truncated": false,
  "latestStartsAt": "2030-01-15T08:00:00.0000000+00:00"
}
```

- `labels` and `annotations` at the root are those all alerts of the group share.
- `latestStartsAt` is the latest start of a firing alert the source named, so an older resolve does not end a newer
  problem.
- `sourceResolved` holds the fingerprint and start time of each alert the source resolved.

A level that applies only to the database team has this condition:

```json
{ "==": [ { "var": "labels.team" }, "db" ] }
```

Sender text is untrusted. The service removes control characters, keeps only `http` and `https` addresses, and cuts long
values: 128 labels or annotations each, 1,024 characters for a label value, 4,096 for an annotation. Data above
`Escalation:MaxAlertDataBytes` (64 KiB) loses alert annotations first, then alerts (resolved ones first), then long
shared annotations and labels. `memberCount` keeps the number and `truncated` is `true`. Size never fails a delivery.

## SLA targets

An SLA target gives an assignment group a time to resolve for one severity, so that an acknowledged alert does not stay
quiet. Create one with `POST /opsrotaplus/v1/sla-targets`:

```json
{ "assignmentGroupId": "00000000-0000-4000-8000-000000000001", "severity": "Critical", "resolveMinutes": 60 }
```

What happens at the warning point and at the deadline: [SLA deadlines](escalation.md#sla-deadlines). The service reads no
ticket system, so a linked ticket reference is shown in pages but gives no deadline.

## Calling the API

All routes are under `/opsrotaplus/v1` and take a bearer token with the [scope](service.md#access) of the route. The
OpenAPI document is at `/opsrotaplus/v1/openapi/opsrotaplus.json`.

| Route | Methods |
|---|---|
| `users`, `groups`, `assignment-groups`, `shifts`, `escalation-levels`, `sla-targets`, `automation-rules` | `GET`, `POST`; `GET`, `PATCH`, `DELETE` on `{id}` |
| `groups/{id}/users` | `GET`; `PUT` and `DELETE` on `{userId}` |
| `oncall?at=` | `GET`: who is on call, now or at the given time |
| `alerts`, `alerts/{id}` | `GET`, and `POST` on `alerts` to open one |
| `alerts/{id}/acknowledge`, `resolve`, `reassign`, `refresh-deadline`, `ticket` | `POST` |

- Lists take `skip` and `take` (100, at most 500). `shifts` needs `assignmentGroupId` or `userId`, with `from` and `to`.
- `alerts` takes `status`, `severity`, `assignmentGroupId`, `assigneeUserId`, `openedFrom`, `openedBefore`, `pageSize`
  and `continuationToken`.
- Opening an alert needs an active assignment group. A `dedupKey` that starts with `intake:` is reserved.
- Acknowledging, reassigning, refreshing or linking a ticket of a resolved alert answers `409`, and so does a change
  that conflicts with stored data.

`GoldBull.OpsRotaPlus.Api.Client` is a typed client, with the policy names in `OpsRotaPlusApiPolicyNames`:

```csharp
using GoldBull.OpsRotaPlus.Api.Client;
using Refit;

builder.Services
    .AddOpsRotaPlusApiClient(new Uri("https://oncall.example.com"))
    .AddHttpMessageHandler<MyCredentialHandler>(); // your DelegatingHandler that adds the bearer token

// In a service that receives IOpsRotaPlusApiClient as "client":
ApiResponse<AlertPageResponse> open = await client.ListAlertsAsync(status: ["Open"]);
```

A refused or failed request is a response with its status code, not an exception.
