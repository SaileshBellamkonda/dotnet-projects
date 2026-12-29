# NetTiller — NETCONF

## 22. NETCONF

NETCONF (RFC 6241) reads and changes the configuration and state of a network device as XML. The package
`GoldBull.NetTiller.Protocol.NetConf` carries it over TLS (RFC 7589) and adds it to a credential domain beside a
command-line protocol, or alone for a device that has no command line. This chapter takes you from the registration to a
confirmed commit. What governance sees, capabilities, leases, errors, transcripts, the workflow layers and the limits are on
the second page, [22.8-22.14](22b-netconf-governance-and-operations.md).

⚠️ The package is tested against a stand-in server written from the specifications, and a smoke test runs it against a
Netopeer2 server. **No network device has been run against it, and its behaviour on Windows is not verified.**

NETCONF uses the endpoint model of `NetTiller.Core`. The samples below need no opt-in. Every C# sample of this chapter is a
test (`NetConfGuideSamplesTests`, run against a stand-in server in memory or over a TLS listener on the loopback address)
and is the text of that test unchanged, which `NetConfGuideChapterTests` checks block by block. The JSON options block and
the `openssl` commands are not samples. The samples assume the namespace `GoldBull.NetTiller.Protocol.NetConf`, the
namespaces of `NetTiller.Core` that the types come from (`GoldBull.NetTiller.Core` and its `Endpoints`, `Governance`,
`Drivers`, `Operations` and `Exceptions` namespaces) and the namespaces of the Microsoft extension packages.

### 22.1 The package

- **Dependencies.** `NetTiller.Core` only, and no third-party package. TLS is `SslStream` of the runtime, and XML is read
  and written with the runtime readers under fixed limits.
- **Carrier.** NETCONF over TLS, registered with the protocol key `netconf-tls` and port 6513. NETCONF over SSH is not in
  this release.
- **Native AOT.** The package claims `IsAotCompatible`. The native AOT smoke host runs the hello exchange, a `get-config`
  and a confirmed commit with its confirmation over a pair of pipes. The TLS connector is not run natively.
