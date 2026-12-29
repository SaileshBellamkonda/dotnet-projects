# Workflow webhooks

The workflow API can receive webhooks: an outside sender posts to a configured hook, and a verified delivery starts a
workflow or raises an event on a running one. Each delivery counts once.

## Set up a hook

Hooks are configured in `WorkflowApi:Webhooks`, keyed by name. A host that has hooks registers the connection services,
which read the secrets, and maps the route after `MapWorkflowApi`:

```csharp
builder.Services.AddWorkflowApi(apiOptions, builder.Environment);
builder.Services.AddConnectionSecrets();   // or AddConnections
// ...
app.MapWorkflowApi();
app.MapWorkflowWebhookApi();
```

The route is `POST {prefix}/{taskHub}/webhooks/{hook}`, for example `/v1/api/default/webhooks/github`:

```json
{
  "WorkflowApi": {
    "Webhooks": {
      "github": {
        "TaskHub": "default",
        "Scheme": "GitHub",
        "Secret": "secret:env:GITHUB_HOOK_SECRET",
        "WorkflowName": "Review",
        "WorkflowVersion": "V1",
        "Filter": "body.action == 'opened'",
        "Input": "{ number: body.pull_request.number, repository: body.repository.full_name }"
      }
    }
  }
}
```

A secret is always a `secret:` reference ([Connections](connections.md)). A literal value is refused. The host does not
start when a hook is invalid, when it names an unknown scheme, or when it has no connection services.

| Setting | Meaning | Default |
|---|---|---|
| `TaskHub` | a configured task hub; a request for another hub is answered as for an unknown hook | required |
| `Scheme` | how a delivery is verified | required |
| `Secret`, `PreviousSecret` | the secret, and the one being rotated out; both are accepted | `Secret` required |
| `Action` | `Start` or `RaiseEvent` | `Start` |
| `WorkflowName` | the workflow to start, or the one the target of an event must run | required |
| `WorkflowVersion` | the version to start | the unversioned registration |
| `EventName`, `InstanceIdExpression` | the event and its target, for `RaiseEvent` only | required there |
| `Filter`, `Input` | JMESPath expressions over the delivery | none |
| `Tolerance` | how far a signed timestamp may be from the server clock, either way | 5 minutes, at most 1 hour |
| `MaxBodyBytes` | the largest body | 1 MiB, at most 4 MiB |
| `MaxStartAttempts` | attempts for a delivery whose instances failed, 1 to 10 | 3 |
| `DeduplicationWindow` | the window after which the same content counts again | none |
| `UserName` | the user of the `Basic` scheme | required there |
| `AllowInsecureTransport` | accept a token over plain HTTP | `false` |
| `Hmac` | the settings of the `HmacHeader` scheme | required there |
| `AllowedHeaders` | request headers copied into the delivery | none |

A hook name has 1 to 64 ASCII letters, digits, `.`, `_` or `-`. It names the secret definition and is part of the
instance id. A hook cannot name the engine workflows `Workflow/EventRelay` and `Workflow/EntityCall`.

Set `WorkflowVersion` to the version your worker registers. An instance of a version that no worker registers stays
pending.

## Schemes

| `Scheme` | What it checks | Signed time |
|---|---|---|
| `GitHub` | `X-Hub-Signature-256`, HMAC-SHA256 of the body | no |
| `Slack` | `X-Slack-Signature` over `v0:{timestamp}:{body}` | yes |
| `Stripe` | the `v1` values of `Stripe-Signature` over `{timestamp}.{body}` | yes |
| `StandardWebhooks` | `webhook-id`, `webhook-timestamp`, `webhook-signature` of the Standard Webhooks specification | yes |
| `HmacHeader` | an HMAC in a header you name | if configured |
| `Bearer` | the token in `Authorization: Bearer` | no |
| `Basic` | `UserName` and the token in `Authorization: Basic` | no |

The secret of `StandardWebhooks` is base64, with or without the `whsec_` prefix. The other schemes use the secret text
as the key.

A signed scheme ignores a key under 16 bytes (for `StandardWebhooks`, 16 bytes once decoded), since anyone who holds one
signed delivery can try keys against it. A token scheme ignores a token under 32 characters. A delivery that only an
ignored secret would verify answers `401`, and the log names the hook once. Use long random values.

