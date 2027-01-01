# NetTiller — Governance packages

### 4.15 Optional governance packages

`NetTiller.Core` ships the contracts of governance and the reference command policy. Five packages implement more, one per
feature. Each references `NetTiller.Core` only, declares no `PackageReference`, is AOT compatible, and is added with verbs of its
own. There is no aggregate verb (no `AddGovernance`), and no other product package, workflow step, activity or application host of
the repository references one: a host adds the package reference and calls the verbs, and a host that registers none behaves as
without them.

| Package | Verbs (builder) | What it registers | Key; configuration section | Details |
|---|---|---|---|---|
| `NetTiller.Governance.PolicyEngine` | `AddPolicyEngine`, `UpdatePolicyEngine`, `RemovePolicyEngine` (`IGovernanceBuilder`) | A command policy and a session write gate over one rule set | `policy-engine`; `NetTiller:Governance:PolicyEngine` | [4.16](#416-the-policy-engine) |
| `NetTiller.Governance.DenyLists` | `AddDangerousCommandLists`, `UpdateDangerousCommandLists`, `RemoveDangerousCommandLists` (`IDriversBuilder`) | A list per platform, a command policy and a session write gate | `extension.<platform>.dangerous-commands`; `NetTiller:Governance:DenyLists` | [4.17](#417-dangerous-command-lists) |
| `NetTiller.Governance.Approval` | `AddCallbackApproval`, `RemoveCallbackApproval` (`IGovernanceBuilder`) | An approval hook over a delegate of the host | `callback-approval`; none | [4.18](#418-callback-approval) |
| `NetTiller.Governance.AuditChain` | `AddHashChainedAudit`, `RemoveHashChainedAudit` (`IGovernanceBuilder`) | A hash-chained audit sink | `hash-chained-audit`; `NetTiller:Governance:AuditChain` | [4.19](#419-the-hash-chained-audit) |
| `NetTiller.Resilience` | `Add...`, `Update...`, `Remove...` for `TokenBucket`, `CircuitBreaker` and `LockoutGuard` (`IGovernanceBuilder`); `UseConnectRetryPolicy`, `UpdateConnectRetry` (`INetTillerBuilder`) | Three connection guards, and the connect retry | `token-bucket`, `circuit-breaker`, `lockout-guard`; no section for the guards | [4.20](#420-the-connection-guards-of-nettillerresilience), [4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool) |

Every governance and guard verb belongs to the whole container, so a call from the builder of a keyed domain applies to every
credential domain, which the feature log records as information. The connect retry verbs are the exception: they belong to a
credential domain. A feature is added once. For the verbs on `IGovernanceBuilder`, a `Remove` of something that is not in force is
information and an `Update` of something that is not in force is a problem that fails the start of the host
([section 2](02a-layering-and-feature-model.md#2-projects-packages-and-layering)). The owner recorded in the feature log is the name of the package
(`GoldBull.NetTiller.Resilience` for the guards).

```csharp
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance
        .AddPolicyEngine()
        .AddCallbackApproval(ApproveAsync)                                   // an ApprovalCallback of the host
        .AddHashChainedAudit(() => new FileStream(auditPath, FileMode.Append, FileAccess.Write, FileShare.Read))   // a new or empty file (4.19)
        .AddTokenBucket()
        .AddCircuitBreaker()
        .AddLockoutGuard())
    .ConfigureDrivers(drivers => drivers.AddDangerousCommandLists());
```

The policy engine and the deny lists register their policy and gate as internal types, so a host does not hand such a gate to
`DeviceConnectionOptions.WriteGate` and cannot name either type in `RemoveSessionWriteGate<T>` or `RemoveCommandPolicy<T>`.
`RemovePolicyEngine` takes out the policy and gate of the engine. `RemoveDangerousCommandLists` takes out only the list of one
platform; the policy and gate of the deny lists stay registered and allow a platform that has no list.

### 4.16 The policy engine

`NetTiller.Governance.PolicyEngine` (namespace `GoldBull.NetTiller.Governance.PolicyEngine`) decides by role, device type, site,
operation, access and command text whether a command is allowed, denied or allowed only after approval. `AddPolicyEngine()` registers one
rule set as both a command policy and a session write gate, so the same rules judge the client calls
([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)) and the text a session writes
([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)). `UpdatePolicyEngine` changes the options and `RemovePolicyEngine` takes out what
the other two registered.

```csharp
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance
        .AddPolicyEngine()
        .UpdatePolicyEngine(options =>
        {
            options.Rules.Add(new PolicyRule { Effect = PolicyEffect.Deny, ReasonCode = "change.reload", Commands = { "^reload" } });
            options.Rules.Add(new PolicyRule { Effect = PolicyEffect.RequireApproval, ReasonCode = "change.interface", Roles = { "operator" }, Commands = { "^shutdown$" } });
        }));
```

**Options** (`PolicyEngineOptions`). They are bound from `NetTiller:Governance:PolicyEngine`
(`DefaultEffect`, `IgnoreCase`, `MaxPatternLength`, `MatchTimeout`, `Rules:<n>:Effect`, `Rules:<n>:Commands`, and so on) and
validated when the host starts; a failure names the rule and the list index and never quotes a pattern. The rules are fixed when
the container first builds them.

| Option | Default | Meaning |
|---|---|---|
| `Rules` | empty | The rules (`PolicyRule`) |
| `DefaultEffect` | `Allow` | The verdict of a command that no rule matches: `Allow` or `Deny` |
| `IgnoreCase` | `true` | Whether the patterns ignore case |
| `MaxPatternLength` | 256 | The longest pattern, 1 to 1024 characters |
| `MatchTimeout` | 1 s | The longest one match may take: more than zero and at most 5 seconds |

| `PolicyRule` member | Meaning |
|---|---|
| `Effect` | `Allow`, `Deny` or `RequireApproval`; required |
| `ReasonCode` | The code of the rule; the default of the effect (`policy.allowed`, `policy.denied`, `policy.approval-required`) when `null` |
| `Roles` | The actor holds one of them (exact and case-sensitive). A rule on a role never matches an anonymous caller (restrict those with `DefaultEffect = Deny`) |
| `DeviceTypes` | Base device type keys of platforms (no protocol suffix), compared ignoring case. A suffix or a typo matches nothing, so such a rule has no effect and nothing reports it |
| `Sites` | Patterns over the host of the call |
| `Operations` | `DeviceOperationKind` values of the client call |
| `Access` | `Read`, `Write`, `Control` or `Subscribe`: what the call may do to the device (below) |
| `Commands` | Patterns over the text of one command |

A rule matches when every kind of condition it names holds (one entry of a list is enough); a rule with no condition matches
everything. Patterns run on the linear-time engine with the invariant culture and are searched for, so anchor with `^` and `$` to
match a whole text; a command is trimmed of white space first. A pattern that the linear-time engine cannot run is refused, and a
match that does not finish within `MatchTimeout` denies with `policy.timeout`.

**Read-only mode.** A [typed operation](04f-approval-actor-and-write-gate.md#typed-operations) has the kind `Management`, so
a rule that lists only kinds of the command line in `Operations` does not cover it. To hold devices read-only, deny on the
access instead:

```csharp
options.Rules.Add(new PolicyRule
{
    Effect = PolicyEffect.Deny,
    ReasonCode = "change.read-only",
    Access = { DeviceOperationAccess.Write, DeviceOperationAccess.Control },
});
```

An unspecified access counts as a write, except for the operation kinds that only read: `GetConfig`, `TestConnection` and
`DetectDeviceType`. A call of the command line says nothing about its access, so this rule refuses a `show` command too. A
session that a caller holds is of the kind `Open` at the write gate, so everything sent through it counts as a write. A
configuration read with a command that the caller chose (`ConfigRetrievalOptions.Command`) has the access `Write`,
because the command can do anything, so this rule refuses it; the read with the built-in command of the platform passes.

**Rules on typed operations.** 🧪 `TypedOperationRule` is a `PolicyRule` with two more conditions, `Protocols` (protocol
keys, ignoring case) and `OperationNames` (globs over the operation name: `*` stays inside one dot-separated segment and a
trailing `.*` takes the rest). A call of the command line has neither, so it matches no rule with one of them. The two
lists are experimental (`GBNP0003`); `Access` is stable. The protocol of RESTCONF is `restconf` and its operations are
`restconf.get`, `restconf.put`, `restconf.edits` and so on ([section 19.6](19-restconf.md#196-what-policy-approval-the-write-gate-and-the-audit-see)). Code adds such a rule to
`Rules`, configuration lists it under `TypedRules`
(`NetTiller:Governance:PolicyEngine:TypedRules:0:OperationNames:0`).

```csharp
#pragma warning disable GBNP0003
options.Rules.Add(new TypedOperationRule
{
    Effect = PolicyEffect.Deny,
    ReasonCode = "change.interfaces",
    Protocols = { "acme-api" },          // an illustrative protocol
    OperationNames = { "interface.*" },
});
#pragma warning restore GBNP0003
```

**Which rule wins.**

- A denial beats a request for approval, which beats an allowance, however specific the rules are. An allowance never lifts a
  denial, so an exception to a denial cannot be written as a rule.
- Among the rules of the winning effect, the reason code comes from the one with most kinds of condition, then from the code that
  sorts first. The order of the rules never matters.
- A request with several commands is as restricted as its most restricted command and gets the code of the first command that is
  that restricted. If its commands need approval under different codes it is denied with `policy.approval-mixed`, so that no
  command of a batch runs before a later one is refused.
- A command that no rule matches gets `DefaultEffect`. With `Deny` the rules become a list of what is allowed, and every write that
  no rule allows is refused: a command, a configuration line, the configuration-mode command, a commit comment, a save, an upload. A
  request with no command (an empty batch, a configuration send with no lines) is judged by the rules without a `Commands`
  condition.

**Where a rule applies.** The command policy is asked only for `SendCommandAsync`, `SendCommandsAsync`, `SendConfigAsync` and a
configuration read with a command of the caller. The write gate judges every write with the text it has (a save is the empty text, a
commit its comment, an upload `Put <path>`), with the `Operation` of the client call. So a rule whose `Operations` name
`TransferFile`, `Execute` or `Open` applies at the gate only, one that names `TestConnection` or `DetectDeviceType` never applies,
and a rule on an operation guards that operation alone, not the same text sent through another one. A write with no call context (a
session that no client call serves) meets restrictions (deny, require approval) that have a condition on the role, site, operation,
access, protocol or operation name, and does not meet allowances that have one.

**Approval.** A require-approval verdict at the pre-flight goes to the approval hooks, which must confirm the code
([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). The write gate then allows a write that needs approval only when the code
of its rule is among the approved codes of the call, and otherwise refuses it with `policy.approval-not-granted`; a denial is
reported before a missing approval. A require-approval write is therefore always refused where no policy asked first: in
`ExecuteAsync` (which stands for a step of the product), on a session opened by hand or leased, and for an upload, which is gated
before the hooks. A save or a commit comment that a require-approval rule matches is refused unless the same code was approved for
the commands of the call. A human approval is bounded by `NetTillerOptions.ApprovalTimeout` (30 seconds by default); the engine adds
no wait of its own.

A rule judges text, so it is not authorization: keep the authorization of the device in force. A raw write is not validated, so a
control character in it can keep a pattern from matching.

### 4.17 Dangerous command lists

`NetTiller.Governance.DenyLists` (namespace `GoldBull.NetTiller.Governance.DenyLists`) attaches a list of dangerous commands to
platforms as platform data (`extension.<platform>.dangerous-commands`) and refuses a command on the list of the platform of the call
with `deny-list.dangerous-command`. The verbs are on `IDriversBuilder`, so they are called inside `ConfigureDrivers`, not
`ConfigureGovernance`. The package references no driver.

| Verb | Effect |
|---|---|
| `AddDangerousCommandLists()` | Attaches the library list of every platform that has a driver in the container and skips the others |
| `AddDangerousCommandLists(deviceType, list)` | Attaches a list of your own. It is strict: a device type that no driver is registered under (a typo, an alias made with `AddAlias`) fails the start of the host; an alias that the platform declares is accepted |
| `UpdateDangerousCommandLists(deviceType, list)` | Replaces the list in force; a start-up problem when there is none |
| `RemoveDangerousCommandLists(deviceType)` | Takes the list out; information when there is none |

A second `Add` of an equal list changes nothing and of a different list is a start-up problem (use `Update`), so a list of your own
for a platform that has a library list is an `Update`. Removing a driver removes its list. The `Add` verbs also register, once, a
command policy, two session write gates (command lines and typed operations) and the options; `Remove` takes out the list only,
and the command policy and the gate of command lines then allow that platform.

```csharp
.ConfigureDrivers(drivers => drivers
    .AddDangerousCommandLists()
    .UpdateDangerousCommandLists("linux", new DangerousCommandList { Commands = ["reboot", "sudo reboot", "mkfs"] }))
```

**Matching** (`DangerousCommandList.Denies`). A text is judged line by line. A line is denied when, after its leading white space, it
**starts** with a command of the list: the case is ignored, a run of white space stands for each space, and the match ends at the
end of the line or at white space. Nothing else is understood: an abbreviation (`wr er`), a command after a separator
(`uptime; reboot`), a command given by its path or through another command (`sudo -n reboot` unless listed), or flags in another
order are not matched. A control character in a raw write can also keep a command from matching. A list guards against a slip of the
hand and is no barrier to a user who means to get round it.

**What it covers.** The policy judges the commands of `SendCommandAsync`, `SendCommandsAsync`, `SendConfigAsync` (the
configuration-mode command included) and a configuration read with a command of the caller. The write gate judges the command, line,
configuration-mode command, raw and save writes of a session, so `ExecuteAsync`, an open session and the steps and activities of the
product are covered; it does not judge a commit comment or an upload. In an `ExecuteAsync` batch the writes are judged one by one,
so the commands before the refused one have already run.

**Typed operations.** A typed operation of an endpoint protocol has a name. The second gate refuses one that writes, with
`deny-list.dangerous-command`, when its name matches a pattern of `DangerousOperations` in the descriptor of its protocol
(`*` inside one dot-separated segment, a trailing `.*` for the rest). The patterns come from the protocol package, not from
this package. RESTCONF, the one protocol package that ships, declares none, so this gate never refuses a RESTCONF operation by its name;
the rules on its intent text do ([section 19.6](19-restconf.md#196-what-policy-approval-the-write-gate-and-the-audit-see)). An operation without write intents does not reach a write gate.

**The library lists.** 14 platforms have one. The lists of `linux`, `nokia_srl` and `vyos` are not marked `Unverified`: an
integration test runs every entry against a lab device and shows that the gate refuses it, not that the device knows the command.
The other 11 are marked `Unverified`: drafts checked against neither a device nor the documentation of the vendor, so read one
before relying on it. `generic`, `frr` and `endpoint_only` (which takes no command) ship no list; an alias
of a platform (`cisco_xe`) answers with the list of its platform.

| Platform | Unverified | Commands |
|---|---|---|
| `arista_eos` | yes | `reload`, `write erase`, `erase startup-config` |
| `cisco_asa` | yes | `reload`, `write erase`, `clear configure all`, `format` |
| `cisco_ios` | yes | `reload`, `write erase`, `erase startup-config`, `erase nvram:`, `erase flash:`, `format`, `delete /force` |
| `cisco_nxos` | yes | `reload`, `write erase`, `format` |
| `cisco_xr` | yes | `reload`, `format` |
| `fortinet` | yes | `execute reboot`, `execute shutdown`, `execute factoryreset`, `execute formatlogdisk` |
| `huawei`, `huawei_vrpv8` | yes | `reboot`, `reset saved-configuration`, `format`, `delete /unreserved` |
| `juniper_junos` | yes | `request system zeroize`, `request system reboot`, `request system halt`, `request system power-off`, `load factory-default` |
| `linux` | no | `reboot`, `poweroff`, `halt`, `shutdown`, `init 0`, `init 6`, `rm -rf /`, `rm -rf /*`, `mkfs`, `mkfs.ext4`, `mkfs.xfs`, `mkfs.btrfs`, `mkfs.vfat`, `systemctl reboot`, `systemctl poweroff`, `systemctl halt`, `telinit 0`, `telinit 6`, and each of these with `sudo` in front |
| `mikrotik_routeros` | yes | `system reset-configuration`, `system reboot`, `system shutdown`, each with and without a leading `/` |
| `nokia_srl` | no | `tools platform chassis reboot` |
| `paloalto_panos` | yes | `request restart system`, `request shutdown system`, `request system private-data-reset` |
| `vyos` | no | `reboot`, `poweroff`, `delete system image` |

`DenyListsOptions` (`NetTiller:Governance:DenyLists`) bounds every attached list when the host starts: `MaxPatternLength` (default
128) and `MaxPatternsPerList` (default 64), each from 1 to 1024. A list itself holds at least one command, each one line of printable
text.

### 4.18 Callback approval

`NetTiller.Governance.Approval` (namespace `GoldBull.NetTiller.Governance.Approval`) turns a delegate of the host into an approval
hook:

```csharp
public delegate ValueTask<ApprovalDecision?> ApprovalCallback(DeviceOperationContext context, CancellationToken cancellationToken);
```

`AddCallbackApproval(callback)` and `RemoveCallbackApproval()` are on `IGovernanceBuilder`. There are no options and no
configuration section; the time limit is `NetTillerOptions.ApprovalTimeout`. The hook behaves as any approval hook
([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)):

- The callback is asked for every operation kind, reads included, with an empty `ApprovalReasonCodes` when no policy asked for
  approval. `Execute` is asked once with no command counted, and work on an open session is not asked. It sees no command text, so
  an approval binds a reason code, not a text.
- To approve a request that a policy wants approved, return `ApprovalDecision.Approve(codes)` with the codes you approve. Only the
  codes that were asked and that you listed are reported, in the order asked. `ApprovalDecision.Allow()` approves nothing, so such a
  request is refused with `policy.approval-unconfirmed`. Every hook of the container must confirm each code, so another hook that
  merely allows blocks the approval, whatever the order.
- A denial keeps your reason code, which reaches the message of the exception and the `Denied` audit event, and drops any codes
  listed.
- It fails closed: a callback that throws, answers `null` or cancels itself denies with `approval.failed`, and one that has not
  answered within `ApprovalTimeout` with `approval.timeout`.
- A require-approval write on an `Execute`, open-session, step or upload path is refused by the write gate, because no hook is asked
  to approve it there.
- `DeviceOperationContext.Items` is a free-form bag that `NetTiller.Core` never reads: what a callback writes there changes neither
  the approval nor the gate nor the audit.

The same delegate added again changes nothing. Another delegate is a start-up problem on the `governance` seam (key
`callback-approval`): the first one stays in force, and the problem fails the start of the host. Remove the approval first to
replace its callback.

### 4.19 The hash-chained audit

`NetTiller.Governance.AuditChain` (namespace `GoldBull.NetTiller.Governance.AuditChain`) is an audit sink
([section 10.7](10c-health-and-audit.md#107-audit-events)) that writes each event as one line of a chain of hashes, so that an edit of the file can be
found.

```csharp
// The destination of a new chain is a new or empty file; keep status.Head outside it.
.ConfigureGovernance(governance => governance.AddHashChainedAudit(
    () => new FileStream(auditPath, FileMode.Append, FileAccess.Write, FileShare.Read)));

// To go on with a chain after a restart, verify the old destination and pass its head.
// AuditChainVerification old = await AuditChainVerifier.VerifyAsync(readStream, ct);
// governance.AddHashChainedAudit(openForAppend, old.Head);
```

**Verbs and registration.** `AddHashChainedAudit(Func<Stream> destination)`, `AddHashChainedAudit(Func<Stream> destination,
AuditChainHead continueFrom)` and `RemoveHashChainedAudit()`. They register the sink and `IAuditChainStatus`. The first call
decides: the same destination delegate with an equal head, through either overload, changes nothing; another destination or head
(a lambda written twice is another delegate) is a start-up problem and only the first factory is ever called. `Remove` undoes
exactly what `Add` registered. The only option is `AuditChainOptions.MaxPendingRecords` (default 1024, 1 to 65536), bound from
`NetTiller:Governance:AuditChain`.

**The destination.** The factory is called at the first record, and the sink then owns the stream: it flushes after every record
and disposes it with the container. The package never touches the file system, so opening the file for appending is the host's job,
and a path must never come from untrusted input. A stream that can be sought is written at its end, whatever its position; one that
cannot is written where it is. A chain that starts at the genesis refuses a seekable destination that holds data. A factory that
throws, a stream that cannot be written, measured or positioned, or such a refusal, is a failed open: the stream is disposed, and
the factory is asked again at the next record. One writer per destination: a second writer forks the chain.

**The record.** One line of JSON (UTF-8, LF), at most 16384 bytes, with exactly these members in this order: `index`,
`previousHash`, `timestamp`, `kind`, `host`, `port`, `deviceType`, `identity`, `credentialDomain`, `transport`, `commandCount`,
`isDryRun`, `outcome`, `failureKind`, `sequence`, `actor`, `reasonCode`, `durationTicks`, `hash`. The index is the position in the
chain, not `AuditEvent.Sequence`. The hash is plain SHA-256 (no key) over, in this order, the 32 bytes of the previous hash, the
format tag `GoldBull.NetTiller.AuditChain/1` (written as a text; inside the hash only, not in the line) and every member from `index`
to `durationTicks` except `previousHash`, which enters only as those 32 bytes: texts as a 4-byte big-endian length and their
strict UTF-8 (`null` has the length `0xFFFFFFFF`), numbers as 8 bytes big-endian, the flag as one byte. Enums are written by
name, the timestamp in UTC round-trip form, the duration in ticks. The hash before the first record (the genesis) is 64 zeros.

**Formats `/1` and `/2`.** The record above is of format `/1`. An event that has a `Protocol`, an `OperationName` or an
`Access`, which a [typed operation](04f-approval-actor-and-write-gate.md#typed-operations) and a configuration read with a
command of the caller have, is written in format `/2`: the members `protocol`, `operationName` and `access` follow `reasonCode`, all three present (`null` for one without
a value), the hash covers them and the format tag is `GoldBull.NetTiller.AuditChain/2`. Every other record is written
exactly as before. One chain can hold both formats, and the verifier reads both. A line does not name its format: the
tag is inside the hash, so a record that gains or loses the three members does not verify. A verifier of
3.0.0-alpha.3 or earlier reports a `/2` record as `Malformed`, so verify a chain with a package at least as new as the one
that wrote it. A chain of either format holds hashes and no signature.

**What a returned call means.** The record was appended and flushed. Waiting calls and the record being written are lost on a crash,
and what a flush reaches is the stream's own matter. `MaxPendingRecords` bounds the calls that wait or write at once. An append that
has started is finished even after the audit filter gave up on it (`SessionCloseTimeout`), so a `Started` record can exist for an
operation that was refused. The writes are serialized, so one hung write delays every audited operation up to that bound.

| What happens | Event of a start (`Started`, written by a fail-closed domain and for every stream) | Any other event |
|---|---|---|
| The destination cannot be opened, a write or flush fails, the chain stopped after such a failure, or the wait is cancelled | throws | throws |
| The pending records are at the limit, the sink is disposed, or the record cannot be made (text that is not valid Unicode, a record over the limit) | throws | dropped without a throw |

Every drop and throw is counted in `DroppedRecords`. A throw reaches the core as for any sink (the Warning 11000, and in a
fail-closed domain a refused operation for the start); a drop without a throw is logged by nobody. A write or flush that failed
stops the chain until the container is started again (`IsFaulted`). An unpaired surrogate in the host, identity, device type or
credential domain of a device therefore drops every event of that device, and a fail-closed domain refuses its operations.

**Status and disposal.** `IAuditChainStatus` has `Head`, `DroppedRecords`, `PendingRecords`, `IsFaulted` and `AbandonedStreams`.
No health check of NetTiller reads it, so a host that must know of a faulted or dropping chain watches it. Disposal waits at most 5
seconds (on the `TimeProvider` of the container) for the record being written; after that it returns and leaves the destination
neither flushed nor disposed, counted in `AbandonedStreams`; only the first disposal does anything. Calls that were still waiting find the sink disposed when their turn
comes and are dropped and counted.

**Verifying.** `AuditChainVerifier.Verify(IEnumerable<string> records)` and `VerifyAsync(Stream records, ct)` return an
`AuditChainVerification`: `IsValid`, `Failure` (`None`, `Malformed`, `IndexMismatch`, `LinkMismatch`, `HashMismatch`),
`FirstBadIndex` (zero-based position, `null` when valid), `Head` (count and hash of the valid records), `ValidByteLength` (their
bytes with line endings, LF or CR LF; for lines given as strings each is its UTF-8 bytes plus one) and a fixed `Message` that never
quotes a record. An edited record is a `HashMismatch`; a deleted, inserted, repeated or moved one an `IndexMismatch` or
`LinkMismatch`. No records verify as the genesis. Reading is strict: no extra, missing, repeated or reordered member, nothing after
the object and numbers only in their canonical form; other escapes or white space around the same values still verify.

**Restart and repair.** Keep `Head` somewhere other than the destination. To continue, verify the destination and pass `Head` to the
overload. If the last line is torn, cut the destination to `ValidByteLength` first. A tear that lost only the final LF verifies,
so check that the destination ends with an LF before appending, or the next record is glued to the last. Cut only for one partial
last line: a failure further up, an edit or a byte-order mark (a malformed first record, valid length zero) would delete every later
record, so keep a copy and look first.

**What a chain cannot say.** A chain on its own shows that the lines the verifier sees agree with one another, not who wrote them,
that they are complete or that nothing was removed: removing the tail, or editing a record and chaining the rest again, is invisible
without a head kept elsewhere, and whoever can write the file can append a record or write a whole chain. A start with no end record
means the outcome is unknown, never that the operation did not run: a dropped end event leaves no trace in the file, only the
in-memory count.

### 4.20 The connection guards of NetTiller.Resilience

`NetTiller.Resilience` ships three connection guards ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)), each added, tuned and removed with
its own verbs on `IGovernanceBuilder`, in the namespaces `GoldBull.NetTiller.Resilience.TokenBucket`, `.CircuitBreaker` and
`.Lockout`. A refusal is an ordinary guard refusal, and several guards are asked in the order they were added. The guards have **no
configuration section**: set their options with the `Update` verb or `services.Configure<TOptions>`; they are validated when the host
starts. All state is in memory, per process, and is not shared with other processes. Where another package holds the key of a guard in
the feature log, `UpdateTokenBucket` and `UpdateCircuitBreaker` register nothing, and each `Remove` verb takes out only what this
package registered.

```csharp
.ConfigureGovernance(governance => governance
    .AddTokenBucket().UpdateTokenBucket(options => options.Burst = 10)
    .AddCircuitBreaker()
    .AddLockoutGuard())
```

Common rules:

- A session that the pool hands out again, and a session built by hand, make no attempt, so no guard sees them. Each repeat of a
  connect retry is an attempt.
- A device is the identity of the call (the trimmed device key, else `host:port`), compared ignoring case. It is not canonical: a
  name, an address and a device key of one machine are separate entries.
- The tables are bounded. A full table makes room for a new key only by replacing an entry that is idle (see each guard). When none
  can be replaced, the circuit breaker and the lockout guard do not track the new key (it passes, they fail open), and the token
  bucket refuses it.

**Token bucket** (`AddTokenBucket`). One bucket per credential domain, site and device (domain compared exactly; site and device
ignoring case), and one more for each endpoint protocol used with the device, so polling over one protocol cannot use up the
attempts of another. An attempt takes a token; one token returns every `RefillInterval`, up to `Burst`. Time is measured on the
`TimeProvider` of the container in whole tokens, with the interval rounded up to whole ticks. A clock that goes back is counted from
the new time: it earns no tokens for the distance and does not wait for the clock to catch up.

| `TokenBucketOptions` | Default | Meaning |
|---|---|---|
| `Burst` | 5 | The most tokens of a bucket, 1 to 1000 |
| `RefillInterval` | 1 s | The time per token, 1 millisecond to 1 hour |
| `MaxKeys` | 10000 | The most buckets, 1 to 1000000 |
| `SiteOf` | `null` | `Func<PolicyContext, string?>` that names the site of a call; `null`, empty or white space is no site |

🧪 `TokenBucketProtocolOptions.PerProtocol` gives the buckets of a protocol their own `Burst` and `RefillInterval` (a value
left `null` is that of `TokenBucketOptions`). It is experimental (`GBNP0003`), a type of its own and not part of
`TokenBucketOptions`; set it with `services.Configure<TokenBucketProtocolOptions>`. Every bucket counts toward `MaxKeys`.

```csharp
#pragma warning disable GBNP0003
services.Configure<TokenBucketProtocolOptions>(options =>
    options.PerProtocol["acme-api"] = new TokenBucketProtocolLimit { Burst = 20 });
#pragma warning restore GBNP0003
```


- Refusals, all `Busy`: `ratelimit.exhausted` (no token), `ratelimit.saturated` (the table is full and no bucket is full again),
  `ratelimit.failed` (the guard could not decide, for example `SiteOf` threw).
- A refused attempt costs nothing. An attempt that was allowed but never made (a later guard refused it) gets its token back. A
  connected, failed or cancelled attempt keeps it, because the outcome cannot tell whether the device was contacted.
- `SiteOf` must be quick, free of side effects and stable: it runs again when the attempt ends to find the bucket of the refund. A
  different answer returns a token to another bucket, and a new answer each time gives every attempt its own bucket, limits nothing
  and fills the table.
- Only a bucket that is full again is dropped from a full table. A used bucket stays until then, up to `Burst` times
  `RefillInterval` (about 42 days at the largest settings), so `MaxKeys` must exceed the number of devices connected to within that
  time. A search that finds no room is remembered until the first bucket can be full, so further new devices are refused without a
  search; a token given back or a clock that goes back ends that.
- The bucket of a device is shared by all callers, so any caller can use up the attempts of the others. There is no limit per site
  or per domain, and none across processes.
- One untagged counter, `nettiller.ratelimit.rejected`, counts every refusal, exhausted, saturated and failed alike, so there is no
  series per reason. The Warning 14001 `TokenBucketSaturated` says that saturation began.

**Circuit breaker** (`AddCircuitBreaker`). One circuit per device (no credential domain), and one more for each endpoint
protocol used with it, closed, open or half-open. A management service that is switched off therefore does not open the
circuit of the command line. Each circuit counts toward `MaxTrackedDevices`.

| `CircuitBreakerOptions` | Default | Meaning |
|---|---|---|
| `FailureThreshold` | 5 | The failed connects that open a circuit, 1 to 100 |
| `Cooldown` | 30 s | How long it stays open: more than zero, at most 1 hour |
| `MaxTrackedDevices` | 16384 | The most devices tracked, 1 to 100000 |

- Only a `ConnectFailed` or `ConnectTimeout` outcome counts, and the count never ages. A connection, a rejected host key, a
  refused authorization (`AuthorizationDenied`) or an authentication failure that the device itself reported
  (`IsDeviceRefusal`) shows that the device answered: it clears the count of a
  closed circuit and closes a half-open one. Everything else is neutral: a busy device, a cancellation, a read timeout, a refusal by
  another guard, an unclassified failure, and a login that failed before it reached the device (such as an unresolved secret).
- An open circuit refuses with `circuit-breaker.open` (`Busy`) for the cooldown. Then it is half-open and lets **one** probe through:
  success or an answer closes it, a connect failure opens it again, and a neutral outcome hands the probe to the next attempt. An open
  circuit learns nothing from attempts allowed before it opened, and a half-open one only from its probe. A probe has no time limit
  of its own.
- A full table replaces, for a device that fails for the first time, the longest-unchanged entry that has not changed for a cooldown
  and has no probe in flight.
- It counts `nettiller.circuit.transitions` with the tag `outcome`: `opened` (a re-opening after a failed probe included),
  `half_opened` (only when an open circuit admits its probe; a probe that is given back and replaced counts nothing) and `closed`
  (only for a half-open circuit; clearing a closed circuit counts nothing). It also counts `nettiller.circuit.overflows`, and logs
  the Warning 14002 `CircuitOpened` (not for a re-opening), 14003 `CircuitClosed` (Information) and the Warning 14004
  `CircuitUntracked`.

**Lockout guard** (`AddLockoutGuard`). Counts, per device and credential fingerprint (not the credential domain), the **consecutive
refusals by the device** (outcomes with `IsDeviceRefusal`), and refuses the pair for a cooldown once there are `MaxRefusals` of them,
with `lockout.active` and `ConnectionRefusal.LockedOut`, so the caller gets a `DeviceAuthenticationException` of the kind
`LockoutGuard`. The protocol is not part of the key: refusals over the command line and over endpoint protocols count
together, and a locked pair is locked for all of them.

| `LockoutGuardOptions` | Default | Meaning |
|---|---|---|
| `MaxRefusals` | 3 | The refusals that lock a pair, 1 to 100 |
| `Cooldown` | 15 min | How long it stays locked, 1 second to 24 hours |
| `MaxTrackedEntries` | 16384 | The most pairs tracked, 1 to 65536 |

- The count is **kept** after the cooldown, so the next refusal locks the pair again at once. A refusal that arrives during the
  cooldown neither counts nor extends it. The count is cleared by a connection with the pair or by `ILockoutGuard.Reset(device)`
  (every pair of the device; the name is trimmed). `ILockoutGuard` is resolved from the container, where `AddLockoutGuard` registers
  it. Other credentials are not a reset: they have another fingerprint and make a new pair with a count of its own, and the old pair
  keeps its count and its lock. A count never decays with time. Attempts already allowed before the count reached the limit still
  run, and an outcome whose observation fails is not counted.
- What counts: an authentication failure of the SSH library (a jump host refusal and an authentication-server outage included), a
  login dialog that was refused or asked for the credentials again, a refused firewall login. Not counted: timeouts, cancellations,
  an expired password, a disconnect.
- One SSH attempt can try a key, a password and keyboard-interactive and counts once, so a limit of 3 can mean nine failed logins on
  a device that counts each method.
- The fingerprint covers the target's own credentials, not those of a jump host (they come from the SSH options): a bastion refusal
  counts against the target pair, and after the bastion password is rotated each target needs `Reset`. A key replaced in place keeps
  its fingerprint and needs `Reset`; a changed enable secret is a new pair.
- A full table replaces only a pair that has not been counted for a cooldown, the one counted longest ago. Set `MaxTrackedEntries`
  to at least the number of devices that can fail with a bad credential in one sweep.
- It counts `nettiller.lockout.locks`, `nettiller.lockout.refusals` and `nettiller.lockout.overflows` and logs 14005 `LockoutLocked` and
  14006 `LockoutUntracked`.

**What the guards record.** The `outcome` of `nettiller.circuit.overflows` and `nettiller.lockout.overflows` is `replaced` when an
idle entry made room for a new key (for the circuit breaker, an open circuit that nobody probed after its cooldown included) and
`untracked` when nothing could be replaced, so the new key is not tracked and fails open. The full-table message of each guard
(14001, 14004, 14006) is written once for each episode, not for each attempt. An episode ends when a new key is admitted again, so
a staggered flood can still write about one message for each slot that frees. A meter listener or a logger that throws never
changes a decision and never loses a state change: counting and logging are separate steps, so a fault of one does not take away
the other (only `OutOfMemoryException` is not caught).

The connection guard scenarios of `NetTiller.TestKit` run against all three guards
(section 13.2 of `docs/dev/nettiller/testing.md`).