- **Workflow and Durable Task.** Eight steps, eight activities and the orchestration `NetConf/ApplyWithVerification` call the
  same client ([section 22.13](22b-netconf-governance-and-operations.md#2213-workflow-steps-activities-and-the-orchestration)).
- **Specifications.** RFC 6241 (NETCONF), RFC 7589 updated by RFC 9918 (TLS), RFC 6242 (chunked framing) and RFC 9525
  (server identity).

### 22.2 Registration and options

`UseNetConfProtocol` adds NETCONF to a credential domain as an **endpoint protocol**: it is offered beside the session
protocol of the domain and selects none. It registers one `INetConfClient` for the domain, keyed like the other clients of
the domain.

<!-- sample:register-code -->
```csharp
private static ServiceProvider RegisterWithCode()
{
    ServiceCollection services = new();
    _ = services.AddNetTiller(options => options.DeviceType = "endpoint_only") // a device that has no command line
        .UseNetConfProtocol(options =>
        {
            options.RequestTimeout = TimeSpan.FromSeconds(60);
            options.MaxConfirmTimeout = TimeSpan.FromMinutes(30);
        });
    return services.BuildServiceProvider();
}
```

- **A device type is needed**, as for every call: set `NetTillerOptions.DeviceType` or `DeviceTarget.DeviceType`.
  `endpoint_only` is the type of a device that has no shell ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).
- **The port** is the one of the `DeviceTarget`, else 6513. A target that you built for SSH with port 22 would send NETCONF
  to port 22: leave the port out, or give the NETCONF one.
- A second call of `UseNetConfProtocol` adds nothing and runs both option callbacks in order.
- The options also bind from a section. The options of a domain are named after its service key and are read each time they
  are used, so a change of the configuration applies without a restart.

<!-- sample:register-configuration -->
```csharp
private static ServiceProvider RegisterFromConfiguration(IConfiguration configuration)
{
    ServiceCollection services = new();
    _ = services.AddSingleton(configuration);
    _ = services.AddNetTiller("NetTiller")
        .UseNetConfProtocol("NetTiller:NetConf", validateOptionsOnStart: true);
    return services.BuildServiceProvider();
}
```

```json
{
  "NetTiller": {
    "DeviceType": "endpoint_only",
    "NetConf": {
      "RequestTimeout": "00:01:00",
      "Tls": { "TrustMode": "PinnedOnly", "ServerCertificatePins": [ "ZURUNxnfzgpmh5GYxEGwDEPhKKViZJasa7Me1lU5g5A=" ] }
    }
  }
}
```

`UpdateNetConfProtocol(configure)` changes the options of a domain that already has the protocol, and fails the start of
the host when it has not. The capacity and the lease group are changed with `UpdateEndpointProtocol` of the core, which is
experimental (`GBNP0003`).

Options are validated when they are first read, or when the host starts if `validateOptionsOnStart` is `true`. Every
problem is reported at once, with the name of the option and never its value.

| Option | Default | Range and meaning |
|---|---|---|
| `RequestTimeout` | 30 seconds | More than zero and at most one hour. The time one request may take. |
| `HelloTimeout` | 10 seconds | More than zero and at most one hour. The exchange of the `hello` messages. |
| `MaxMessageBytes` | 8 MiB | 1 byte to 64 MiB. One message of the device; a request is checked against it too. |
| `SessionIdleTimeout` | 5 minutes | 1 second to one hour. How long an idle session is kept for the next read. |
| `MaxConfirmTimeout` | 1 hour | 1 second to 24 hours. The longest confirm timeout that a call may ask for. |
| `DetectionModules` | empty | Module name to device type; see [section 22.9](22b-netconf-governance-and-operations.md#229-capabilities-and-detection). |
| `Tls.TrustMode` | `System` | `System`, `PinnedOnly` or `SystemAndPinned`. |
| `Tls.ServerCertificatePins` | empty | Empty with `System`, 1 to 16 pins with the other modes, each the base64 of 32 bytes. |
| `Tls.MinimumProtocol` | `Tls12` | `Tls12` offers TLS 1.2 and 1.3; `Tls13` offers TLS 1.3 alone. |
| `Tls.ServerName` | `null` | A host name or address that the certificate has to hold, in place of the host of the call. |
| `Tls.CheckRevocation` | `true` | See [section 22.3](#223-tls-trust-modes-pins-and-client-certificates). |
| `Tls.AllowUntrustedServerCertificate` | `false` | Allowed with `System` only. |
| `Tls.HandshakeTimeout` | 10 seconds | 1 second to one hour. The TCP connect is bounded by `NetTillerOptions.ConnectionTimeout`. |
| `Tls.ClientCertificateSelector` | `null` | A client certificate that the caller holds; code only. |
| `Tls.KeepAlive` | `true` | TCP keep-alive probes. |
| `Tls.KeepAliveInterval` | 30 seconds | 1 second to one hour. |

### 22.3 TLS, trust modes, pins and client certificates

NETCONF here is TLS only. The client speaks TLS 1.2 or 1.3, never renegotiates or resumes a session, and downloads no
certificate while it builds a chain. The trust mode says who judges the certificate of the server:

| `TrustMode` | The server is trusted when |
|---|---|
| `System` (default) | The platform validates the chain to a trusted root, the validity period and revocation, and the name matches. |
| `PinnedOnly` | A pin matches. The trust store of the platform is not asked. |
| `SystemAndPinned` | The platform validation succeeds, the name matches **and** a pin matches. |

A pin is the SHA-256 of the **subject public key info** of a certificate, in base64: the key and not the certificate, so a
renewed certificate with the same key keeps its pin.

- **A pin on the certificate of the server**, with `PinnedOnly`, identifies its key. The host name, the validity period and
  revocation are not judged, because the handshake proved that the server holds the key. With `SystemAndPinned` they all
  still apply.
- **A pin on an authority** needs that certificate to be at hand, sent by the server or held in a certificate store of the
  system, and a verified path from the certificate of the server to it (signatures, validity periods, basic constraints and
  the server-authentication usage). The server certificate must also name the host. A server often leaves its root out, so
  pin an intermediate or the server certificate itself.
- **A pinned authority is trusted until you remove its pin.** `CheckRevocation` checks the certificates below it, and it
  cannot be relied on to notice that the pinned authority itself was revoked. Remove the pin when the authority is
  compromised.
- **The host name** has to be in the subject alternative names of the certificate, as a DNS name or an IP address. A name
  that is only in the Common Name of the subject is refused.
- **`CheckRevocation`** is on by default (RFC 7589 section 5, RFC 5280 section 6.1.3). A revoked certificate is refused, and
  so is one whose status cannot be learned: it names no revocation list and no responder, or the one that it names does not
  answer in time (`HandshakeTimeout`). The client asks those addresses over the network of the process, so it has to reach
  them.
- **A private authority** has to publish revocation lists or run a responder, and name them in the certificates that it
  issues, its intermediates included. Under a pin on an authority with revocation on, the client can check only when it has
  the root too, sent by the server or installed in a certificate store of the system; without it the server is refused. For
  such a device install the root, pin the server certificate itself, or set `CheckRevocation` to `false` and keep revocation
  by other means.
- **`AllowUntrustedServerCertificate`** accepts every certificate error, a wrong name and an expired certificate included,
  so whoever answers reads and changes the traffic. It is off by default, allowed with `System` only, and each connection logs
  warning 7102. RFC 7589 section 5 asks a client to end such a connection, so this switch is for a lab.
- A server that is not trusted fails the call with `DeviceHostKeyException`, before any NETCONF message is sent. The message
  holds no part of the certificate.

To compute a pin, hash the DER form of the subject public key info. With OpenSSL, for a certificate in a PEM file:

```bash
openssl x509 -in server.pem -pubkey -noout \
  | openssl pkey -pubin -outform der \
  | openssl dgst -sha256 -binary \
  | openssl base64 -A
```

and to read it from a device that you can reach (to pin an intermediate, save that certificate from
`openssl s_client -showcerts` and run the command above on it):

```bash
openssl s_client -connect device.example:6513 -servername device.example </dev/null 2>/dev/null \
  | openssl x509 -pubkey -noout \
  | openssl pkey -pubin -outform der \
  | openssl dgst -sha256 -binary \
  | openssl base64 -A
```

Both print one line such as `ZURUNxnfzgpmh5GYxEGwDEPhKKViZJasa7Me1lU5g5A=` (an example value). The code computes the same:

<!-- sample:pin-code -->
```csharp
private static string PinOf(X509Certificate2 certificate) =>
    Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
```

<!-- sample:pin-options -->
```csharp
private static void TrustOnlyThisKey(NetConfOptions options, string pin)
{
    options.Tls.TrustMode = NetConfTrustMode.PinnedOnly;
    options.Tls.ServerCertificatePins.Add(pin);
}
```

Take the pin from a path that you trust (the console of the device, or your certificate authority). A pin read over a
network that an attacker can reach pins the attacker.

#### Client certificates

The device authenticates the client by its certificate. That is the only credential: NETCONF over TLS has no password.

<!-- sample:credentials -->
```csharp
private static DeviceTarget DeviceWithCertificate(string host, string certificatePem, string keyPem) =>
    new(host)
    {
        Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem },
    };
```

- The certificate and key are PEM texts without a passphrase, on the target or from a credential provider. One text may hold
  both, and further certificates in it are sent as the chain. The domain options hold no certificate, and a password or a
  private key for another protocol that reaches a NETCONF call is refused (`DeviceUnsupportedException`).
- The user name is optional: the device derives it from the certificate (RFC 7589 section 7).
- **A certificate that you hold**, for example in a certificate store or a hardware module, is given by
  `ClientCertificateSelector`:

<!-- sample:certificate-selector -->
```csharp
private static void UseAStoredCertificate(NetConfOptions options, X509Certificate2 certificate) =>
    options.Tls.ClientCertificateSelector = target =>
        target.Host.EndsWith(".lab.example", StringComparison.OrdinalIgnoreCase) ? certificate : null;
```

  The selector is asked for the device of each call. A certificate that it returns **replaces** the stored credentials and the
  credential provider (the user name of the target stays), needs its private key, and stays yours: the package never disposes
  it, so it has to live as long as the connections that use it. Its thumbprint is the identity of the credentials, so two
  certificates never share a session, a lockout count or a circuit. `null` falls back to the PEM texts.
- **Windows.** The TLS stack of Windows cannot use a key that only exists in memory, so a PEM certificate is loaded again and
  its key sits in a key file of the user that runs the process while the connection lives. The file is removed when the
  connection is closed; a process that ends by a crash or a kill can leave it behind. The handshake can also add the
  intermediate certificates to the `CA` certificate store. A certificate of the selector has to have a key that the TLS stack
  can use. On Linux and macOS the client writes no key file of its own.
- A server that refuses the client certificate fails the call with `DeviceAuthenticationException`, which counts toward a
  lockout. Where the TLS alert cannot be told apart from another handshake failure, the call fails with
  `DeviceConnectionException` instead.

### 22.4 Reading

`GetAsync` returns the running configuration and the state data (`get`); `GetConfigAsync` returns one datastore
(`get-config`). The result's `Xml` is the `data` element of the reply, whole: an answer over `MaxMessageBytes` fails the call.
A filter names a subtree or an XPath expression, one of the two (RFC 6241 sections 6 and 8.9).

<!-- sample:get -->
```csharp
private static async Task<string?> ReadInterfaces(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    NetConfFilter filter = new() { Subtree = "<interfaces xmlns=\"urn:ietf:params:xml:ns:yang:ietf-interfaces\"/>" };
    NetConfResult result = await client.GetAsync(target, filter, cancellationToken); // configuration and state
    return result.Xml; // the data element of the reply
}
```

<!-- sample:get-config-xpath -->
```csharp
private static async Task<string?> ReadOneInterface(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    NetConfFilter filter = new()
    {
        XPath = "/if:interfaces/if:interface[if:name='eth0']",
        Namespaces = new Dictionary<string, string> { ["if"] = "urn:ietf:params:xml:ns:yang:ietf-interfaces" },
    };

    // An XPath filter needs the :xpath capability.
    NetConfResult result = await client.GetConfigAsync(target, NetConfDatastore.Running, filter, cancellationToken);
    return result.Xml;
}
```

`GetCapabilitiesAsync` returns what the device advertised, and `ProbeAsync` connects, exchanges the `hello` messages and
closes, returning a failure as data:

<!-- sample:capabilities -->
```csharp
private static async Task<bool> CanConfirmCommits(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    NetConfCapabilities capabilities = await client.GetCapabilitiesAsync(target, cancellationToken);
    return capabilities.SupportsCandidate && capabilities.SupportsConfirmedCommit;
}
```

<!-- sample:probe -->
```csharp
private static async Task<bool> AnswersOverNetConf(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    DeviceProbeResult probe = await client.ProbeAsync(target, cancellationToken);
    return probe.Connected;
}
```

### 22.5 Changing the configuration

Every write is judged by policy before it is sent. A write of `INetConfClient` that takes a target runs on a session of its own,
which is closed afterwards.

| Method | NETCONF operation | Capability it needs |
|---|---|---|
| `GetAsync`, `GetConfigAsync` | `get`, `get-config` | `:candidate` or `:startup` for that datastore; `:xpath` for XPath |
| `ApplyChangeAsync` | lock, edit, commit, unlock | `:candidate`, or `:writable-running` for running; see below |
| `ApplyConfirmedAsync`, `ConfirmCommitAsync`, `CancelCommitAsync` | confirmed commit | `:candidate` and `:confirmed-commit:1.1` |
| `DiscardChangesAsync` | `discard-changes` | `:candidate` |
| `CopyConfigAsync` | `copy-config` | the datastores named; `:writable-running` to copy into running |
| `DeleteConfigAsync` | `delete-config` of startup | `:startup` |
| `ValidateAsync` | `validate` | `:validate:1.1` |
| `KillSessionAsync` | `kill-session` | none |

A change that asks to validate needs `:validate:1.1`, saving to startup needs `:startup`, and `ErrorOption.RollbackOnError`
needs `:rollback-on-error`. A missing capability fails with `DeviceUnsupportedException` after the `hello`, before the
operation is sent.

#### A change as one transaction

`ApplyChangeAsync` locks the datastore, edits it, validates when you ask, commits, unlocks, and copies to startup when you
ask, all in one session. A lock does not outlive the session that holds it, so the transaction is one call.

<!-- sample:apply-change -->
```csharp
private static async Task<NetConfResult> SetMtu(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    NetConfEditRequest request = new()
    {
        ConfigXml = """
            <interfaces xmlns="urn:ietf:params:xml:ns:yang:ietf-interfaces">
                <interface><name>eth0</name><mtu>9000</mtu></interface>
            </interfaces>
            """,
        Validate = true, // needs :validate
        SaveToStartup = true, // needs :startup
    };

    // Lock, edit, validate, commit, unlock and copy to startup, all in one session.
    return await client.ApplyChangeAsync(target, request, cancellationToken);
}
```

- `ConfigXml` is what goes inside the `config` element (or a `config` element that holds it): elements in a namespace of
  their own, with `operation` attributes (`merge`, `replace`, `create`, `delete`, `remove`) of the NETCONF base namespace
  where wanted. A document type declaration is refused. A request that fails these checks throws before anything connects.
- `Target` is `Candidate` by default. On a device without a candidate, edit `Running`: lock, edit, unlock. There the client
  asks for rollback on error where the device advertises it, so that a refused edit leaves nothing behind.
- If the device refuses a step before the commit, the client discards the candidate changes and unlocks. A lock is refused
  while the candidate holds uncommitted changes (RFC 6241 section 7.5), so on a server that follows that rule the discard
  removes only this call's edits.
- If saving to startup fails after the commit, the call fails with a message that says the change was committed but not
  saved.

<!-- sample:running-only -->
```csharp
// Running is edited directly, which needs :writable-running.
private static Task<NetConfResult> SetMtuOnRunning(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken) =>
    client.ApplyChangeAsync(target, change with { Target = NetConfDatastore.Running }, cancellationToken);
```

#### Dry run

`DryRun` sends nothing and opens no connection: the result holds the plan in `PlannedText`, with the body after redaction
(cut at 4,096 characters; `(body withheld)` when it cannot be redacted). Policy, approval and the write gate are still asked.
Capabilities are not checked, because no device is contacted.

<!-- sample:dry-run -->
```csharp
private static async Task<string?> Plan(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
{
    NetConfResult plan = await client.ApplyChangeAsync(target, change with { DryRun = true }, cancellationToken);
    return plan.PlannedText; // nothing was sent, and no connection was opened
}
```

### 22.6 Confirmed commit

A confirmed commit is reverted by the device unless it is confirmed in time (RFC 6241 section 8.4). The client always uses
`persist`, so another session can confirm or cancel it with the token in `NetConfResult.PersistId`. The default timeout is
600 seconds (the workflow steps use 120); give whole seconds, at most `MaxConfirmTimeout`. A confirmed commit changes the
candidate and does not save to startup.

<!-- sample:confirmed-commit -->
```csharp
private static async Task<bool> ApplyAndConfirm(
    INetConfClient client, DeviceTarget target, NetConfEditRequest change, Func<CancellationToken, Task<bool>> stillHealthy, CancellationToken cancellationToken)
{
    // The device reverts the change unless it is confirmed within two minutes.
    NetConfResult pending = await client.ApplyConfirmedAsync(target, change, TimeSpan.FromMinutes(2), cancellationToken);
    if (await stillHealthy(cancellationToken))
    {
        _ = await client.ConfirmCommitAsync(target, pending.PersistId!, cancellationToken: cancellationToken);
        return true;
    }

    _ = await client.CancelCommitAsync(target, pending.PersistId!, cancellationToken: cancellationToken); // reverts at once
    return false;
}
```

- `ConfirmCommitAsync` locks the candidate and sends a commit with `persist-id`, because a commit takes whatever the candidate
  holds. It fails if the lock cannot be taken. `CancelCommitAsync` sends `cancel-commit` with `persist-id`.
- **The token.** You can choose it with `NetConfEditRequest.PersistToken` (16 to 256 ASCII letters, digits, `.`, `_`, `~` or
  `-`, hard to guess); otherwise the client makes one of 256 random bits. Whoever holds it can confirm or cancel the commit, so
  treat it as a secret. It is never logged or part of an intent text, and transcripts mask it.
- **Delivering a request again.** Set `ContinuePending` with the same `PersistToken`. When the device refuses the repeat,
  because the data exists already or the commit is pending, the client sends a follow-up commit with `persist-id`
  (section 8.4.1): the pending commit continues and its timer restarts. The device accepts that only for the commit that is
  pending under the token; otherwise the refusal stands. The limit: use one token for one change. A continued request whose
  edit was refused commits no edit, so a token reused for a different change would confirm the old one.

<!-- sample:continue-pending -->
```csharp
private static Task<NetConfResult> ApplyAgain(INetConfClient client, DeviceTarget target, NetConfEditRequest change, string token, CancellationToken cancellationToken) =>
    client.ApplyConfirmedAsync(
        target,
        change with { PersistToken = token, ContinuePending = true }, // the same token for every delivery of this one change
        TimeSpan.FromMinutes(2),
        cancellationToken);
```

`INetConfSession.CommitAsync(timeout)` on a held session is a confirmed commit without `persist`: only that session can
confirm it, and the device reverts when the session ends first.

### 22.7 Held sessions and the other operations

`OpenAsync` returns an `INetConfSession` for a sequence that you compose. Each method is its own governed operation, and the
disposal closes the session, which releases its locks. A held session takes the one slot of the device
([section 22.10](22b-netconf-governance-and-operations.md#2210-leases-capacity-and-session-reuse)), so dispose it soon.

<!-- sample:held-session -->
```csharp
// A failure on the way disposes the session, and the device releases the lock.
private static async Task EditByHand(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
{
    await using INetConfSession session = await client.OpenAsync(target, cancellationToken); // holds the one slot of the device

    _ = await session.LockAsync(NetConfDatastore.Candidate, cancellationToken);
    _ = await session.EditConfigAsync(change, cancellationToken);
    _ = await session.ValidateAsync(NetConfDatastore.Candidate, cancellationToken);
    _ = await session.CommitAsync(cancellationToken: cancellationToken);
    _ = await session.UnlockAsync(NetConfDatastore.Candidate, cancellationToken);
}
```

The other operations of the client, each with a `dryRun` flag:

<!-- sample:datastores -->
```csharp
private static async Task TidyDatastores(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    _ = await client.DiscardChangesAsync(target, cancellationToken: cancellationToken); // candidate becomes running again
    _ = await client.ValidateAsync(target, NetConfDatastore.Running, cancellationToken: cancellationToken);
    _ = await client.CopyConfigAsync(target, NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: cancellationToken);
    _ = await client.DeleteConfigAsync(target, cancellationToken: cancellationToken); // deletes startup, the one that can be
}
```

`DiscardChangesAsync` throws away the changes of **every** session in the candidate. `DeleteConfigAsync` deletes the startup
datastore only, the one that RFC 6241 section 7.4 allows. `KillSessionAsync` ends another session of the device, for example
the one that holds a lock:

<!-- sample:kill-session -->
```csharp
// The device releases the locks of the session that it ends.
private static Task<NetConfResult> EndTheLockHolder(INetConfClient client, DeviceTarget target, uint sessionId, CancellationToken cancellationToken) =>
    client.KillSessionAsync(target, sessionId, cancellationToken: cancellationToken);
```
