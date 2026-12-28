# NetTiller — NETCONF

## 22. NETCONF

NETCONF (RFC 6241) reads and changes the configuration and state of a network device as XML. The package
`GoldBull.NetTiller.Protocol.NetConf` carries it over TLS (RFC 7589) and adds it to a credential domain beside a
command-line protocol, or alone for a device that has no command line. This chapter takes you from the registration to a
confirmed commit, and ends with what the package does not do.

⚠️ The package is tested against a stand-in server written from the specifications. **No real device has been run against
it, and its behaviour on Windows is not verified.**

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
  same client ([section 22.13](#2213-workflow-steps-activities-and-the-orchestration)).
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
| `DetectionModules` | empty | Module name to device type; see [section 22.9](#229-capabilities-and-detection). |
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
([section 22.10](#2210-leases-capacity-and-session-reuse)), so dispose it soon.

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

### 22.8 What policy, approval, the write gate and the audit see

A call is a **typed operation** of the device operation runner
([section 4.9](04f-approval-actor-and-write-gate.md#typed-operations)): the context has the kind `Management`, the protocol
`netconf-tls`, the operation name, the access and the dry-run flag.

| Operation name | Access | Intent text |
|---|---|---|
| `netconf.get`, `netconf.get-config` | `Read` | `netconf get running interfaces`, `netconf get-config startup *` (the summary) |
| `netconf.capabilities`, `netconf.detect` | `Read` | a fixed summary |
| `netconf.apply-change`, `netconf.apply-confirmed` | `Write` | the edit, the commit and, when saving, the copy, one intent each |
| `netconf.confirm-commit`, `netconf.cancel-commit` | `Write` | `netconf confirm-commit`, `netconf cancel-commit` |
| `netconf.discard-changes` | `Write` | `netconf discard-changes candidate` |
| `netconf.copy-config`, `netconf.delete-config` | `Write` | `netconf copy-config running startup`, `netconf delete-config startup` |
| `netconf.validate`, `netconf.lock`, `netconf.unlock`, `netconf.commit`, `netconf.edit-config` | `Write` | `netconf validate candidate`, `netconf lock candidate`, and so on |
| `netconf.kill-session` | `Control` | `netconf kill-session` |

Anything that decides on access must treat `Unspecified`, and a value that it does not know, as a write. NETCONF always
states one.

**The intent grammar** is `netconf <verb> <datastore> <elements>`, in lower case:

- an edit is `netconf edit-config candidate interfaces`: at most 8 **local names** of the top elements, then `*`;
- a read names the top elements of its subtree filter, or the first step of a plain XPath path; anything else, or no filter,
  is `*`;
- a commit is `netconf commit`, or `netconf commit confirmed timeout=600`.

⚠️ No namespace, value, attribute or lower element is in the text. A rule on the intent cannot tell a `delete` from a
`merge` inside an element; decide on what is changed with an approval hook or your own checks before the call.

The write gate is asked once with every intent of the operation, before anything of it is sent (for a call that takes a
target, before a connection is opened). A refusal reaches the caller as `DeviceUnsupportedException`.

<!-- sample:write-gate -->
```csharp
private sealed class ConfirmedCommitsOnly : ISessionWriteGate
{
    public List<string> Intents { get; } = [];

    public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
    {
        Intents.AddRange(request.Writes.Select(static write => write.Text));

        // A plain commit is refused; "netconf commit confirmed timeout=120" passes.
        return ValueTask.FromResult(request.Writes.Any(static write => write.Text == "netconf commit")
            ? CommandPolicyDecision.Deny()
            : CommandPolicyDecision.Allow());
    }
}
```

**Dangerous operations.** The descriptor marks `netconf.kill-session`, `netconf.delete-config`, `netconf.discard-changes`
and `netconf.copy-config` as dangerous. They are allowed by default. Any verb of `NetTiller.Governance.DenyLists` that adds
a list, such as `ConfigureDrivers(drivers => drivers.AddDangerousCommandLists())`, also refuses all four by name
([section 4.17](04h-governance-packages.md#417-dangerous-command-lists)). Without that package, or to refuse only some of
them, match the operation name in a gate or a policy of your own:

<!-- sample:deny-dangerous -->
```csharp
private sealed class NoDangerousOperations : ISessionWriteGate
{
    private static readonly string[] _refused = ["netconf.kill-session", "netconf.delete-config", "netconf.discard-changes", "netconf.copy-config"];

    public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(request.Operation is { OperationName: { } name } && _refused.Contains(name, StringComparer.Ordinal)
            ? CommandPolicyDecision.Deny()
            : CommandPolicyDecision.Allow());
}
```

A transaction that saves to startup (`netconf.apply-change`) is not one of the four.

The connection guards (rate limit, circuit breaker, lockout) are asked for the connection. A refused client certificate
counts toward a lockout, and a refused authorization (`access-denied`) does not. The audit events carry the protocol, the
operation name and the access; metrics and spans name the protocol `netconf`.

### 22.9 Capabilities and detection

`NetConfCapabilities` holds the capability URIs, the `session-id`, the modules that the URIs name and a flag for each
capability the client uses (`SupportsBase11`, `SupportsCandidate`, `SupportsConfirmedCommit`, `SupportsValidate`,
`SupportsStartup`, `SupportsXPath`, `SupportsWritableRunning`, `SupportsRollbackOnError`, `SupportsUrl`). `Has(uri)` asks for
any other. The lists are cut at 512 entries of 256 characters, and `Truncated` says so. A client offers base 1.1 and 1.0 and
speaks chunked framing with 1.1.

**Detection.** `DetectDeviceTypeAsync` reads the module names of the `hello` and, where the device advertises a YANG library,
of that library. It looks them up in `NetConfOptions.DetectionModules` (compared exactly). Matching types come back with an
accuracy of 99, the most frequent first. A device that names modules but none of the table is `endpoint_only` with an accuracy
of 1; one that names no module, or cannot be read, has no match (warning 7103). A refusal by governance, a refused
certificate and an untrusted server are thrown.

**The table is empty.** The package ships **no row**, because a row needs the modules of a real device as its evidence.

<!-- sample:detection-row -->
```csharp
private static void DetectVendor(NetConfOptions options) =>
    options.DetectionModules["ex-vendor-system"] = "vendor_os";
```

<!-- sample:detect -->
```csharp
private static async Task<string?> DetectDeviceType(INetConfClient client, DeviceTarget target, CancellationToken cancellationToken)
{
    DeviceTypeDetectionResult detected = await client.DetectDeviceTypeAsync(target, cancellationToken);
    return detected.BestMatch; // "vendor_os", "endpoint_only" when no module matches, null when nothing could be read
}
```

### 22.10 Leases, capacity and session reuse

- **The group is `netconf-tls`**, the key of the protocol, so NETCONF does not share its slots with the command-line sessions
  of a device. The capacity is **1** per device identity. A call that finds no free slot waits `SessionAcquireTimeout` and
  then fails with `DeviceBusyException` ([section 4.6](04e-sessions-leases-and-filters.md#endpoint-leases)).
- **Reads reuse sessions.** A `get`, `get-config` or capability read takes an idle session of the same device and
  credentials, or opens one, which is kept for `SessionIdleTimeout` when the call succeeds.
- **Writes and held sessions never enter the pool.** A write opens its own session and closes it, so no lock and no broken
  session reaches a later caller. A session that failed, or that an operation failed on, is not kept either.
- **One identity per device.** The identity is `DeviceTarget.DeviceKey`, or `host:port`. Give the NETCONF and SSH targets of
  one device the same `DeviceKey`, or they count as two devices for slots, circuit breaker and lockout.
- Capabilities of a pooled session are those of its `hello`.

<!-- sample:capacity -->
```csharp
private static void TwoSlotsForNetConf(ServiceCollection services) =>
    services.Configure<EndpointPoolOptions>(pools => pools.Capacity[NetConfOptions.PROTOCOL_KEY] = 2);
```

### 22.11 Errors

An `rpc-error` of severity `error` fails the call with the exception of Core that says what it means. The message holds the
`error-tag` names that RFC 6241 appendix A defines and no other text of the device. When a reply holds several errors, the
first row of this table that applies wins.

| `error-tag` | Exception | Retriable | State of the device |
|---|---|---|---|
| `rollback-failed`, `partial-operation` | `DeviceCommitOutcomeUnknownException` | no | unknown |
| `access-denied` | `DeviceAuthorizationException` | no | untouched |
| `in-use`, `lock-denied`, `resource-denied` | `DeviceBusyException` | yes | untouched |
| `invalid-value`, `bad-element`, `unknown-element`, `unknown-namespace`, `bad-attribute`, `unknown-attribute`, `missing-attribute`, `missing-element`, `data-exists`, `data-missing`, `operation-failed`, `malformed-message` | `DeviceConfigException` | no | untouched |
| `operation-not-supported` | `DeviceUnsupportedException` | no | untouched |
| `too-big` | `DeviceOutputLimitExceededException` | no | untouched |
| any other | `DeviceProtocolException` | no | untouched |

"Untouched" turns into "unknown" for a refused edit of the running datastore without rollback on error, because a part may
have been applied. Failures of the connection:

| Situation | Exception |
|---|---|
| Server not trusted | `DeviceHostKeyException` |
| Client certificate unusable or refused | `DeviceAuthenticationException` |
| Connect, handshake or `hello` too slow | `DeviceConnectTimeoutException` |
| Connection or stream failed | `DeviceConnectionException` |
| A `hello` or reply that breaks the protocol | `DeviceProtocolException` |
| A reply over `MaxMessageBytes` | `DeviceOutputLimitExceededException` |
| No reply within `RequestTimeout` | `DeviceReadTimeoutException`, state unknown after a write |

`GetNetConfErrors()` returns the `rpc-error` elements of a failure (at most 64), and `GetNetConfLockOwner()` the session that
holds a denied lock. `NetConfResult.Errors` holds the warnings of a successful reply. These texts, like the data of a read,
are the device's own and are **not** redacted: do not log them.

<!-- sample:lock-owner -->
```csharp
private static async Task<uint?> ApplyUnlessLocked(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
{
    try
    {
        _ = await client.ApplyChangeAsync(target, change, cancellationToken);
        return null;
    }
    catch (DeviceBusyException busy) when (busy.GetNetConfLockOwner() is { } sessionId)
    {
        return sessionId; // nothing was changed; 0 means a holder that is not a NETCONF session
    }
}
```

**After the first write byte.** A write is never sent again. A failure after the request left, with no clear answer from the
device, leaves its state unknown and is not retriable. A commit that was sent and got no usable reply, whatever ended the
wait, a cancellation included, is a `DeviceCommitOutcomeUnknownException`, and `GetNetConfPersistId()` gives the token of a
confirmed commit. A confirmed commit that you do not confirm reverts at its timeout. A plain commit does not: read the device.

<!-- sample:unknown-outcome -->
```csharp
private static async Task<string?> ApplyConfirmedAndKeepTheToken(INetConfClient client, DeviceTarget target, NetConfEditRequest change, CancellationToken cancellationToken)
{
    try
    {
        return (await client.ApplyConfirmedAsync(target, change, cancellationToken: cancellationToken)).PersistId;
    }
    catch (DeviceCommitOutcomeUnknownException unknown)
    {
        // The commit was sent and no usable reply came. Read the device, then confirm with this token or let the timer revert.
        return unknown.GetNetConfPersistId();
    }
}
```

**Logs.** The package writes the event ids 7100 to 7199. No message holds text of a device or of a request.

| Id | Level | Meaning |
|---|---|---|
| 7100 | Warning | A session is closed with a lock that was not released |
| 7101 | Warning | A lock or the candidate could not be cleaned up; the session is closed |
| 7102 | Warning | A server certificate was accepted without any check |
| 7103 | Warning | The device type could not be read |

### 22.12 Transcripts, redaction and replay

With `SessionLogDirectory` set, or a transcript sink registered, the runner opens a transcript of the kind `rpc` (schema
`goldbull.nettiller.transcript/2`) for each lease, and the client records each request and reply of an operation with the
operation name and the `message-id` as correlation ([section 10.5](10b-tracing-and-transcripts.md#schema-2-sessions-of-typed-messages)).

<!-- sample:transcript -->
```csharp
private static void RecordTranscripts(NetTillerOptions options, DirectoryInfo directory) =>
    options.SessionLogDirectory = directory.FullName;
```

- The first request of a lease follows an entry with the correlation `hello` that holds the capability URIs without their
  parameters. Nothing else of the `hello` messages, and no `close-session`, is recorded.
- The content of `persist` and `persist-id` is replaced by the mask, and so is the token wherever a later message of the
  session repeats it.
- The leaves and attributes whose names `PayloadRedaction:RedactedNames` lists are masked, and the secrets of the call with
  them. A secret that sits under another name stays, so treat the files as device configuration.
- A message that cannot be read as XML, or over 1 MiB, is recorded as its length only.
- A request that gets no reply is recorded as an error with its failure kind. A dry run records nothing.

**Replay.** The recording is the format that `ReplayMessageTransport` of the testing package reads
([section 13.18](13-testing-your-app.md#1318-replaying-typed-messages)), and the package's own tests replay recordings. The
package has no verb that serves a NETCONF client from a recording.

### 22.13 Workflow steps, activities and the orchestration

`AddNetTillerNetConfSteps`, from `NetTiller.Protocol.NetConf.Workflow.Steps`, adds the steps `NetConf/GetCapabilities`,
`Get`, `GetConfig`, `ApplyChange`, `ApplyConfirmed`, `ConfirmCommit`, `CancelCommit` and `DiscardChanges`
([step catalogue](11a-registration-and-step-catalogue.md#112-step-catalogue)). `AddNetTillerNetConfActivities` adds the eight
activities of the same names ([activity catalogue](durable-task/activities.md#activity-catalogue)), and
`AddNetTillerNetConfOrchestrations` the orchestration `NetConf/ApplyWithVerification`, which applies a confirmed commit, reads
it back and confirms or cancels it ([orchestrations](durable-task/orchestrations.md#orchestrations)). Each needs
`UseNetConfProtocol` on the credential domain of the same key, and each step is a whole transaction.

⚠️ The persist token is kept in the workflow and orchestration history, because the confirm step needs it: anyone who can
read the history can confirm, cancel or continue that commit until it ends.

### 22.14 Limits

What NETCONF in this release does not do, and what the chapter does not claim:

- **No NETCONF over SSH.** Only the TLS carrier (port 6513) is offered.
- **No notifications** (RFC 5277) and **no YANG-push**: nothing is subscribed to.
- **No `with-defaults`** (RFC 6243): a read returns what the device reports by default.
- **A lock does not outlive its session.** A transaction is one call, one step or one activity, or one held session.
- **No custom RPC.** Only the operations of this chapter are offered; a vendor operation cannot be invoked. There is also no
  `copy-config` from a URL or an inline document, no partial lock, no `get-schema` (RFC 6022), no NMDA operations (RFC 8526)
  and no call home (RFC 8071).
- **No schema.** The client reads no YANG module and cannot check a configuration before the device does.
- **Policy sees top element names only** ([section 22.8](#228-what-policy-approval-the-write-gate-and-the-audit-see)).
- **Real devices are not verified.** The deviations of a particular device are **not documented here**; a deviation will be
  written down when a run against it shows it.
- **Windows is not verified**, the user key file of a PEM certificate included
  ([section 22.3](#223-tls-trust-modes-pins-and-client-certificates)).
