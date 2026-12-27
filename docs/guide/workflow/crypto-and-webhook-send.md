# Cryptography steps and signed webhooks

> **Scope**: the `Crypto/*` steps of `GoldBull.Workflow.Steps.Crypto`, which hash, authenticate, sign and verify data, and
> the `Webhook/Send` step of `GoldBull.Workflow.Steps.Webhook`, which posts a signed JSON body through a named
> [connection](connections.md). Receiving deliveries is described in [Workflow webhooks](webhooks.md).

Both take keys and secrets as `secret:` references that the workers resolve. A request names a key or a connection and
never holds the key itself.

## 1. Set up the cryptography steps

```csharp
builder.Services.AddConnectionSecrets();
builder.Services.Configure<CryptoStepOptions>(options =>
{
    options.Keys.Add("partner-mac",
        new CryptoKeyOptions { Secret = "secret:env:PARTNER_KEY", Usage = CryptoKeyUsage.Mac });
    options.Keys.Add("invoice-sign",
        new CryptoKeyOptions { Secret = "secret:file:keys/invoice.pem", Usage = CryptoKeyUsage.Sign });
});
builder.Services.AddWorkflowWorker(worker => worker.AddCryptoSteps());
```

`AddConnectionSecrets` comes from `GoldBull.Connections`; a host that already calls `AddConnections` does not need it.
The reference schemes (`env`, `config`, `file`) are those of [connection secrets](connections.md#2-declare-a-connection).
The `file` scheme reads below `ConnectionSecrets:FileRoot`. Give every worker of a hub the same keys, because a step can
run on any of them.

| Option | Default | Meaning |
|---|---|---|
| `Keys` | empty | The keys by name. |
| `MaxInputBytes` | 1,048,576 | The most bytes a step takes as data. |

A key name has 1 to 64 ASCII letters, digits, `.`, `_` or `-`, and is compared with case. A key has one usage.

| `Usage` | Value behind the reference |
|---|---|
| `Mac` | Any text. The key is its UTF-8 bytes, so Base64 text is not decoded. |
| `Sign` | A private key in PEM, not encrypted. |
| `Verify` | A public key in PEM. A private key is refused. |

Certificates are not read: give the public key itself.

The host does not start when no secret reader is registered, when a key name breaks the rule, when a `Secret` is a
literal value instead of a `secret:` reference, when `Usage` is not set, or when `MaxInputBytes` is zero or less. A
reference that cannot be resolved fails only the step that uses the key.

`AddCryptoSteps("key")` registers the steps under a service key. The options then have that name
(`Configure<CryptoStepOptions>("key", ...)`), and the steps run as `key/Crypto/Hash` and so on.

## 2. Hash, authenticate, sign and verify

| Step | Key usage | Request | Result |
|---|---|---|---|
| `Crypto/Hash` | none | `Data` | `Digest` |
| `Crypto/Hmac` | `Mac` | `Key`, `Data` | `Mac` |
| `Crypto/VerifyHmac` | `Mac` | `Key`, `Data`, `Mac` | `Valid` |
| `Crypto/Sign` | `Sign` | `Key`, `Data`, `Algorithm` | `Signature` |
| `Crypto/Verify` | `Verify` | `Key`, `Data`, `Signature`, `Algorithm` | `Valid` |

```csharp
ICryptoSteps crypto = context.CreateClient<ICryptoSteps>();
CryptoHmacResultV1 code = await crypto.HmacV1Async(new CryptoHmacRequestV1(
    "partner-mac", payload, OutputEncoding: CryptoOutputEncoding.Hex));
```

The request members with a choice of values:

| Member | Values | Default |
|---|---|---|
| `Algorithm` of `Hash`, `Hmac`, `VerifyHmac` | `Sha256`, `Sha384`, `Sha512` | `Sha256` |
| `Algorithm` of `Sign`, `Verify` | `Rs256`, `Ps256`, `Es256`, `Es384` | none, required |
| `DataEncoding` | `Utf8`, `Base64` | `Utf8` |
| `OutputEncoding` of `Hash`, `Hmac`, `Sign` | `Base64`, `Base64Url`, `Hex` (lower case) | `Base64` |
| `MacEncoding`, `SignatureEncoding` | `Base64`, `Base64Url`, `Hex` (either case) | `Base64` |

`Utf8` takes the data as the UTF-8 bytes of the text, and `Base64` as the bytes the text decodes to. The signing key has
to fit the algorithm:

| Algorithm | Key | Signature |
|---|---|---|
| `Rs256` | RSA, 2048 bits or more | PKCS #1 v1.5 with SHA-256 |
| `Ps256` | RSA, 2048 bits or more | PSS with SHA-256 and a salt of 32 bytes |
| `Es256` | ECDSA on P-256 | SHA-256, the two numbers side by side, 64 bytes (not DER) |
| `Es384` | ECDSA on P-384 | SHA-384, the two numbers side by side, 96 bytes (not DER) |

The two `Verify` steps compare in fixed time (HMAC) or check the signature with the public key. A code or signature that
is wrong or cannot be decoded gives `Valid = false`, so branch on it: the step does not fail.

A step fails when:

- the key is not configured, has another usage, cannot be read or does not fit the algorithm,
- the data is missing, is not valid for its encoding or is larger than `MaxInputBytes`.

No failure or log line holds a key, a secret reference or the data. The data of a request is kept in the history of the
run, so a secret does not belong in it.

## 3. Set up signed webhooks

The connection holds the address, the signing secret and, if the receiver wants them, credentials in `Auth`.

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

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddWebhookSteps());
```

The host does not start without `AddConnections`.

| Setting | Default | Meaning |
|---|---|---|
| `SigningSecret` | none | A `secret:` reference. A literal value fails the step. Not read with `None`. |
| `IdempotentReceiver` | `false` | `true` or `false`, see [section 6](#6-failures-and-retries). |

The other settings, such as `AllowedSteps`, `Retry:*`, `Timeout` and the network rules, are those of every
[`http` connection](connections.md#2-declare-a-connection). With `AddWebhookSteps("key")` the step runs as
`key/Webhook/Send`, which is the name an `AllowedSteps` list has to hold.

## 4. Send a webhook

```csharp
IWebhookSteps webhooks = context.CreateClient<IWebhookSteps>();
WebhookSendResultV1 sent = await webhooks.SendV1Async(new WebhookSendRequestV1(
    "crm",
    "hooks/orders",
    new JsonObject { ["orderId"] = "A-1" },
    MessageId: context.NewGuid().ToString(),
    EventType: "order.created"));