`HmacHeader` takes `Header`, `Algorithm` (`Sha256`, `Sha384`, `Sha512`), `Encoding` (`Hex`, `Base64`), `Prefix`,
`TimestampHeader` and `SignedContent`. `SignedContent` is literal text, `{timestamp}` and exactly one `{body}`, and
defaults to `{body}`. With `{timestamp}` the `TimestampHeader` is required and holds Unix seconds within `Tolerance`. A
timestamp header that is not part of the signed content is refused, since it would protect nothing.

A host can add its own scheme by registering an `IWorkflowWebhookSignatureScheme` service. Its `SecretHeaders` are
never copied into a delivery. `CheckHeaders` refuses a delivery before its secrets are read and its body arrives, and
`Verify` names it by what a retry of the sender repeats. Such a scheme judges its own secrets.

> [!WARNING]
> `Bearer` and `Basic` are weaker than the signed schemes. A token says nothing about the body and there is no replay
> check, so anyone who holds a leaked token can send anything. Use them only for senders that cannot sign, with a token
> of at least 32 characters that no other hook uses. They need HTTPS unless
> `AllowInsecureTransport` is set. Behind a proxy that ends TLS, configure forwarded headers so the API sees the
> original scheme.

## Senders

Senders must post JSON. A body that is not JSON, form encoding included, answers `415`. Half of a UTF-16 surrogate
pair, as a text cut inside an emoji leaves, is read as `U+FFFD`. The signature is checked over the body as sent.

### GitHub

In the repository or organization webhook settings, set the payload URL to the hook's address, the content type to
`application/json` and the secret to the value behind the hook's `Secret`. Use the `GitHub` scheme. The event name of
`X-GitHub-Event` is the delivery's `eventType`. GitHub does not retry a failed delivery by itself; redeliver it from the
webhook's page.

### Alertmanager

Alertmanager cannot sign, so use `Bearer` or `Basic`:

```yaml
receivers:
  - name: workflows
    webhook_configs:
      - url: https://api.example.com/v1/api/default/webhooks/alerts
        http_config:
          authorization:
            type: Bearer
            credentials_file: /etc/alertmanager/webhook-token
```

A repeated notification of the same alert group has the same body, so it is one delivery. Set `DeduplicationWindow` when
a repeat, for example after a `repeat_interval`, should start a new run.

### Grafana

Turn on the HMAC signature of the webhook contact point, with a secret and a timestamp header name, and configure the
hook to match:

```json
{
  "Scheme": "HmacHeader",
  "Secret": "secret:env:GRAFANA_HOOK_SECRET",
  "Hmac": {
    "Header": "X-Grafana-Alerting-Signature",
    "TimestampHeader": "X-Grafana-Alerting-Timestamp",
    "SignedContent": "{timestamp}:{body}"
  }
}
```

Use the timestamp header name you gave Grafana. Without one, Grafana signs the body only: leave out `TimestampHeader`
and `SignedContent`.

With a timestamp, a notification that Grafana sends again is signed with a new time and counts as a new delivery. Without
one, it counts once, and nothing limits how old a captured delivery may be.

### Slack

Use the `Slack` scheme with the app's signing secret. The receiver answers the `url_verification` challenge after it has
checked the signature.

## What a delivery does

A workflow or a waiting event receives a `WorkflowWebhookEvent`: `hook`, `deliveryId`, `eventType`, `receivedAt`, `body`
and `headers`. `Filter`, `Input` and `InstanceIdExpression` are JMESPath expressions over it, so write `body.action` and
`headers."X-Request-Id"`. A delivery for which `Filter` is not `true` is answered `200` and ignored. `Input` replaces
the event as the workflow's input, or as the event's data.

`AllowedHeaders` is empty by default. `Authorization`, `Proxy-Authorization`, `Cookie` and the scheme's signature
headers are refused there, because the event is stored in history.

`Start` starts `WorkflowName`. `RaiseEvent` finds the target with `InstanceIdExpression`, checks that it runs
`WorkflowName` (otherwise `404`) and starts the event relay, which sends `EventName` to it. A worker of the hub
registers the relay with `AddEventRelayWorkflow()`; without one the answer is `503` and nothing starts. Upgrade the API
hosts before a worker serves the relay: an older host would let a caller start it.

