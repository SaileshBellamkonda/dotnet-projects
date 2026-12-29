# NetTiller — NETCONF: governance, errors and limits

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
- **Real devices are not verified.** One server, Netopeer2 2.2.35, has been run against: the pinned TLS connection,
  capabilities, a subtree read, a confirmed commit of one leaf and its revert when it is not confirmed. The deviations of a
  particular device are **not documented here**; a deviation will be written down when a run against it shows it.
- **Windows is not verified**, the user key file of a PEM certificate included
  ([section 22.3](22a-netconf.md#223-tls-trust-modes-pins-and-client-certificates)).
