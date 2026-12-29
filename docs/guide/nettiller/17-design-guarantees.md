# NetTiller — Design guarantees

## 17. Design rules

The rules below are the invariants that `NetTiller.Core` and the protocol packages are built on. Each rule has a name, a
short statement, and the place where it is enforced: a test class, a scan in `test/architecture`, an analyzer or the
code path itself; a rule that no test pins says so. Test classes are named without their namespace. The scenario sets
that several implementations share ship in `NetTiller.Testing`, and three of them stay in `NetTiller.TestKit`
(contract suites, `docs/dev/nettiller/testing.md`). Two classes named `ChaosScenarioTests` provoke the races behind these rules: the
one of `NetTiller.Testing.Tests` drives engine rules of 17.1 on the manual clock
([section 13.14](13-testing-your-app.md#1314-using-the-testing-package-in-your-own-tests)), and the one of `NetTiller.Protocol.Ssh.Tests`, next
to `SshFaultTests`, drives carrier rules of 17.2 over a real SSH connection to an in-process server. Where a topic has a
section of its own, the rule is stated in a sentence or two and the section is linked. The rules of the workflow layer
are in [section 11](11a-registration-and-step-catalogue.md#11-workflow-steps) and [section 12](12a-catalogue-replay-and-push-flow.md#12-workflows), those of the Durable Task layer in
[NetTiller on DTFx](durable-task/activities.md), with the replay rules of the engine in [the DTFx guide](../dtfx/index.md).

### 17.1 Engine invariants

Contributor material, moved to `docs/dev/nettiller/design-rules.md`.

### 17.2 SSH carrier rules

Contributor material, moved to `docs/dev/nettiller/design-rules.md`.

### 17.3 Engineering rules

Contributor material, moved to `docs/dev/nettiller/design-rules.md`.

### 17.4 Behaviour invariants

These are behaviours of the engine and its drivers that a caller can rely on. Those that belong to a platform alone
(the prompts, pagers and questions of a family) are data of the platform descriptor and are described in
[section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks); the behaviours that follow from the rules in 17.1 and 17.2 (settle
windows, prompt assembly, client-first teardown, keep-alive, identity, pre-flight) are not repeated.

#### A truncated read proves nothing

A read that reaches its length limit returns the text up to it with `Truncated` set and discards the rest, because the
device may still be sending and the state of the channel is no longer known. A check that depends on that text yields
`VerifyOutcome.Unverifiable`, never success or failure, and the failure of a command that floods its read is a
`DeviceOutputLimitExceededException`, which is not retriable ([section 8.1](08-commit-model-safety.md#81-the-guard-rule)).

**Enforced by** `ReadEngineLimitTests`, `PreflightTests.Judge_TreatsATruncatedReadAsUnverifiable` and, in the workflow
layer, `PatternEvaluatorCutOutputTests`.

#### A reply that stops where the device waits is not a reply

A device that asks a question on the line (for a missing argument, or for a confirmation), or stops its output at a pager, draws no prompt, and the
next line written would be taken as the answer. A platform that describes such a stop (`PromptSpec.ArgumentQuestionPattern`,
`PagerPattern`) has it watched by the read of the reply of a command (pattern mode) and of each configuration line, not by
a timing read or the reads of the setup, a mode change, a commit or a save: the session writes the one answer that ends the command (the
interrupt sequence, or the quit key alone), writes nothing else, reads to the prompt and fails the command, so output
that a pager cut short is never returned as complete and no line is taken as a value. The pager counts at once; the
question counts after a quiet period, because its text also fits the end of a chunk of a listing. A caller that names
`CommandOptions.ReplyEndPattern` is not watched ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)).

**Enforced by** `MikroTikArgumentPromptTests`, `MikroTikPagerTests` and `FortinetQuestionTests`.

#### A command waits for its echo, but not for ever

By default a command is written and its echo is awaited before the output is read (`CommandOptions.VerifyCommandEcho`
turns the wait off). The wait for the echo is the read timeout capped at 10 s, so a device that never echoes fails at
the read timeout, or after ten seconds, and not after the longest timeout a caller can set.

**Enforced by** `DeviceSessionEchoWaitTests` and, through a whole client, `FaultInjectingTransportTests` (an echo that
is delayed beyond the wait).

#### A login dialog types the password once

The login dialog types the user name once, in answer to its prompt, and the password once, in answer to its prompt; a
prompt for the credentials that comes back after the password was typed, and a refusal, end the login with a
`DeviceAuthenticationException` and never a second attempt, because a repeated wrong password can lock an account. An
Enter key is written only after the channel was silent for a whole read timeout, never to nudge a slow device, and a
prompt counts only at the end of the text, so a banner that mentions the word is not answered
([section 9](09-security-model.md#9-security-model)).

**Enforced by** `DialogLoginSafetyTests` (a password prompt that reappears is never answered again),
`DialogLoginStateMachineTests`, `DialogLoginFlowTests`, `DialogLoginWindowTests` and by the live Telnet tier described
in section 13.6 of `docs/dev/nettiller/integration-tiers.md`.

#### An expired password ends the open at once

A server that accepts an expired password runs the program that changes it in place of the shell. The open reads its
first output with the questions of such a program in sight, anchored to the end of the text, and fails with a
`DeviceAuthenticationException` as soon as the output ends in one: nothing is typed in answer, the message is fixed
text, and a banner that talks about a password change but is followed by a prompt does not fail the open. The forced
password change of MikroTik RouterOS (`new password>`) is one of those questions
([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)).

**Enforced by** `ExpiredPasswordMarkersTests`, `ExpiredPasswordOpenTests`, `FaultInjectingTransportTests`
(`ExpirePassword`, through a whole client), `MikroTikPlatformTests` (the RouterOS change) and, against a real server, the Docker-tier
`AuthMatrixTests.Password_Expired_FailsAtOnceAsAnAuthenticationFailure_AndNothingIsTypedIntoPasswd`.

#### The enable secret answers an anchored question only

The enable secret is typed once, and only when the question for it matched `EnableSpec.SecretPattern`, which must be
anchored to the end of a line or of the text; a descriptor with an unanchored pattern is invalid. A lecture that merely
mentions the word, such as the `sudo` text that says the password will not be visible, is therefore never taken for the
question ([section 7.2](07b-platform-notes-and-experimental-drivers.md#72-enable-secrets)). A device that asks again has refused the secret: the
session leaves the question with the interrupt sequence of the terminal and reports the mode failure. When no prompt
comes back, nothing more is written on that session. A question the session has no secret for is left the same way.

**Enforced by** `PlatformDescriptorTests` (an unanchored pattern is a violation), `LinuxSudoSecretTriggerTests` (the
Linux pattern matches only a request that ends the text), `LinuxSessionTests` (a first `sudo` that prints the lecture
gets the password once, in answer to its request) and `RefusedEnableSecretTests` (a question that comes back is left, not
answered).

#### A rejection pattern names its evidence

Every `ErrorPattern` carries a `PatternOrigin` (`Capture`, `Transcript`, `Documentation` or `Inherited`) and a source
that names the capture, transcript or document it came from. The platforms that were captured from a real image (`vyos`,
`nokia_srl`, `frr`) carry `Capture` patterns only (`vyos` also one `Documentation` pattern, for the commit
lock, whose text comes from a public forum post), as does `mikrotik_routeros`, captured from a RouterOS 7.23.8 Cloud
Hosted Router (its pattern for a configuration line is in the driver); the platforms with no evidence at all (`linux`,
`generic`, `generic_termserver`, `terminal_server`) declare none, so a rejected line there is found only through
`ConfigOptions.ErrorPattern`, and a send with lines that passes none is refused ([section 15.3](15-known-limitations.md#153-drivers-and-platforms)).

**Enforced by** `VyosDataTests`, `FrrDataTests` and `MikroTikPlatformTests` (the origins of those platforms),
`CiscoPlatformTests` (the `Transcript` origin of `cisco_ios`) and `DefaultErrorPatternTests`. No test pins the origins
of `nokia_srl`, and for a platform added later the origin is a review item that nothing enforces, as the documentation
of `PatternOrigin` says.

#### A commit or a save is judged from its own reply

A commit succeeds only when its reply matches one of the success markers of the platform (or is empty, on a platform
whose commit prints nothing), and a reply that matches an error pattern of the step is a failure. A save with markers
behaves the same way; a save without one is judged by its error patterns alone. What leaving the configuration mode
prints afterwards is no evidence either way ([section 8](08-commit-model-safety.md#8-commit-model-safety)).

**Enforced by** `CommitFlowTests`, `SaveFlowTests` and `VyosDriverTests`.

#### A lost connection after a commit is an unknown outcome

When the connection drops, or the device goes silent or floods, after the commit command was written, the commit may or
may not have landed: the call fails with a `DeviceCommitOutcomeUnknownException`, which is not retriable and has the
impact `Unknown` (`Changed` for a confirmed commit), and never with a plain connection error that a retry would repeat
([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)).

**Enforced by** `CommitOutcomeUnknownTests`, `FaultInjectingTransportTests` (a drop, a delay and a flood on the commit
line) and `SshFaultTests` (an SSH disconnect as the commit line arrives, with nothing in force on the device).

#### A rejected configuration reports what it left behind

When a configuration line is rejected, the exception carries the exact index of the line,
`DeviceSession.ConfigLinesSent` counts the lines that were written (0 when entering the configuration mode failed),
and `RetainedLineCount` is derived from the candidate model of the platform: nothing for a private candidate that
commits as a whole, the lines before the outermost open block for a block-structured platform. A count that cannot be
established is reported as unknown, never guessed ([section 8.4](08-commit-model-safety.md#84-what-callers-must-do)).

**Enforced by** `NokiaSrlCandidateModelTests`, `FortinetRetainedLineCountTests`, `RetainedLineCountSeamTests` and
`CandidateDiscardTests`.

#### The leftovers of a persistent candidate are thrown away

A platform whose candidate outlives the session (`CandidateLifetime.Persistent`) keeps the lines of an earlier
session, so the engine discards them when a configuration session is entered and when it is left
(`CommitSpec.DiscardOnEntry` and `DiscardOnExit`); a candidate shared by every administrator is never discarded
silently ([section 8.2](08-commit-model-safety.md#82-commitafter-and-committimeout)).

**Enforced by** `CandidateFlowTests`
(`SendConfigAsync_OnAPersistentCandidateThatHoldsEarlierLines_DiscardsThemOnEntry` and the discard before leaving)
and `CandidateDiscardTests`.

#### A rollback never claims more than it knows

The workflow layer reports what is left on a device after a failed configuration step as one of three values: nothing
had been applied, the inverse lines were sent and accepted, or the state is unknown. The value is derived from what
the library reports (the lines the device accepted and still holds, whether the commit was confirmed, the impact of
the failure) and never from message text, and a rollback that was sent and failed is unknown, not rolled back
([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).

**Enforced by** `NetTillerConfigRollbackTests` in `NetTiller.Workflow.Steps.Tests` and `NetTillerFailureTests` in `NetTiller.Workflow.Tests`.

#### A file transfer uses the lease's connection when the platform allows it

A platform that accepts further channels on its shell connection (`PlatformDescriptor.SupportsMultipleChannels`)
carries an SCP transfer as an exec channel of the connection and the slot the lease already holds; a platform that
does not opens a second connection without a shell and takes two slots, granted together. The SCP exchange is spoken
by the carrier itself over that channel, no SSH library type appears in its API, and the first byte of the device is
awaited for a time of its own, `FileTransferStartTimeout` ([section 6](06-file-transfer.md#6-file-transfer)).

**Enforced by** `ClientFileTransferTests` (one slot and one session on `linux`; the second connection and the one-slot
case of the IOS family), `ScpFileTransferTests` and `ScpStartBoundTests`.

#### Linux file transfers run fixed scripts

Every device command of a Linux transfer is a fixed `sh -c` script that receives the paths as positional parameters,
so a path is never spliced into shell text, and a script reports through markers that its own command line does not
spell, so a login shell that did not run it, or a device that printed only an error, fails the transfer and is never
read as "the file does not exist". A staged upload goes through a directory created with mode 700 under `umask 077`
and is moved into place only when it is complete ([section 6](06-file-transfer.md#6-file-transfer)).

**Enforced by** `LinuxFileCommandSetTests` and `LinuxFileScriptShellTests`.

#### Redaction fails closed

`ConfigRedactor` masks secret lines one line at a time and repeats until a line is stable, in at most four passes; a
line that is still unstable, a line whose pattern times out, and a line longer than 4096 characters that mentions a
secret-like word are masked whole, and a text that cannot be redacted to a stable result yields no snapshot instead of
an unredacted one. A line with terminal control characters is judged in the forms a reader can see, a stateful scan that
a package adds can only mask, and a redaction of command output that fails masks every line instead of throwing. The
built-in rules know the forms of each platform family, some of them by the block a line sits in, and no verb takes them
out; the hash covers the unredacted text, so a keyed hash (HMAC) is available as an opt-in
([section 5](05-configuration-utilities.md#5-configuration-utilities), [section 4.3](04a-client-and-sessions.md#43-configuration-snapshots), [section 9](09-security-model.md#9-security-model),
[default groups](02a-layering-and-feature-model.md#default-groups)).

**Enforced by** `ConfigRedactorTests` (a corpus of samples is idempotent; lines that grow past the scan limit),
`ConfigRedactorPlatformTests`, `ConfigSnapshotBuilderTests`, `ConfigHashKeyedTests` and `CommandOutputRedactionTests` (a
rule that throws masks the output).

#### Parse failures carry no device text

A structured parse failure is data: a reason and the fixed sentence of that reason, never the output, a line of it,
the command or the exception of the parser; the chain adds the reasons only it can give (no parser registered, a
parser that threw, input too large, a time bound). The `Error` of a CLI parser can quote a line of output, so the
session keeps it in `CommandResult.ParseError` and never puts it in an exception message
([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)).

**Enforced by** `StructuredParseOutcomeTests`, `StructuredOutputParserChainTests` and the parser contract scenarios
that `CliOutputParserAdapterContractTests` runs.

#### Patterns that meet device text run in linear time first

Every pattern that is matched against text a device controls (the read patterns of the engine and of a driver, the
rules of a template) is first tried with the linear-time engine, which crafted output cannot make run long; a pattern
that needs a construct that engine lacks (a look-around, a back reference) falls back to the backtracking engine with
a match timeout, 5 s in the read engine, and a timeout is a `DeviceReadException`. The TextExtract engine applies the
same order to the rules of a template: a linear-time screen decides whether a rule matches before the backtracking
extractor runs ([TextExtract line matching](../textextract/04-regular-expressions.md#43-matching-a-line-screening-then-extraction)).

**Enforced by** `PatternCacheTests` for the read engine and, for templates, by the screening in the TextExtract engine
described in the section linked above.

#### A typed operation is governed like a command

A call over an endpoint protocol (RESTCONF and NETCONF ship) is a typed operation of the device operation runner, and it
passes the same governance as a command-line call: the operation filters, the command policy, the approval hooks, the session
write gate, the connection guards and the audit sink. A write states its intent text before anything is sent (for RESTCONF
`restconf <verb> <target>`, with the values of secret list keys masked, and for NETCONF `netconf <verb> <datastore> <elements>`), the gate is asked once with every intent of the call, and
a refusal means that nothing was sent. A protocol that keeps no connection state, such as RESTCONF, has its guards asked
again for every operation. The secrets of the call are masked in what the audit, the logs and the transcripts keep, and a
protocol that cannot redact its payloads does not record them ([Redaction fails closed](#redaction-fails-closed) has the
same rule for configuration text).

**Enforced by** `RestConfEndpointContractTests` in `NetTiller.Protocol.RestConf.Tests` and `NetConfEndpointContractTests` in
`NetTiller.Protocol.NetConf.Tests`, which run the endpoint contract suite of `NetTiller.Testing`
([section 13.17](13-testing-your-app.md#1317-the-endpoint-contract-suite)) on the real clients and pin the scenarios that do
not apply (`RestConfHarnessCapabilityTests`, `NetConfHarnessCapabilityTests`), and by the scenarios of the core against its
own runner (`RunnerEndpointContractTests`). [Section 19.6](19-restconf.md#196-what-policy-approval-the-write-gate-and-the-audit-see)
and [section 22.8](22b-netconf-governance-and-operations.md#228-what-policy-approval-the-write-gate-and-the-audit-see) list what each operation shows to
each feature.

#### Detection changes no configuration

Device type detection sends only the read-only commands of the platform signatures (typically `show version`), after
the session setup of the hinted platform (paging, width) when the caller named one, and writes no configuration line;
no setup is sent for a device that was not hinted, because a setup command of one platform means something else on
another. The signatures are data of the registered platforms, every read and the whole run are bounded in time and in
characters, and no message of the detector holds device text ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)).

**Enforced by** `SignatureDeviceTypeDetectorTests` and `BuiltInDetectionTests`, and by the code path of
`SignatureDeviceTypeDetector`, which writes nothing but the signature commands and that setup.

### 17.5 What the design deliberately does not do

These are limits of the design, not defects. Each links to the section that describes its consequence; the platforms and
areas that have been checked against real devices are listed in [section 15.1](15-known-limitations.md#151-what-is-not-verified), and the
limits of the seams in [section 15.7](15-known-limitations.md#157-extension-seams-and-absent-features).

- **Two wire families.** NetTiller drives the interactive command line over SSH and Telnet, and the RESTCONF client
  reaches a device over HTTPS ([chapter 19](19-restconf.md)) and the NETCONF client over TLS ([chapter 22](22a-netconf.md)).
  It has no SNMP or gNMI client. The SSH package opens exec and direct-TCP channels only: NETCONF over SSH needs a service
  channel, which the SSH library offers no raw byte stream for, so it waits for a protocol-neutral channel contract in a
  later release ([section 15.7](15-known-limitations.md#157-extension-seams-and-absent-features)).
- **One SSH carrier, one thread per shell session.** `NetTiller.Protocol.Ssh` has a single carrier on SSH.NET: no
  asynchronous carrier, no second carrier inside the package and no public seam for one. A different SSH stack replaces
  the whole `ssh` transport through `UseCustomProtocol`. No limit on the sessions of a process exists in the code, and
  no test measures a ceiling, so the number of reader threads is whatever a worker holds
  (section 17.2 of `docs/dev/nettiller/design-rules.md`).
- **A device limit across processes needs a shared store.** The coordinator that is the default counts the sessions of
  one service provider; the lease of another process is invisible to it, and its leases cannot be lost. A package or the
  host replaces it with `UseLeaseCoordinator`, or keeps the leases in an `IDeviceLeaseStore` with `UseLeaseStore`: the
  store contract and a coordinator over it (renewal, the failure policy, the lost lease) ship in `NetTiller.Core`, and the
  scenario sets for both in `NetTiller.Testing`. `PostgreSqlLeaseStore` of `NetTiller.Leasing.PostgreSQL`
  (`UsePostgreSqlLeaseStore`) holds one limit for all workers that use one database, and every grant carries a fencing
  token from a sequence of that database. It does not hold a limit across databases, and it is no lock on the device:
  a session opened without it, by another tool or a person, is not counted. `InMemoryLeaseStore` of
  `NetTiller.Leasing.InMemory` holds its leases in the process
  ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases),
  [section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).
- **Core ships seams and a reference policy; the rules are optional packages.** `NetTiller.Core` ships the contracts of
  the operation filter, the approval hook, the command policy (with the context and the actor of the call), the session
  write gate, the connection guard and the audit sink, a dry run for the command and configuration calls, and a
  reference command policy, a list of patterns without a built-in list of commands. A policy engine, dangerous-command
  lists, a callback approval, a hash-chained audit, a token bucket, a circuit breaker and a lockout guard come from
  packages that a host adds one by one ([section 4.15](04h-governance-packages.md#415-optional-governance-packages)). Their limits are by design:
  - A text policy, a deny list and a rule engine are not authorisation. They judge the text that a caller sends, and a
    device accepts abbreviations and aliases that a rule may not expect ([section 4.17](04h-governance-packages.md#417-dangerous-command-lists)).
  - The operation filter, the hook and the policy judge the call and the commands of its request, not what a caller does
    on an open session or inside `ExecuteAsync`. The write gate does, and it is asked once about an upload, but it does
    not see the commands and the channel of a file transfer, a download, what a capability provider writes on its own
    channels, or everything a commit does ([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters),
    [section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)).
  - The actor is asserted by the caller and not verified ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)).
  - The audit events of the core are no chain: their sequence number has gaps. `NetTiller.Governance.AuditChain` chains
    the records it writes to a stream of the host, but a chain only shows that the lines the verifier reads agree with
    one another; there is no signature, and the head has to be kept elsewhere ([section 10.7](10c-health-and-audit.md#107-audit-events),
    [section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)).
  - The guards of `NetTiller.Resilience` keep their state in memory, per process
    ([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)).
- **No configuration transaction in Core.** The commit models, candidate lifetimes and the commit, save and discard
  steps exist ([section 8](08-commit-model-safety.md#8-commit-model-safety)), but there is no API that loads, compares, commits, confirms and
  rolls back a candidate as one object; the three-state rollback outcome belongs to the workflow and Durable Task
  layers.
- **Archive and compliance only read.** They send no configuration command, remediate nothing and restore nothing
  ([chapter 21](21-archive-and-compliance.md)).
- **State sources carry a name only.** There are no getters and no state records, and the seam is experimental
  (`GBNP0002`, [section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)). A platform is
  data that only code builds: no declarative loader exists, and no code is discovered by name or from a directory, so
  there is no runtime plugin loading ([section 15.7](15-known-limitations.md#157-extension-seams-and-absent-features)).
- **Output is collected whole.** A read ends at a prompt or a reply end pattern and the text is held in memory up to
  `MaxBufferedOutputLength`; nothing is streamed ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)).
- **Only the connect is repeated.** `NetTiller.Core` makes one connect attempt for each call; a policy, such as the one
  of `NetTiller.Resilience`, can repeat the connect, and a command, a configuration line or a transfer that fails is
  never repeated by the library ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)).
- **No inventory service or secret store.** The seams are `DeviceTarget`,
  `IDeviceInventorySource` (file, configuration, NetBox and Nautobot sources ship, and the composite and cached sources
  merge and cache them, [chapter 20](20-inventory.md); they only read),
  `IDeviceCredentialProvider`, `ISecretDecoder` and the configuration snapshot with its hash; the application resolves
  names to targets and looks credentials up ([section 1.3](01-standalone-use.md#13-using-the-client)).
- **Evidence differs by platform.** The rules above hold for every platform in the catalogue, but only `linux` over SSH
  and the captured `vyos`, `nokia_srl`, `frr` and `mikrotik_routeros` have been exercised against real device text; the
  others rest on documentation and recorded transcripts ([section 15.1](15-known-limitations.md#151-what-is-not-verified)).

### 17.6 Capabilities not yet implemented

These capabilities are not built. Most entries name the project where the capability would live and, where there is
something, what exists today to build on. None is a commitment; the limits that follow from their absence are in
[section 17.5](#175-what-the-design-deliberately-does-not-do) and [section 15](15-known-limitations.md#15-known-limitations-and-leftovers).
Test-framework integration is out of scope.

**Testing and operations**

- **SSH test server and SSH-level faults.** A public SSH server for tests, and faults of the SSH layer as parts of a
  `FaultPlan`: a disconnect at the key exchange, at the login or in the middle of a command or a commit, silence, a
  channel limit, starved keep-alive probes. `NetTiller.Testing` ships the recording, replay and in-memory doubles and the
  transport-level faults ([section 13.10](13-testing-your-app.md#1310-the-public-testing-package-nettillertesting),
  [section 13.13](13-testing-your-app.md#1313-fault-injection)), and no SSH server. The scripted and the replay SSH server are internal types
  of the test kit of this repository, and the SSH-level faults exist only as tests over the scripted one
  (`SshFaultTests`); starvation by server probes is not among them, because that server sends none.
- **Benchmarks and dashboards.** A benchmark project and a dashboard pack (Grafana, Prometheus, OpenTelemetry Collector)
  whose instrument list is tested against the library's instrument catalogue. Intended homes: `test/nettiller/Benchmarks`
  and `docs/observability`.
- **Quality tooling.** A property-testing library (a few tests draw seeded random input by hand today) and mutation
  testing, each to be tried first on the test runner of this repository; a metric collector for the tests of the
  instruments, which listen with hand-written listeners today; and a coverage gate on the changed lines with a floor of
  90 percent, where the gate that exists is a ratchet on per-package minimums (section 13.9 of `docs/dev/nettiller/testing.md`).
  Three shared seams would also serve NETCONF and governance: one policy for the library's regular expressions (the
  linear-time engine and the length bounds are applied in several places today), a pin verifier for TLS certificates
  (the host-key pins are a detail of the SSH package) and a generic bounded inbox for messages (`TransportInbox` bounds
  queued text only). Intended homes: the test projects and `NetTiller.Core`.

**Protocols**

- **NETCONF over SSH, notifications and schema retrieval.** NETCONF over TLS ships ([chapter 22](22a-netconf.md)). Still to
  come: the SSH carrier, notifications, `get-schema`, vendor profiles and a lease capability. The lease capability seam
  exists; NETCONF over SSH needs a service channel that the SSH package does not open yet.
- **SNMP and gNMI/gNOI.** One package each, as lease capabilities and as additional state sources, under
  `src/nettiller/Protocol/`. RESTCONF is not among them: it ships as an endpoint protocol, not as a lease capability or a
  state source ([chapter 19](19-restconf.md)). The capability seam and the state-source seam exist.
- **More SSH carriers.** A public seam for a second SSH implementation (a system `ssh` process, optionally a dev-tunnel
  carrier) in `NetTiller.Protocol.Ssh` and sibling packages. Today a different stack replaces the whole `ssh` transport.

**State and configuration**

- **State getters.** Typed, vendor-neutral records (facts, interfaces, counters, LLDP, BGP, ARP, routes, VLANs and so
  on) with a snapshot call and workflow steps. The state-source seam and the registry that orders sources per device
  type exist; a source carries a name only and nothing calls it. Contracts would live in `NetTiller.Core` and the
  aggregator in `NetTiller.Management.State`.
- **Candidate configuration, remediation and rendering.** A transaction object (load, compare, commit with a message,
  confirm, pending, discard, roll back) with per-driver capabilities, remediation of failed compliance rules and template
  rendering. The session-level commit primitives exist ([section 8](08-commit-model-safety.md#8-commit-model-safety)), and compliance checking with
  JSON rule packs has shipped ([section 22](21-archive-and-compliance.md#22-compliance-and-fleet-scans)). Intended homes: `NetTiller.Core` for the contracts and
  `NetTiller.Management.Rendering`.

**Packages**

- **Secret references beyond credentials.** The password, the enable secret, the private key and its passphrase can be
  references to a secret ([Secret references](01-standalone-use.md#secret-references)), but the lines of a configuration and the credentials
  of a jump host (`SshOptions`) are not decoded, and no decoder for a vault exists: the sample has decoders for
  environment variables and files only, and `NetTiller.Core` ships none. The same `ISecretDecoder` seam of
  `NetTiller.Core` would serve both; a vault decoder is one of the packages below.
- **Packages with verbs on the seams.** Vendor driver and template packages, health checks, resilience, an in-memory
  lease store, the governance features and the testing package ship ([section 2](02a-layering-and-feature-model.md#2-projects-packages-and-layering)).
  The following do not exist; each would be a package under `src/nettiller/` whose verbs supply one seam of
  [the feature model](02a-layering-and-feature-model.md#the-feature-model):
  - secret decoders for Key Vault and Vault;
  - an inventory source for Consul, implementing `IDeviceInventorySource` and reading its token from its own options,
    never from the entry;
  - lifecycle sources for the end of support of modules and of software (the shipped ones cover hardware models,
    [section 20.5](20-inventory.md#205-lifecycle-dates-and-the-replacement-report));
  - a state source for OpenConfig;
  - compliance baseline packs for platforms other than Cisco IOS and IOS XE, Arista EOS and VyOS, and template packs for
    the configuration rendering above;
  - approval hooks for ServiceNow, Teams and Jira (the callback approval only calls a delegate of the host);
  - sinks that send audit events or session transcripts to an external store or queue;
  - event ingest from syslog and from a NETCONF relay;
  - a console or serial transport;
  - lease stores for Consul, etcd and SQL Server;
  - OpenTelemetry wiring, a diagnostics endpoint and an MCP or OpenAPI gateway;
  - a `dotnet` tool that drives NetTiller from the command line, Roslyn analyzers with a source generator for parsers,
    and a cache for state getters.
- **Drivers for other platforms.** AireOS, SmartAX, ScreenOS and the `hp_procurve` and `dell_force10` families have no
  driver; a package or a host can add one ([section 14](14-adding-a-platform.md#14-adding-a-driver)).
- **A contribution path for the built-in redaction rows.** The built-in redaction rows of the vendor families stay in
  `NetTiller.Core` (the exceptions of the Core boundary, `docs/dev/nettiller/architecture.md`), because no public path reproduces their
  output. A package adds rules of its own, which run next to the built-in ones.

**Coordination**

- **Fenced device changes and further lease stores.** No configuration step takes a fail-closed lease and returns the
  fence, and no Redis store exists. The store contract (`IDeviceLeaseStore`), the coordinator over it (a renewing
  heartbeat, fail closed for changes and open for reads, the lost lease), `UseLeaseStore` and `AddStoreBackedCoordinator`
  are in `NetTiller.Core` ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)),
  the contract suite for stores is in `NetTiller.Testing`, and the stores for one process and for PostgreSQL are in
  `NetTiller.Leasing.InMemory` and `NetTiller.Leasing.PostgreSQL`. So another backend is a class that passes the store
  scenarios. Intended home of the Redis store: `NetTiller.Leasing.Redis`.

**Governance**

- **Rules and integrations that no package has.** The governance packages and the guards of `NetTiller.Resilience` ship
  ([section 4.15](04h-governance-packages.md#415-optional-governance-packages) to
  [section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)). Missing are a time condition for a change window;
  an approval that waits for a workflow event or a ticket system (the callback approval calls a delegate, and nothing
  waits or persists); signing of an audit chain and anchoring of its head outside the destination; guard state that
  processes share; deny lists for `generic` and `frr`; and a check of the library deny lists marked `Unverified`. A new
  rule would be a package of its own on the public contracts, and the waiting approval would live in the workflow layer.

**Archive**

- **Archive upkeep.** The archive keeps versions in a Git repository, in PostgreSQL or in a store of the application and
  reports drift ([section 21](21-archive-and-compliance.md#21-configuration-archive)), and the compliance scans capture
  and compare on both engines, also without a rule pack
  ([section 22.5](21-archive-and-compliance.md#225-scan-on-an-engine)). Missing are a call that removes a chosen version and a
  step that only archives, without the inventory source that a scan needs.