```

| Member | Meaning |
|---|---|
| `Connection` | The name of an `http` connection. |
| `Path` | The path below the address of the connection. It may hold a query. |
| `Body` | The JSON body. |
| `MessageId` | Required. It stays the same when the send is repeated, so make it with `context.NewGuid()`. |
| `EventType` | Optional. Where it goes depends on the signing form. |
| `Headers` | Further request headers. |
| `Signing` | `StandardWebhooks` (default), `GitHub` or `None`. |

The step sends a `POST` with `Content-Type: application/json` and returns `StatusCode` and `MessageId`.

## 5. Signing forms

| Signing | Headers the step sends | `EventType` | Secret |
|---|---|---|---|
| `StandardWebhooks` | `webhook-id`, `webhook-timestamp`, `webhook-signature` | `type` member of the body | Base64 key |
| `GitHub` | `X-Hub-Signature-256`, `X-GitHub-Delivery`, `X-GitHub-Event` | `X-GitHub-Event` header | any text |
| `None` | `webhook-id` | `type` member of the body | not read |

The signature covers exactly the bytes that are sent, so a receiver has to verify the raw body, not a parsed and
rewritten copy.

- **`StandardWebhooks`** follows the Standard Webhooks specification. `webhook-signature` is `v1,` and the Base64 of the
  HMAC-SHA256 of `{id}.{timestamp}.{body}`, with the timestamp in Unix seconds. The HMAC key is what the secret decodes to
  from Base64, with or without the `whsec_` prefix. The message id must not hold a full stop. A receiver should also
  refuse a timestamp that is too far from its clock.
- **`GitHub`** sends `X-Hub-Signature-256` as `sha256=` and the lower case hexadecimal HMAC-SHA256 of the body. The HMAC
  key is the UTF-8 bytes of the secret text, with no Base64 decoding. The message id is sent as `X-GitHub-Delivery`, and
  `X-GitHub-Event` is left out without an `EventType`.
- **`None`** adds no signature.

Outside `GitHub`, an `EventType` needs a `Body` that is a JSON object. A `type` member that is already there has to be
equal to `EventType`.

### No secret rotation

A connection has one `SigningSecret` and a request carries one signature. The secret is read for each send, so a new value
applies from the next send. Let the receiver accept both the old and the new secret while you change it. A Crypto key
also has one secret: to verify with an old and a new key, configure two key names and try both.

## 6. Failures and retries

- A status outside 2xx fails the step, redirects included, since they are not followed. The body of the answer is not
  read, and the failure holds the connection and the status.
- With `IdempotentReceiver` set to `false`, the connection sends the `POST` once, except once more after a 401 when the
  authentication has new credentials.
- With `true`, the message id is the idempotency key of the request, so the connection may repeat the `POST` after a
  network failure, a slow attempt, a rate limit and the statuses 408, 500, 502, 503 and 504. Set it only for a receiver
  that drops a message id it has seen. The repeats carry the same bytes and signature headers.
- The setting adds no header. The receiver finds the message id in `webhook-id` or `X-GitHub-Delivery`.
- A workflow retry, such as `CreateRetryableClient`, runs the step again, whatever the setting, and a worker that stops in
  the middle of a step can run it a second time. The message id stays the same and the timestamp is new. Delivery is
  therefore at least once, and a receiver should drop a message id it has seen.
- A workflow retry also repeats refusals, although the same input fails the same way. Use the `ShouldRetry` predicate of
  the [retry policy](authoring-guide-retries-entities-and-registration.md) when that matters.

## 7. What is refused and what is hidden

The webhook step refuses these before it sends anything:

- A `Path` that would leave the address of the connection: a full address, a leading `//`, a backslash and a `.` or `..`
  segment, also percent encoded.
- A `MessageId` that is empty or holds anything but visible ASCII (so no spaces), or a full stop with `StandardWebhooks`.
- An `EventType` that is blank or not printable ASCII, and the body cases of [section 5](#5-signing-forms).
- A header name or value that is not valid, a `Content-` header, and the headers listed below. An `_` in a name counts as
  `-`.
  - The headers of the signing forms: `webhook-id`, `webhook-timestamp`, `webhook-signature`, `X-Hub-Signature`,
    `X-Hub-Signature-256`, `X-GitHub-Event`, `X-GitHub-Delivery`.
  - The credential and HTTP connection headers that [`Http/Send` refuses](http.md#5-what-is-refused-and-what-is-hidden).
- A missing `SigningSecret`, one that is not a `secret:` reference or cannot be read, and for `StandardWebhooks` one that
  is not Base64.
- A connection that does not admit the step (`AllowedSteps`, or a type that another library guards).

No secret is stored in the history, the logs or the failures of a run, and the body of an answer is never read into them.
The body and the headers of a request are kept in the history, so put a credential into the connection.