## One delivery, once

The delivery key is the SHA-256 of the hook name and of what names the delivery among the parts the sender signed, never
of an unsigned header. The instance id is `webhook-{hook}-{key}-{n}`, with a `.` of the hook name written as `:`.

| Scheme | What names a delivery |
|---|---|
| `GitHub`, `Bearer`, `Basic`, `HmacHeader` without a timestamp | the body |
| `StandardWebhooks` | `webhook-id` and the body |
| `Stripe` | the `id` of the body, else the body |
| `Slack` | the `event_id` of the body, else the body |
| `HmacHeader` with a timestamp | the signed content, so the timestamp and the body |

Stripe, Slack and Standard Webhooks senders sign a retry with the time of the retry, and it still counts once. A sender
behind a timestamped `HmacHeader` that does the same gets a new key each time, because its signature holds no identifier:
de-duplicate in the workflow by your own key.

- A repeated delivery whose instance is retained and not `Failed` answers `200` and does nothing.
- After a `Failed` instance, a redelivery starts attempt `n + 1`, up to `MaxStartAttempts`, then `422`.
- The receiver restarts nothing by itself: recovery needs a redelivery.
- With `DeduplicationWindow` the key also holds the receive time rounded down to that window, so the same delivery counts
  again in a later window. A retry that crosses the edge of a window starts a second run.
- A purged instance no longer counts. Keep finished instances for as long as the sender retries, and, for schemes without
  a signed time (`GitHub`, `HmacHeader` without a timestamp, `Bearer`, `Basic`), for as long as a captured delivery could
  be sent again.

Delivery is at least once: keep steps idempotent.

## Answers

| Status | Meaning |
|---|---|
| `202` | accepted |
| `200` | a repeated or filtered delivery |
| `401` | missing or wrong signature or token, too old, unknown hook or another task hub |
| `404` | the target of a `RaiseEvent` delivery is not an instance of the workflow |
| `408` | the body of a signed delivery did not arrive within 30 seconds |
| `413` | the body is larger than `MaxBodyBytes` |
| `415` | the body is not JSON, or is nested more than 60 levels deep |
| `422` | every attempt of this delivery failed |
| `429` | a refused delivery, after too many from this address for this hook |
| `501` | the hub's store cannot read instances, which `RaiseEvent` needs |
| `503` | no worker runs the event relay, or too much unverified body data is arriving |

A secret that cannot be read, or an expression that fails on a delivery, answers `500`.

### Refused and unverified deliveries

A delivery whose headers cannot verify (missing, misshapen or outside `Tolerance`) is refused before a secret is read or
its body arrives. The bodies of signed deliveries that are not verified yet share 64 MiB; a delivery that does not fit
answers `503` with `Retry-After`. Many large bodies sent on purpose can use that up for a while, so keep the route behind
the request limits of your proxy too.

Refused deliveries are counted per client address and hook, under `WorkflowApi:Authentication:ApiKeyFailureThrottle` (10
per minute by default). Past the limit they answer `429` instead of `401`. A delivery that verifies is served all the
same, so bad requests from a shared address cannot shut out the real sender. The throttle therefore does not slow down
guessing: that is what the minimum lengths of secrets and tokens are for.

A hook name is not a secret. `408`, `413`, `500` and `503` can answer only for a configured hook, so a caller who sends
headers of the right shape can tell that a name exists.

## Reading the result

The receiver never waits for a workflow and never returns its state or result. A `202` or a duplicate `200` of a `Start`
hook carries `Location`, the address of the run. It gives no access: reading it is a normal API call with its policy,
name patterns and payload permission. A caller with API access polls it until the run has ended. A sender without that
access cannot; let the workflow send its result itself, with a signed webhook or another step. A `RaiseEvent` delivery,
a filtered one and a refused one carry no `Location`.

## Try it in the demo

The [workflow demo](demo.md) has one hook, `tickets`, that opens a support ticket. Send a signed delivery with the
script next to the demo:

```powershell
pwsh ./samples/Web/WorkflowDemo/Send-DemoWebhook.ps1 -TicketId T-1001
```

## Related pages

- [Hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md)
- [Connections and secrets](connections.md)
- [Schedules](schedules.md)
