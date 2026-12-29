# NetTiller — Sessions and governance: approval, actor and write gate

### 4.9 Approval hooks and command policies

Two seams in `GoldBull.NetTiller.Core.Governance` decide whether a call may go on, beside the operation filter
([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters)) and the audit sink ([section 10.7](10c-health-and-audit.md#107-audit-events)); a third, the session write gate,
judges the text a session writes ([section 4.11](#411-the-session-write-gate)). All are off until one is
registered, shared by every credential domain, kept once by type (the callback form of `AddCommandPolicy` is the exception: it adds one policy per call, see **Several policies** below), and **fail closed**: whatever goes wrong while deciding is a
denial. A denial by a hook, a policy or a gate is always a `DeviceUnsupportedException` whose message is fixed text with
a **reason code** and nothing else: never the host, a command, a line or a pattern. Its failure kind is `Unsupported`,
so the workflow and Durable Task layers need no new classification. A denial is audited as `Denied`, with the reason
code
([section 10.7](10c-health-and-audit.md#107-audit-events)). The exception is the refusal for an actor that could not be
determined (`actor.failed`, [section 4.10](#410-the-actor-of-a-call)). It is raised while the context of the call is
made, before any audit path exists, and writes no event, like a refusal by the pre-flight.
A connection guard also fails closed, but it refuses a connect with other exception types
([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). The optional packages that implement these seams are listed in
[section 4.15](04h-governance-packages.md#415-optional-governance-packages).

| | Approval hook (`IApprovalHook`) | Command policy (`ICommandPolicy`) |
|---|---|---|
| Decides on | The context of the operation: `Kind`, `Host`, `DeviceType`, `CredentialDomain`, `Actor`, and for a typed operation of a management protocol `OperationName`, `Access` and `Protocol`, and the rest of `DeviceOperationContext` (no command text) | The commands or configuration lines of the request, with a `PolicyContext`: the `Kind`, the device, the credential domain, the transport and the actor |
| Answers with | `ApprovalDecision`: allow, deny, or allow and confirm the reason codes under which a policy asked for approval | `CommandPolicyDecision`: allow, deny, or require approval |
| Asked | In the pipeline, in a filter that runs first among the filters, for **every** kind of operation | Before the pipeline, next to the pre-flight, for the members that send a command of the caller |
| A denial is | An audited operation (`Denied`, with the reason code) with a failed span | A refusal before the operation exists: no span, no filter and no hook, and one `Denied` audit event when a sink is registered; the refused call is a faulted task |
| Registered with | `AddApprovalHook<T>()`, `AddApprovalHook(hook)` | `AddCommandPolicy(Action<CommandPolicyOptions>)`, `AddCommandPolicy<T>()`, `AddCommandPolicy(policy)` |
| Bound | `NetTillerOptions.ApprovalTimeout` for each hook | None: a policy is synchronous and must not block |

```csharp
internal sealed class ChangeWindowHook(TimeProvider time) : IApprovalHook
{
    public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
    {
        // Execute carries the batch and configuration steps of the product, so a change window that leaves it out leaves the workflow push open.
        bool write = context.Kind is DeviceOperationKind.SendConfig or DeviceOperationKind.TransferFile or DeviceOperationKind.Execute
            // A configuration read with a command of the caller states Write, and an operation of a management protocol states its access.
            || context.Access is DeviceOperationAccess.Write or DeviceOperationAccess.Control
            // An operation of a management protocol that states none counts as a write.
            || (context.Kind is DeviceOperationKind.Management && context.Access is DeviceOperationAccess.Unspecified);
        bool open = time.GetUtcNow().Hour is >= 2 and < 4;
        return ValueTask.FromResult(write && !open ? ApprovalDecision.Deny("change-window.closed") : ApprovalDecision.Allow());
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance
        .AddApprovalHook<ChangeWindowHook>()
        .AddCommandPolicy(policy =>
        {
            policy.AllowPatterns.Add("^(show|ping|traceroute) ");   // only read commands ...
            policy.DenyPatterns.Add("running-config.*password");     // ... and never this one (deny wins)
        }));
```

**Approval hook.**

- **Contract.** `ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)`.
  The hook is a singleton, called concurrently, and decides on what the context holds. It sees every `DeviceOperationKind`,
  reads and probes included; `context.CredentialDomain` says which domain the call belongs to. A hook that wants to
  gate only writes tests `context.Kind` and `context.Access`. A typed operation of a management protocol sets `OperationName`
  (a bounded name, never free text), `Access` (`Read`, `Write`, `Control`, `Subscribe`, or `Unspecified`, the default) and
  `Protocol`. The operations of the command line leave them unset, except `GetConfigAsync` with a command that the caller
  chose (`ConfigRetrievalOptions.Command`), whose `Access` is `Write`.
- **Kinds that grow.** The sets of operation kinds, write kinds, failure kinds, access values, `error.type` values,
  `network.transport` values and transcript kinds grow in minor releases, and a number is never reused. A consumer that decides
  on one of them must have a default arm: a kind it does not know is a write (for a policy or a hook) or unknown (for a
  dashboard), never absent. `DeviceOperationAccess.Unspecified` is a write for the same reason.
- **Position and order.** The pipeline is, outermost first: the telemetry filter, the audit filter (when an audit sink is
  registered), the approval filter (when a hook is registered), then the filters you registered in registration order. So a
  denied operation never reaches a slower filter of yours, and a denial is an audited operation with a failed span: the
  audit sink writes `Denied` with the reason code of the hook, no failure kind and no text of the reason. The hook runs before the device slot
  is requested and before any connection, so a denial opens nothing and holds nothing. The credentials are resolved before the pipeline, as for every operation.
  An upload that a session write gate has to admit is asked about by the approval filter before the first hook, so an approver
  is never asked about an upload that the gate refuses ([section 4.11](#411-the-session-write-gate)).
- **Several hooks.** Every hook is asked in registration order; the first denial wins and the hooks after it are not asked.
  A hook added through a keyed builder serves every domain, and a verb that is called from the builder of each domain and creates
  its hook anew each time registers it once.
- **Approving what a policy asked for.** A command policy can ask for approval instead of denying (**Asking for approval** below).
  The hook reads the reason codes in `context.ApprovalReasonCodes` (distinct, in the order the policies asked; empty when none did)
  and confirms those it approves with `ApprovalDecision.Approve(codes)`, which allows and fills `ApprovedReasonCodes`. The call
  goes on only when every hook allows it **and** every hook confirms every code asked: a code that one hook does not confirm is
  not approved, and a confirmed code that nobody asked for grants nothing. `ApprovalDecision.Allow()` confirms nothing, so a hook
  that allows everything cannot approve such a request, which is refused as an audited operation with
  `policy.approval-unconfirmed` (*The request needs an approval that no approval hook confirmed (reason code:
  policy.approval-unconfirmed). Nothing was sent to the device.*). A hook that adapts an external approval system must confirm
  exactly the codes that system approved and only codes it knows: echoing every code it is shown approves what nobody reviewed.
- **Fail closed.** A hook that throws (at once, or in its task), answers `null`, cancels itself, or has not answered within
  `ApprovalTimeout` denies: `approval.failed` and `approval.timeout`. The timeout is measured on the injected `TimeProvider`
  with a linked cancellation token, never on the wall clock, and each hook has the whole time (the worst case for *n* hooks is
  *n* times the timeout, so a caller's own timeout must allow for it). The token a hook receives is cancelled at the timeout and
  when the caller cancels, but a hook that ignores it is given up on all the same once it has returned its task, and what it
  returns or throws later is read and dropped. The timeout cannot interrupt a hook that blocks its calling thread before it
  returns the task (a blocking call, sync-over-async): nothing is forwarded to the device meanwhile, but the caller waits as long
  as the hook blocks, so a hook must return at once and do its I/O asynchronously. What the hook threw is never in the message,
  never chained and never logged (it may quote a host or a ticket).
- **Cancellation of the caller is not a denial.** If the caller cancels while a hook is deciding, the call ends with the
  `OperationCanceledException` it always did. A token that is already cancelled ends the call before the hook is asked.
  Only a fatal `OutOfMemoryException` is not caught.
- **Limits.** `ExecuteAsync` is one operation: the hook is asked once for the whole call, not for what the delegate does. What
  a caller does on an open session (`OpenAsync`) is not asked at all; the hook sees the open ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).
  The batch and configuration steps of the product are such a call: they reach the hook as the kind `Execute` with a
  `CommandCount` of 0 (**The product's own steps and activities**, below). A rule that has to reach what those calls write belongs
  in a session write gate ([section 4.11](#411-the-session-write-gate)).

**Command policy.**

- **Contract.** `CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)`: synchronous, no
  device. The commands are single lines of printable text; the list is empty for a batch or a configuration send
  with no line (and no chosen configuration mode command), and the policy is asked then too, because it may refuse a kind as a whole.
  There is no adapter for another signature: a policy of your own takes the context.
- **What a policy sees.** The `PolicyContext` is an immutable record, built once for each call, after the
  target is resolved and the request has passed the pre-flight and before the credentials are looked up, so it holds no credential and no command
  text. It carries `Kind` (the client member), `Host` and `Port` (the ones the connection will use), `DeviceType` (the registry key
  of the platform, for example `cisco_ios`), `Identity` and `DeviceKey` of the device, `CredentialDomain`, `TransportName`,
  `CommandCount`, `Actor` and `ApprovedReasonCodes` (empty when a policy is asked, because the approval comes later; the write gate of the same call sees the approved codes). That is what a rule needs to treat a platform, a site, a credential domain or a caller differently; the
  reference policy judges the text alone and ignores it. The actor is asserted by the caller and not verified ([section 4.10](#410-the-actor-of-a-call)),
  so a rule on a role is as strong as the code that names the actor. Create a context with an object initializer, never
  positionally: members are added over time, and `with` derives a variation in a test. `ToString` prints the kind and the device type only.
- **Where it is asked.** In `NetTillerClient`, **right next to the pre-flight** and before the credentials, the filters, the
  hooks, the lease and the connection, for: `SendCommandAsync` (`SendCommand`, one command), `SendCommandsAsync`
  (`SendCommands`), `SendConfigAsync` (`SendConfig`, the lines, preceded by the `ConfigOptions.ConfigModeCommand` the caller
  chose when `EnterConfigMode` is on, because that command is the first text typed to the device) and `GetConfigAsync` when the
  caller chose the command (`ConfigRetrievalOptions.Command`, kind `GetConfig`; the built-in command of a platform is not the
  caller's and is not shown, and neither is the command that enters configuration mode when the caller chose none).
  So a denied command opens no connection, takes no lease, reaches no filter or hook, and is in no log line: the
  context of an operation deliberately holds no command text, and the policy is the one place before the session that sees it (the
  session write gate sees the exact text inside the session, [section 4.11](#411-the-session-write-gate)). The refusal
  is audited all the same. When a sink is registered, the client writes one `Denied` event for the refused request (the
  reason code, the device, the actor and no command text) before the refusal reaches the caller. The refused call is
  therefore a faulted task and not a synchronous throw, and a sink that fails never changes the refusal. A malformed
  request (a line break inside a command, a null command) is refused by the pre-flight first: the policy never sees it
  and no event is written.
- **Reference policy** (`AddCommandPolicy(Action<CommandPolicyOptions>)`):
  - **Semantics.** Each command is judged alone, and one command that fails denies the whole request before anything is
    sent. A command matching any `DenyPatterns` entry is denied (`policy.denied`). Otherwise an empty `AllowPatterns` allows
    everything (*deny-list mode*), while a non-empty one allows only a command that matches one of its entries
    (*allow-list mode*; any other is denied with `policy.not-allowed`). **Deny wins over allow.**
  - **Matching.** A pattern is *searched* for anywhere in the command, so anchor it with `^` and `$` to match the whole
    command (`^show ` allows commands that start with `show `; the unanchored `show` also matches `configure terminal ; show`).
    Spaces and tabs around the command are trimmed first, so a leading blank cannot slip past an anchored pattern. Matching
    ignores case and uses the invariant culture unless `IgnoreCase` is `false`.
  - **Linear time.** Patterns run on the linear-time engine (`RegexOptions.NonBacktracking`), so a crafted command cannot make
    one run long. A pattern the engine cannot run (a lookaround, a back reference, an atomic group, a conditional) is refused;
    there is no fallback to the backtracking engine.
  - **Checked when added.** The callback runs at once and the patterns are compiled in the `AddCommandPolicy` call. A pattern
    that is null, empty or white space, has more than 1024 characters (the bound of the configuration rules, [section 5](05-configuration-utilities.md#5-configuration-utilities)),
    is not a regular expression, or is not runnable on the linear-time engine is refused with an `ArgumentException` whose
    message is fixed text that never repeats the pattern (a pattern can name a host or a secret) and has no inner exception;
    nothing is registered. A later change to the lists changes nothing.
- **Your own policy.** `AddCommandPolicy<T>()` or `AddCommandPolicy(policy)`; one of each type is kept. It sees the
  configuration lines exactly as the caller wrote them, and these can hold secrets: it must not log them.
- **Several policies.** They are asked in registration order, **all must allow**, and the first denial wins. Each call of the
  callback form adds one more policy (two calls with different patterns are the intersection of the two).
- **Asking for approval.** `CommandPolicyDecision.RequireApproval(reasonCode)` (default code `policy.approval-required`) is
  neither an allowance nor a refusal by itself. It sets `RequiresApproval`, and a decision with that flag is never `Allowed`,
  whatever order the two members were set in, so a reader that does not know the flag refuses it. It does not stop the chain:
  the later policies are still asked and a denial still wins. When none denies, the client notes the distinct codes on
  `DeviceOperationContext.ApprovalReasonCodes`, and the approval hooks must confirm them (above). With no approval hook
  registered the request is refused next to the pre-flight with `policy.approval-unavailable` (*The request needs an approval
  and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.*). Once the
  hooks have confirmed, the codes are on `PolicyContext.ApprovedReasonCodes` for the write gates of the same call. A session
  that is reused shows the next call neither the requested nor the approved codes of the earlier one.
- **The list is copied.** `SendCommandsAsync` and `SendConfigAsync` copy the caller's list when the call starts, and the
  checks, the policies and the send all use the copy, so a caller that changes its list while a hook holds the approval changes
  nothing that is sent.
- **Fail closed.** A policy that throws, or answers `null`, denies with `policy.failed`; what it threw is neither in the
  message nor chained, because it may quote the command. Only a fatal `OutOfMemoryException` is not caught.
- **The limit.** A policy is asked only about the four client members named above. These do not pass it: a
  caller-defined operation (`ExecuteAsync`), the commands a caller sends on an open session (`OpenAsync`), the lines the
  engine adds itself (the commit, the save, the exit of a mode, the built-in command that enters configuration mode) and
  a file transfer. The exact text of those paths is judged by a session write gate, which sits in the session
  ([section 4.11](#411-the-session-write-gate)). `NetTiller.Core` ships the contracts and the reference policy; the policy engine and
  the dangerous command lists of the optional packages each register a policy **and** a write gate over the same rules, so the
  rules also reach `ExecuteAsync`, a leased session and the steps and activities of the product (the engine's also an upload
  request; [section 4.15](04h-governance-packages.md#415-optional-governance-packages)). A policy judges text, so it is not an authorization system (a device
  accepts abbreviations and aliases a pattern may not expect): keep the authorization of the device (AAA, command sets) in force.
- **The product's own steps and activities.** The workflow steps and the Durable Task activities `Command/SendBatch` and
  `Config/Send` run everything they send (the batch, or the guard, the lines and the rollback) inside `ExecuteAsync`, and so
  do the workflows and orchestrations built on them: `Device/RunCommands`, `Fleet/RunCommands`, `Config/Push`, `Fleet/Push`
  and `Port/Down`. For these calls **the command policy is never asked**, and an approval hook and an audit sink see the kind
  `Execute` with a `CommandCount` of 0, not `SendCommands` or `SendConfig`. The steps that use the typed members of the client
  are governed as described above: `Command/Send` (`SendCommand`), `Config/Save` and `Config/Commit` (`SendConfig` with no
  line), `Config/Get`, the file steps, `Connection/Test` and `Device/Detect`. So with `DenyPatterns` holding `^reload`,
  `Command/Send` of `reload` is refused with `policy.denied` and `Command/SendBatch` of `reload` is not, and a hook that gates
  only `SendConfig` and `TransferFile` lets the workflow push through. A change window or a read-only mode that must cover
  the product's own steps gates `Execute` too (as `ChangeWindowHook` does, which then gates the read-only batches as well) and
  accepts that it cannot tell a read from a write there. A rule that has to judge what the steps type belongs in a session write
  gate: every session the client opens carries the gates of the container, so the batch, the guard, the lines and the rollback of
  these steps pass the gate at the session entries they use, with the kind, the text and the context of the call, and no change
  to the steps is needed ([section 4.11](#411-the-session-write-gate)).

**Reason codes.** A code is 1 to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single
`.`, `-` or `_` between two runs of them (`change-window.closed`, `ticket_missing`); a code outside that grammar is refused
with an `ArgumentException` when the decision is created, so a hook or a policy cannot put free text into a refusal by
accident. The refusal reads *The operation was refused by the approval hook (reason code: `code`). Nothing was sent to the
device.* for a hook, *The request was refused by the command policy (reason code: `code`). Nothing was sent to the device.*
for a policy, and *The write was refused by the session write gate (reason code: `code`). None of its text was written to the device.*
for a gate ([section 4.11](#411-the-session-write-gate) gives the other texts of a gate, for a write refused after earlier ones).

| Code | From | Meaning |
|---|---|---|
| `approval.allowed`, `approval.denied` | `ApprovalDecision.Allow()`, `Deny()` | The defaults of the two helpers; a hook usually names its own code |
| `approval.timeout` | The client | The hook did not answer within `ApprovalTimeout` |
| `approval.failed` | The client | The hook threw, answered `null`, or cancelled itself |
| `policy.allowed`, `policy.denied` | `CommandPolicyDecision.Allow()`, `Deny()`; the reference policy | A command matched a deny pattern (`policy.denied`) |
| `policy.not-allowed` | The reference policy | Allow-list mode, and the command matched no allow pattern |
| `policy.failed` | The client | The policy threw or answered `null` |
| `policy.approval-required` | `CommandPolicyDecision.RequireApproval()`; a require-approval rule of the policy engine that names no code | A request for approval, not a refusal |
| `policy.approval-unavailable` | The client | A policy asked for approval and no approval hook is registered |
| `policy.approval-unconfirmed` | The client | A hook allowed the call but not every code asked was confirmed by every hook |
| `governance.timeout` | The client | A session write gate or a connection guard did not answer within `GovernanceCallTimeout` ([section 4.11](#411-the-session-write-gate)) |
| `gate.failed` | The client | A session write gate threw or answered `null` ([section 4.11](#411-the-session-write-gate)) |
| `actor.failed` | The client | The `IActorProvider` threw; the refusal reads *The actor of the request could not be determined (reason code: actor.failed). Nothing was sent to the device.* It is raised before the pipeline and writes no audit event ([section 4.10](#410-the-actor-of-a-call)) |
| `guard.failed` | The client | A connection guard threw or answered `null`; this one is a refusal of a connect and not a denial ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)) |

The optional packages add codes of their own, with the same grammar:

| Code | Package | Meaning |
|---|---|---|
| The code of the rule, or `policy.denied` / `policy.approval-required` | Policy engine ([4.16](04h-governance-packages.md#416-the-policy-engine)) | A rule denied, or asked for approval |
| `policy.approval-mixed` | Policy engine | The commands of one request need approval under different codes |
| `policy.approval-not-granted` | Policy engine (write gate) | A write needs approval under a code that was not approved for the call |
| `policy.timeout` | Policy engine | A rule pattern did not finish within `MatchTimeout` |
| `deny-list.dangerous-command` | Dangerous command lists ([4.17](04h-governance-packages.md#417-dangerous-command-lists)) | A command is on the list of the platform |
| `ratelimit.exhausted`, `ratelimit.saturated`, `ratelimit.failed` | Token bucket ([4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)) | A refusal of a connect or of a guarded operation |
| `circuit-breaker.open` | Circuit breaker | A refusal of a connect or of a guarded operation |
| `lockout.active` | Lockout guard | A refusal of a connect or of a guarded operation (`ConnectionRefusal.LockedOut`) |

The codes of the guards are refusals of a connect and not denials: they come as a `DeviceBusyException` or a
`DeviceAuthenticationException` ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)).

**What is logged.** A denial logs nothing: it is the exception, the `Denied` audit event and, for a hook, the failed span, and none of
them carries a command, a pattern, a host value or the text of a hook. The exception is a gate or guard call that exceeds
`GovernanceCallTimeout`, which logs the Warning 11020 ([section 10.3](10a-instruments-and-logging.md#103-logging)).

#### Typed operations

The [device operation runner](04e-sessions-leases-and-filters.md#endpoint-leases) governs a typed operation of a
management protocol with the same seams as a command-line call. The context has the kind `Management`, the
`OperationName`, the `Access`, the `Protocol` and `IsDryRun`, and `CommandCount` is the `ItemCount` of the spec.
For RESTCONF,
[section 19.6](19-restconf.md#196-what-policy-approval-the-write-gate-and-the-audit-see) lists the name, the access and the intent text of each operation; for NETCONF,
[section 22.8](22b-netconf-governance-and-operations.md#228-what-policy-approval-the-write-gate-and-the-audit-see) does.

| Feature | What it does with a typed operation |
|---|---|
| Command policy | Judges the texts of the `Writes`, or the `Summary` of an operation that writes nothing, with `Access`, `OperationName` and `Protocol` in the `PolicyContext`, which [policy engine rules](04h-governance-packages.md#416-the-policy-engine) can match. It refuses before the pipeline and before a connection |
| Approval hook | Asked for every run. A policy that asks for approval needs a hook, as on the command line |
| Operation filters | Run once per `RunAsync` |
| Session write gate | Asked once, after the filters and before a connection is opened, with every intent of the spec in one `WriteGateRequest`. An operation without `Writes` does not reach it. The [deny lists](04h-governance-packages.md#417-dangerous-command-lists) refuse a dangerous operation name here |
| Dry run (`DeviceOperationSpec.DryRun`) | Plan only ([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)) |
| Audit | The events carry `Protocol`, `OperationName` and `Access` |
| Connection guards | Asked at each connect, and before each operation of a `GuardEveryOperation` protocol ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)) |

The command-line gate is asked as a session writes, so it can refuse a later line after earlier ones reached the device.
A typed operation is judged up front, with all its intents, so a refusal means that nothing was sent.

**Access.** A spec declares `Read`, `Write`, `Control` or `Subscribe`. `Write` and `Control` need at least one
`DeviceWriteIntent`. `Read` and `Subscribe` take none and need a `Summary`. A command-line call has the access
`Unspecified`, which anything that decides on access must treat as a write. A configuration read with a command of the
caller has `Write`. This hook allows reading only, so it also
denies every command-line call:

```csharp
public sealed class ReadOnlyHook : IApprovalHook
{
    public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) =>
        ValueTask.FromResult(context.Access is DeviceOperationAccess.Read or DeviceOperationAccess.Subscribe
            ? ApprovalDecision.Allow()
            : ApprovalDecision.Deny());
}
```

**Intent texts.** A policy matches the text of an intent. `DeviceIntentText.Create` builds it in one form,
`protocol verb [target] key=value ...`, and encodes spaces and quotes in values, so that a protocol package gives
policies a stable text to match.

### 4.10 The actor of a call

Governance needs to know who is asking: a policy that treats an operator and a viewer differently, an audit event that says who
made the call. The **actor** is the identity and the roles that a caller asserts for a call. It is **asserted, not verified**:
NetTiller takes it from the caller, from an ambient scope or from the host, and does not check it, so a rule on a role is as
strong as the code that names the actor, and authorization stays with the host and the device.

`OperationActor` (namespace `GoldBull.NetTiller.Core.Governance`) is an immutable record built with `new OperationActor(id, roles)`:

| Member | Meaning |
|---|---|
| `Id` | The identity of the caller, for example a user name or the name of a service account. 1 to 128 UTF-16 code units (a character outside the basic plane counts as two) |
| `Roles` | The roles the caller asserts, in the order given; each 1 to 64 code units, at most 16, copied when the actor is created. Empty when none |

The text of an actor ends up in places that must stay free of free text (the audit event), so it is bounded and checked **when the
actor is created**: no control character, no format character (a zero-width or bidirectional control, which can make two
identities look alike or reorder a log line), no private-use character, no line or paragraph separator, no surrogate without its
partner, and no white space at either end of the identity or of a role. Letters of any script and characters outside the basic
plane are accepted, but a text that needs a zero-width joiner or non-joiner (some Persian and Indic words, emoji sequences) is
refused with the other format characters. A value outside these rules is refused with an `ArgumentException` whose message is
fixed text that never repeats the value (a `null` identity is an `ArgumentNullException`). Two actors are equal when their
identities are equal and their roles are equal in the same order, by ordinal comparison, so the case matters; that is what keeps
the equality of a `DeviceTarget` that carries an actor meaningful. `ToString` prints the identity only.

**Where the actor comes from.** The client resolves it **once for each call**, after the target is resolved and the request has passed the pre-flight, before
the credentials are looked up and before the policies are asked (a request that the pre-flight refuses never asks the provider). The first source that has an actor wins and the later ones are
not asked:

1. `DeviceTarget.Actor`, an init-only member of the target (in-process data like `Credentials`, never serialized by the workflow layer).
2. The ambient `ActorScope`: `ActorScope.Begin(actor)` makes the actor the current one for the code that runs inside the scope,
   including the code it awaits and the tasks it starts; `ActorScope.Current` reads it. Scopes nest, the innermost one is current,
   and disposing it makes the nearest scope that is still open current again. The scope lives in an `AsyncLocal`, so start it in
   the method that makes the call, or in one of its callers, and dispose it there with a `using`: a value set inside an `async`
   method that has already returned to its caller is not visible to that caller. A task that is not awaited keeps the actor it
   started with, and a call that begins after the scope ended sees none. The scope does not cross a process or a worker boundary.
3. The `IActorProvider` of the container (`UseActorProvider<T>()` or `UseActorProvider(provider)` on the builder, one for the
   container, shared by every credential domain): `OperationActor? GetActor()`. It is asked only when the target and the scope
   name nobody.

With none of them the actor is `null`: the caller is anonymous (a policy may still refuse anonymous callers).

```csharp
// A host that knows the caller: the provider reads the identity and the roles of the current request.
internal sealed class RequestActorProvider(IHttpContextAccessor accessor) : IActorProvider
{
    public OperationActor? GetActor() =>
        accessor.HttpContext?.User is { Identity.Name: { Length: > 0 } name } user
            ? new OperationActor(name, user.FindAll("role").Select(static claim => claim.Value))   // the roles are the claims of the caller
            : null;
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").UseActorProvider<RequestActorProvider>();

// Code that holds the identity itself names it for the calls it makes.
using (ActorScope.Begin(new OperationActor("ops-bot", ["operator"])))
{
    await client.SendCommandAsync(target, "show version", cancellationToken: ct);
}

// Or on one target.
DeviceTarget target = new("core-sw1.example.net") { Actor = new OperationActor("alice", ["viewer"]) };
```

**The provider.** It is a singleton that is called from any thread and on the path of every operation, so it must be safe for
concurrent calls, synchronous, and must not block. Returning `null` means the caller is anonymous. A provider that **throws**
fails the call, before anything is opened: the client refuses the request with a `DeviceUnsupportedException` whose message is
fixed text with the reason code `actor.failed` (*The actor of the request could not be determined (reason code: actor.failed).
Nothing was sent to the device.*), and what the provider threw is neither chained nor logged, because it may quote a name or a
token. The refusal is raised while the context of the call is made, before the policies and the pipeline, so it writes no audit event. Every member of the client asks, not only those that send a command of the caller, as soon as the request has passed the pre-flight (a malformed request is refused first and never asks the provider): a command, a batch (an empty one too),
a configuration send or read, a caller-defined operation, the detection of the device type, the opening of a session, a file
transfer and the health probe `TestConnectionAsync`. A provider that cannot answer outside a request, because it reads the
identity of the current request, therefore refuses an empty batch like any other call, and makes a health probe throw a
`DeviceUnsupportedException` instead of returning a failed probe result.

**Where the actor travels.** The one resolved actor is in three places. It is on the `DeviceOperationContext` of the
call (`Actor`), so the approval hooks and the filters see it. It is on the `PolicyContext` that the command policies
receive and that the session write gate and the connection guard are given as the operation of the call. It is in the
audit event as `Actor`, the identity only (the roles are not recorded, [section
10.7](10c-health-and-audit.md#107-audit-events)). Every policy, hook and filter of one call sees the same actor.

**The product's own steps and activities** carry no caller identity on their requests, and neither the workflow engine nor the
Durable Task Framework hands one to the worker that runs them, so they are attributed only through the provider: one that returns
a constant identity of the worker, or one that looks the caller up where the step runs. `ActorScope` and `DeviceTarget.Actor` do
not reach a step that runs later on another worker.

### 4.11 The session write gate

A command policy ([section 4.9](#49-approval-hooks-and-command-policies)) judges the text of a client call before the call starts.
It cannot judge what a caller types on a session it holds (`ExecuteAsync`, `OpenAsync`), and the batch and configuration steps
and activities of the product run inside `ExecuteAsync`, so no policy is asked for them. An `ISessionWriteGate` closes that
gap at the one place that knows the exact text: **the session**. It is asked before the session writes text of its caller, so a
read-only mode, a deny list of dangerous commands or a change window can also cover a leased session and the steps of the product,
with no change to either.

**Whose text it is.** Every write of a session has an *origin*, decided where the text enters the session, by the member that
the caller invoked, and carried with the write down to the one place that writes to the transport. The origin is internal to
the engine (there is no public type for it); what a host sees is its effect, and the rule is simple: **a gate is asked about
the text of the caller, and about nothing the engine writes by itself.** A scan of the sources of `NetTiller.Core`
(`SessionWriteSourceScanTests`) keeps every write on that one path: only the session context writes to the transport that a
session holds, and only the members that receive text from a caller name the origin of a caller.

| Origin | Text |
|---|---|
| The caller | A command (`SendCommandAsync`, or the command a caller names for a configuration read), a configuration line, the configuration-mode command the caller chose, raw text passed to `WriteAsync`, and the two device-changing steps the engine takes for the caller: a commit and the save of a send. The client also asks about the request of an upload (below) |
| The engine | The login and the enable secret, the Enter that opens the session or finds the prompt, the lines of a driver hook, the built-in command that enters configuration mode and the lines that leave a mode, the answers to a pager or a question, the probes of detection, the logout, the commands of a file transfer, and the default command of a configuration retrieval |

A driver hook writes through the driver surface, which is always engine text. A text that a caller chose and that a hook places on
a line (the configuration-mode command, the comment of a commit) is therefore judged where the caller hands it to the session,
as a write of its own, before the engine writes it.

**What is asked.** The gate is asked at every entry of `DeviceSession` that hands text of the caller to the device, **before**
anything is written for the entry and before the clock of the operation starts (the time a gate takes is not part of the
duration of a command):

| Entry | `WriteKind` (value) | Text |
|---|---|---|
| `SendCommandAsync`; a configuration read with a command of the caller | `Command` (0) | The command, without white space at its end while `CommandOptions.AppendEnter` is on (the default), verbatim when it is off |
| The lines of `SendConfigAsync` | `ConfigLine` (1) | The line, without white space at its end |
| The configuration-mode command the caller chose (`ConfigOptions.ConfigModeCommand`, or the argument of `EnterConfigModeAsync`) | `ConfigModeCommand` (2) | The command, without white space at its end |
| `CommitAsync`; the commit of a send with `CommitAfter` | `Commit` (3) | The comment of the commit, or empty |
| `WriteAsync` | `Raw` (4) | The text exactly as it will reach the device |
| The save of a send with `SaveAfter` | `Save` (5) | Empty |
| An upload: `TransferFileAsync` with the direction `Put` (asked by the client, not by a session) | `FileTransfer` (6) | `Put <remote path>` |
| A typed write of a management protocol that has no command text of its own | `Operation` (7) | No command line: the text does not hold one |

The text is what the session writes, without the line terminator that the engine appends (it depends on the platform and the
transport, and the engine does not show it), so a gate that judges the text judges what reaches the device; a gate cannot match on wire
bytes. The numeric values are fixed. `WriteKind` is separate from `DeviceOperationKind` on purpose: the batch and
configuration steps run as one caller-defined operation (`Execute`) that counts no command, so the kind of the operation cannot
tell a command from a configuration line, and a gate that lets only reads through needs to.

**Uploads.** An upload changes the device, so the client asks the gate about it once for the call, with one write of the kind
`FileTransfer` and the text `Put <remote path>`; a download is never asked about. The path is the file system and the path joined
when the plan of the request names a file system (the request or its path gives one); otherwise it is the `RemotePath` as the
caller wrote it. The gate is asked before the device slot is taken. With an approval hook registered, the approval
filter asks it before the first hook, so an approver is never asked about an upload that the gate refuses (the plugin
filters run after the approval filter). Without a hook, it is asked when the operation starts, after the plugin filters.
A refusal is asked again on every attempt,
so a filter that retries the call cannot slip past it, and it is recorded once, as a `Denied` audit event. An allowance covers the
whole transfer: the commands that carry it out (existence, hash and free-space checks, staging, the final move, the deletes) are
engine text. The hooks have not answered when the gate is asked, so `PolicyContext.ApprovedReasonCodes` is empty for an upload.

**What is not asked (ungated).** The text the engine writes by itself: the login, the enable secret, the pager keys, the Enter,
the built-in command that enters configuration mode, the lines that leave a mode, the probes of detection, the logout, the
secrets, **the default command of a configuration retrieval** (a gate that denies everything must not break `GetConfigAsync`),
**the commands that carry out a file transfer** (the upload request itself is asked, above) and a download. The limits below are
by design, and a host that needs them closed closes them itself:

- *The text of an upload.* It is not canonicalised (`..`, `//`, `/./` and the case of letters stay as written), and it does not
  always name the file the device writes. A relative Linux path that names no file system stays `Put <path>` while the device writes
  it under the default directory `/var/tmp`, so a rule on `Put /var/tmp/` does not match it, and a Cisco file system that is
  detected on the device is unknown before the connection, so one file can reach the gate under two texts. A prefix rule has to
  allow for the forms a caller can use.
- *The file channel.* The bytes of a transfer go over a channel of their own (SCP, for example) that is not a session, so only the
  upload request passes the gate.
- *Raw capability channels.* The transport handed to a capability provider (`DeviceCapabilityContext.DeviceTransport`) is
  host-trusted code that opens channels on the connection behind it (an SSH exec channel, a file channel), and what such a
  channel carries is not written by the session, so it has no origin and no gate.
- *The details of a commit.* The text of a `Commit` write is the comment. What else the commit does is given in
  `GatedWrite.Commit` (below) only as far as the code that commits fills it in.

A session that was built by hand (`DeviceSession.CreateAsync`) is governed only when its author sets
`DeviceConnectionOptions.WriteGate`; a session that the client opens always carries the gate of its container.

**A configuration send: the whole list first, then each line.** The gate is asked about **the whole list** before the first
line is written: the configuration-mode command of the caller, every line, the commit when the send commits (text: its comment)
and the save when it saves, in the order the session would write them, as one request. A line that is denied therefore leaves the
device untouched, and no line, not even the configuration-mode command, reaches it. A send with no line, no configuration-mode
command of the caller, no commit and no save writes only engine text, so there is nothing to judge and the gate is not asked
(a request holds at least one write). The gate is then asked about **each line again as it is written**, as the last guard
behind the pre-check, which matters for a gate that decides on state (a budget of writes, a change window that closes). A denial
at that point is reported after the session has left configuration mode and, where the send asked for it, discarded the
candidate; the lines before it stay written (`ConfigLinesSent`) unless that cleanup discarded them. The refused line was never
written, so it counts as no commit even when it reads like one. The exception says what is left on the device (below), and its
`DeviceStateImpact` is what a rejected line on the same platform would report (`None` for the first line, otherwise what the
driver says the device still holds of the lines before it). When that cleanup fails, the session no longer vouches for the shell.

**Fail closed.** A gate that **throws** or **answers `null`** denies the write with the reason code `gate.failed`; what it threw is
neither in the message nor chained, because it may quote the text. A fatal `OutOfMemoryException` is not caught. The **cancellation
of the caller is never a denial**: it reaches the caller as the `OperationCanceledException` it is, and a gate that cancels itself
while the caller has not is a gate that failed and denies. A denial reaches the caller as a `DeviceUnsupportedException` (failure
kind `Unsupported`) whose message is fixed text with the reason code and nothing else, and **the session stays usable** with its
shell state still known. There are four texts:

> The write was refused by the session write gate (reason code: `code`). None of its text was written to the device.

> A configuration line was refused by the session write gate (reason code: `code`). The lines before it had been written to the device, but the cleanup of the send left the device without any of them, so nothing of this send is applied.

> A configuration line was refused by the session write gate (reason code: `code`). The lines before it had already been written to the device, so the change may be partly applied: read the device configuration before retrying it or rolling it back.

> A command was refused by the session write gate (reason code: `code`). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.

| Text | When | `DeviceStateImpact` |
|---|---|---|
| First | Nothing of the refused write, and no earlier line of its send, reached the device | `None` |
| Second | A configuration line after earlier lines, and the cleanup left none of them on the device | `None` |
| Third | A configuration line after earlier lines that may remain | `Changed` or `Unknown` |
| Fourth | A command refused after commands of the caller, or anything that changes the device, ran on the session in the same operation | `Unknown` |

The note behind the fourth text is made by commands of the caller and by whatever changes the device (a configuration line,
a commit, a save, a raw write, a command of a file transfer that changes the device), so a command refused after any of them
reports `Unknown`. A refused configuration line, commit, save, raw write or configuration-mode command reports only what its
own send wrote, so what ran before it never makes it `Unknown`. The note belongs to the session instance and is cleared when an
operation of the client begins on it, so a pooled session starts clean.

**Several gates, and the wait.** Gates are asked in registration order, all must allow, and the first denial wins and stops the
chain; the container hands the sessions one composite when more than one is registered. The wait for a gate ends at the
cancellation of the caller even when the gate does not observe its token (the gate is abandoned and a failure it ends with later
is read and dropped). By default **the engine sets no time bound of its own**: a gate that hangs while the caller never cancels
holds the write, and with it the session and the device slot. A gate must be quick and must not block its calling thread. It
receives texts that can hold a secret and must not log them.

**A time bound for gates and guards.** `NetTillerOptions.GovernanceCallTimeout` bounds every `ISessionWriteGate.EvaluateAsync` and
`IConnectionGuard.EvaluateAsync` call that the clients of a credential domain make. It is off (`null`) by default; when set it is
at least one millisecond and at most `int.MaxValue` milliseconds. Each call, so each gate of a chain, has the whole time, measured
on the `TimeProvider` of the client with a timer armed immediately before the gate or guard is called. A call that has not answered
when it expires is abandoned (its late answer or failure is ignored) and refused, failing closed, with the reason code
`governance.timeout`:

- a write that a gate has not judged is not made, and the refusal is audited as `Denied` with that code;
- an attempt that a guard has not judged is not connected: it is a `DeviceBusyException` like any other refusal by a guard, and is
  audited as `Failed` with the failure kind `DeviceBusy` and no reason code ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)).

One Warning is logged for each expiry (11020 `GovernanceCallTimedOut`, [section 10.3](10a-instruments-and-logging.md#103-logging)), and the cancellation of the
caller wins over the expiry. The bound cannot interrupt a gate or guard that blocks its calling thread: it cannot be abandoned
while it blocks, and an answer it then returns as already completed is taken, so it must return at once and do its I/O
asynchronously. It does not bound `IConnectionGuard.ObserveAsync` (that has `SessionCloseTimeout`), and a session that was built
by hand and given a gate is not under it. Keep the value above what a healthy gate or guard needs, including one that asks a
remote policy service.

**What a gate is given.** `WriteGateRequest` is a sealed class with init-only members (not positional, so a member can be added
without breaking a gate); `GatedWrite` is a `readonly record struct` (a long list allocates one array and no object per line). Both
print nothing but their type or kind, because the text can carry a secret.

| Member | Meaning |
|---|---|
| `WriteGateRequest.Writes` | The pending writes, at least one, in the order the session writes them (`IReadOnlyList<GatedWrite>`): one for a command, a raw write, the configuration-mode command or a commit; the whole list for the pre-check of a send; one line for the last guard; one for an upload |
| `WriteGateRequest.DeviceType` | The registry key of the platform, for example `cisco_ios`. Always set |
| `WriteGateRequest.Operation` | The `PolicyContext` of the client call that the session is serving (device, credential domain, actor, approved reason codes), whatever its kind, `Execute` and the opening of a session included; `null` when no client call is running on the session, as for a hand-built one. A gate must not take a missing operation for a denial or for an approval on its own: whether an unattributed write is allowed is the rule of the host |
| `GatedWrite.Kind`, `GatedWrite.Text` | What the write is and the text, as the table above describes; `Text` is never `null` |
| `GatedWrite.Commit` | A `CommitDetail?` with what a commit does beyond its comment; `null` for every other kind of write and for a commit that has nothing to say |

`CommitDetail` is a record with `Label`, `Replace`, `Confirmed` (a trial commit; also true whenever `ConfirmDelay` is set),
`ConfirmDelay` and `PartialScope` (the parts of a partial commit; empty when there is none). Two details are equal when all five
are, and `ToString` prints the type name only. `CommitAsync` passes the `ConfirmDelay` of its `CommitRequest`; the commit options
of the drivers fill the rest (IOS XR: label, replace and confirm time; Junos: trial and its delay; PAN-OS: the partial scope).
The commit of a send with `CommitAfter` carries no detail.

**A refusal is audited.** The session notes the reason code of a refusal on the operation of the call, and the audit records the
call as `Denied` with that code once, whatever came of the call afterwards: a step of the product that catches the refusal of one
write and goes on still leaves a `Denied` event. A refusal after a lease from `OpenAsync` was handed out is not audited: the
event of the opening was written when `OpenAsync` returned the lease ([section 10.7](10c-health-and-audit.md#107-audit-events)).

```csharp
// A read-only mode for every session: only show commands pass, on a client call, on a leased session and inside the steps.
internal sealed class ReadOnlyGate : ISessionWriteGate
{
    public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
    {
        foreach (GatedWrite write in request.Writes)
        {
            bool read = write.Kind == WriteKind.Command && write.Text.StartsWith("show ", StringComparison.OrdinalIgnoreCase);
            if (!read)
            {
                return ValueTask.FromResult(CommandPolicyDecision.Deny("mode.read-only"));
            }
        }

        return ValueTask.FromResult(CommandPolicyDecision.Allow());
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance.AddSessionWriteGate<ReadOnlyGate>());
```

**Registering.** `AddSessionWriteGate<T>()` and `AddSessionWriteGate(gate)` on `IGovernanceBuilder`, and `RemoveSessionWriteGate<T>()` and
`RemoveSessionWriteGate(gate)`. It is **opt-in**: no gate is registered by default, a container without one asks nothing, and
`NetTiller.Core` ships the contract and no gate (the sample has one, `LoopbackWriteGate`). The policy engine and the dangerous
command lists of the optional packages register a gate of their own with their verbs ([section 4.15](04h-governance-packages.md#415-optional-governance-packages));
such a gate is an internal type, so a host does not hand it to `DeviceConnectionOptions.WriteGate` and cannot name it in
`RemoveSessionWriteGate<T>`. A gate is a singleton shared by every credential domain and by all callers, so it must be
safe for concurrent calls. It is kept once by type, whichever overload and whichever builder added it. The verb records
itself on the `governance` seam for the whole container under the owner of NetTiller.Core, with the key
`session-write-gate.<type name>`; a call from the builder of a credential domain is information that it applies to every
domain. Removing a gate that is not there is
information, not a problem.

**A gate judges text; it is not authorization.** A device accepts abbreviations and aliases that a rule may not expect, and raw
writes can be split below any text rule, so keep the authorization of the device (AAA, command sets) in force.
**A dry run goes through the gate** exactly as a real send does
([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)). The session write gate scenarios of `NetTiller.TestKit` check the contract above for any
implementation, and the scenarios of `NetTiller.Testing` do the same for an audit sink, an approval hook and a command policy
(section 13.2 of `docs/dev/nettiller/testing.md`).
