# NetTiller — design rules

### 17.1 Engine invariants

These rules hold for the read engine, the session, the connection pipeline and the extension seams of `NetTiller.Core`.

#### The transport is pulled, not pushed

`IDeviceTransport` has four members: `IsAlive`, `WriteAsync`, `ReadAvailable`, which drains what is queued and never
waits, and `WaitForDataAsync`, which returns `true` when text is available and `false` after a timeout or a close. The
engine polls and waits; a carrier never calls into the engine, it decodes into a bounded inbox that the engine drains,
and it hands over text as received, because line-feed normalization and escape-sequence removal happen above it. A
session writes one logical line and its Enter key in a single `WriteAsync`, and a transport that a blocked call can be
freed from implements `IAbortableTransport`.

**Enforced by** the transport scenarios (`TransportContractScenarios` of `NetTiller.Testing`), which run against the SSH
shell transport (`SshShellTransportContractTests`), the Telnet transport (`TelnetTransportContractTests`), the scripted
double of the session tests (`ScriptedDeviceTransportContractTests`), the transport of the sample package and the replay
transport ([contract suites](testing.md#contract-suites)), so that every carrier is held to the same clauses; and by
`ChaosScenarioTests` (a carrier whose blocked call ignores its token is freed when the close aborts the transport).

#### A read ends at a pattern, then settles

A read ends as soon as one of its patterns matches and then watches the channel for a settle time, so that text the
device repaints after the prompt is seen and the last prompt wins. By default the settle time is 200 ms for setup steps
and mode checks and none for a command (both are data of the platform, `TimingSpec`), the timeout is absolute and does
not restart when text arrives, and only the tail of the buffer is matched, so the cost stays linear in the amount of
text. Every wait is a `WaitForDataAsync` for the time that is left, cut into slices of at most one second, so a
cancellation is seen within a second even by a transport that does not observe its token.

**Enforced by** `ReadEngineSettleTests` (settle, last prompt wins, absolute timeout), `ReadEngineMatchingTests` (random
chunk boundaries give the text of one chunk; a megabyte in small chunks), the
`WaitForData_CancelledWhileWaiting_ReturnsWithinOneSecond` scenario of the transport contract and `ChaosScenarioTests`
(a cancellation that fires on the manual clock inside a silent wait is seen at the end of that one-second slice, not at
the end of the echo wait).

#### A prompt is assembled before it is trusted

When a read matched the base prompt but the line stops in the middle of a word and ends in no terminator, the rest of
the prompt is probably on its way: the read waits for the next piece, at most 250 ms per piece and 2 s in all
(`TimingSpec.PromptPieceWait` and `PromptTotalWait`). A prompt is cut at the first terminator that is followed by white
space, so text typed after it never becomes part of it, and a prompt probe drops the output that has not been read
before it sends Enter, so the answer is not mixed with older text.

**Enforced by** `ReadEngineSettleTests` (pieces and the total allowance), `PromptStateTests` (the cut),
`ReadEngineMatchingTests.Clear_DropsTheRetainedTextAndTheUnreadOutput` and, through a whole client,
`FaultInjectingTransportTests` (a split prompt on either side of the wait for a piece) and `ChaosScenarioTests` (a
cancellation inside the wait for a piece; a prompt that keeps trickling in is given up on after the total wait).

#### A session knows whether it can vouch for its shell

A session moves from connecting through authenticated and preparing to ready, an operation takes it to busy and back, a
second operation while one runs is refused, and the phase and a poison flag are two separate values. An operation that
ends in a way that leaves the shell state unknown (a cancellation, a timeout, the output limit, a closed channel)
poisons the session and aborts its transport; a poisoned session closes without the graceful logout and is never pooled,
except that a driver whose cleanup restores a setting of the device (FortiOS) still runs it, bounded by
`SessionCloseTimeout`. A failure that comes from a complete reply (a rejected line, a refused mode, an unsupported
request) leaves the shell at a prompt and poisons nothing.

**Enforced by** `SessionStateMachineTests` (the transitions, one `Begin` at a time, a poison that sticks),
`DeviceSessionAbortTests` (what aborts the transport and what does not), `DeviceSessionShellStateTests` (which failures
leave the state known), `ChaosScenarioTests` (a second operation is refused while the first is blocked in the transport;
a close cancels a blocked operation at half the close timeout and aborts the transport a tenth of the timeout later) and
`SshFaultTests` (a disconnect as a command arrives, and a stalled shell on a live connection, poison the session).

#### Errors are data

Every error NetTiller raises is a `NetTillerException` that reports `FailureKind`, `IsRetriable` and `DeviceStateImpact`
as data, taken from one table keyed by the exception type (and, for a few types, by the data the exception carries), so
a caller branches on the properties and not on a message; a cancellation stays an `OperationCanceledException`. Messages
are fixed text that name a category, an endpoint or a device type and never quote device output, a command, a
configuration line or a credential; what a caller may need sits in dedicated, scrubbed properties such as `Output` and
`PartialOutput`. A retriable failure is not always safe to repeat (a configuration retrieval that timed out is retriable
with the impact `Unknown`), and output beyond the limit is not retriable
([section 4.1](../../guide/nettiller/04a-client-and-sessions.md#41-client-api-versus-session-api)).

The sets of operation kinds, write kinds, failure kinds, access values, `error.type` values, `network.transport` values
and transcript kinds grow in minor releases. A consumer that decides on one of them must have a default arm: a kind it does
not know is a write (for a policy or a hook) or unknown (for a dashboard), never absent. An author of a new member gives it
the next number: a numeric value is never reused, and an existing one never changes meaning.

**Enforced by** `FailureClassificationTests` (one row per exception class, the properties of each type, the retriability
rules), `DeviceExceptionSanitizerTests` (an exception from a library is reported by its type name alone),
`ChaosScenarioTests` (a cancellation while the answer to a commit is late stays a cancellation, and the device has
committed) and, for the text of an SSH disconnect, `SshFaultTests` (before a channel opens) and
`ScriptedDeviceTextLeakTests` of `NetTiller.Integration.Standalone.Tests` (also as a command arrives and on an open
session). No test checks the text of an SSH disconnect that arrives in the middle of a commit.

#### One pre-flight, before anything is opened

A request that can never succeed is refused before the credentials are looked up, a slot is taken or a connection is
opened: a line that is not one line of printable text, a save the platform does not have, a commit it does not support,
a change that would be lost for want of a commit. The same checks, without the persistence rule that only a one-shot
send applies, run again when a session operation starts, ahead of its first write, so a refused request never leaves a
device half configured. Every refusal is a fixed message that names the device type and the option at fault and never
quotes a line.

**Enforced by** `PreflightTests` (each check, and that the first problem is the one thrown),
`NetTillerClientCommitSafetyTests` (each refusal happens before anything is opened), `DeviceSessionConfigInputTests` (the
run inside a session) and `ChaosScenarioTests` (an impossible request is refused at once while the only slot of the
device is held, and never waits for it).

#### Authentication follows one order

Over SSH the credentials are offered as a private key (the inline key, then the key file), then the password, then
keyboard-interactive, which is added only when a password exists and `SshOptions.AllowKeyboardInteractive` is set (the
default). The chain is built in one place in `NetTiller.Protocol.Ssh` and serves the device and the jump host alike.
Keyboard-interactive answers the first prompt of an exchange with the password and fails the attempt with a
`DeviceAuthenticationException` on any further prompt (a password change, a one-time code), so an account is neither
locked nor changed by a guess ([section 9](../../guide/nettiller/09-security-model.md#9-security-model)).

**Enforced by** `ProbeTests.ConnectionInfo_AuthenticationChain_FollowsTheCredentials` (the order),
`SshKeyboardInteractiveResponderTests` (one answer, then refusal) and, against a real OpenSSH server, the Docker-tier
`OpenSshAuthenticationTests`. No in-process server of this repository offers keyboard-interactive, so the exchange with
a server is covered by the Docker tier only.

#### A device is counted by its identity

The sessions to a device are counted under its identity: `DeviceTarget.DeviceKey` when the target carries one, otherwise
the resolved `host:port`. A bare host would serialize a whole lab whose nodes all answer on `127.0.0.1` on different
ports, and two addresses of one device that share a key are one device. A file transfer that needs a second connection
takes two slots of the same identity, granted together or not at all
([section 4.6](../../guide/nettiller/04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).

**Enforced by** `DeviceIdentityTests`, `NetTillerClientLeaseTests` (`TwoAddressesWithOneDeviceKey_AreOneDevice`,
`ADifferentDevice_IsNotLimitedByTheFirst`), `InProcessDeviceLeaseCoordinatorTests` (keys compare ignoring case; slots
are granted together), for any coordinator the lease coordinator scenarios
(`InProcessDeviceLeaseCoordinatorContractTests`, `StoreBackedLeaseCoordinatorContractTests`), for any lease store the
lease store scenarios (`InMemoryLeaseStoreContractTests`, and `PublicInMemoryLeaseStoreContractTests`, which uses the
public surface only) and `ChaosScenarioTests` (two ports of one host are two devices; two hosts with one device key are
one; two calls that each need both slots are granted one after the other; a session that is still closing keeps its
slot).

#### Connection pooling is off by default

`NetTillerOptions.SessionPoolEnabled` is `false`, and while it is, no pool object, timer or state exists. A session goes
back to the pool only when it is ready, its channel is alive, the engine can vouch for its shell, it sits at a user or
privileged prompt (not in a configuration mode or a candidate), it is younger than `SessionPoolMaxLifetime` and no other
call waits for a slot of its device. A pooled session that is past its idle time or its lifetime, or whose channel the
device closed while it was idle, is evicted; every other reuse starts with a health check, Enter and a prompt within one
second ([section 4.7](../../guide/nettiller/04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)).

**Enforced by** `NetTillerClientPoolTests` (`AddNetTiller_WithTheDefaultOptions_NeverConstructsAPool`, and a failed call
does not pool its session), `SessionPoolTests`, `DeviceSessionPoolingTests` and `ChaosScenarioTests` (a channel that the
device closed while idle is evicted; a health answer on either side of the second keeps or replaces the session; a
returning session is closed when a call waits for its slot; the session of a cancelled call is not pooled).

#### The Enter key has one rule and five layers

What an Enter key is, is decided in one place, `EnterSequenceText` (`src/nettiller/Core/Drivers`): one or two characters, each
a carriage return or a line feed. The characters are what the descriptor (`TerminalSpec.Validate`) and a connection
(`DeviceConnectionOptions.EnterSequence`) accept; a setting that is bound from configuration, a target, an inventory entry,
a vendor option, `UpdateEnterSequence` and a request also accept the names `CR`, `LF` and `CRLF`, because configuration binding
keeps strings and only JSON can hold a control character. Every refusal text is fixed and never repeats the value. The
layers, lowest first, are the descriptor, the driver setting (`DriverEntry.EnterSequence`, applied by `DriverEntry.Adopt`
through `ReplaceDescriptor`, so it composes with a vendor update and goes with the driver when the driver is removed),
`NetTillerOptions` (the map of device types over the scalar), `DeviceTarget.EnterSequence` and
`DeviceConnectionOptions.EnterSequence`. `DeviceConnectionResolver.ResolveEnterSequence` reads the target, then the map, then
the scalar, and answers `null` when none is set, which leaves the driver's own. The rest follows from that:

- A session pool key holds the resolved Enter sequence (`PoolKey`), but it stays out of the credential hash, so the audit
  fingerprints do not change with it.
- Detection has no driver yet, so `NetTillerClient` asks for the target, then the resolver for the hint, then the hinted
  driver's own Enter sequence, and sends a line feed when it has none. There is no second probe.
- `NetTiller.Workflow.Abstractions` and `NetTiller.DTFx.Abstractions` do not reference the core, so `DeviceRequestValidation`
  states the rule again with its own fixed texts; both copies are pinned by the contract tests.
- The request policy of the steps and of the activities compares a request value, as characters, with what the options give
  the device type (the map entry, else the scalar, never the driver's own value), and a difference is an override.
- The verb is `UpdateEnterSequence` because the architecture tests allow only the verbs Use, Add, Remove, Update and Configure.

**Enforced by** `EnterSequenceTextTests` (the accepted and refused texts), `DriversEnterSequenceTests` and
`VendorEnterSequenceOptionsTests` (the driver layer and the vendor options), `NetTillerOptionsEnterSequenceTests` and
`DeviceConnectionResolverEnterSequenceTests` (the order of the layers), `NetTillerClientDetectionEnterSequenceTests` (the
detection order), `PoolKeyTests`, `EnterSequenceContractTests` in the Workflow and DTFx test projects, and
`NetTillerEnterSequenceTests` of the steps and of the activities (the override rule).

#### Secrets live in one set per session

The login password and the enable secret of a session, with the private key and its passphrase (which are scrubbed and
never typed; a value that was decoded from a [secret reference](../../guide/nettiller/01-standalone-use.md#secret-references) is in the set exactly like a literal
one), are held by one `SecretSet`. The workflow and Durable Task layers mask what they return with
`SecretMasker.ForCredentialDomain`, a second set with the lengths, the mask and the extra forms of `SecretProfile.CredentialDomain`
([section 9](../../guide/nettiller/09-security-model.md#9-security-model)). The engine types a secret from it by kind, so a driver hook names the secret and never
holds its text, and every text that can reach a transcript or an exception property is scrubbed by it first. The
scrubber is token aware: a secret of eight characters or more is masked wherever it occurs, a secret of three to seven
only where it stands alone as a token, a shorter one not at all, and a secret split across two reads is masked whole.

**Enforced by** `SecretScrubberTests` (the length thresholds, overlapping and multi-line secrets),
`CredentialDomainMaskerTests` (the profile of results and failures, whole and in pieces),
`SecretScrubberStreamTests` (a secret split across pieces is masked whole and no fragment is released) and
`ChaosScenarioTests` (a secret that a device echoes in two pieces is masked whole in the transcript, wherever the cut
falls).

### 17.2 SSH carrier rules

These rules belong to `NetTiller.Protocol.Ssh`, which sits on the SSH.NET library. The library reads a shell stream
with blocking calls only, buffers what it receives without a bound, and can deadlock when a stream is closed while the
server closes the channel; the rules say what the carrier does about each.

#### The client is closed first, and the close is bounded

The library takes two locks in opposite orders when a shell stream is disposed and when the server closes the channel at
the same moment, so a teardown disposes the SSH client first, then the shell stream and every registered channel, then
the forwarded port, the bastion and the authentication contexts. It runs on a dedicated background thread named
`nt-ssh-close` (the thread pool only when no thread can be started), because disposing the client can block without
limit; `Abort` starts it and returns at once, and `DisposeAsync` waits for it at most `SessionCloseTimeout`. When that
time passes the close is abandoned (one Warning, the counter `nettiller.session.dispose.abandoned`), the slot is
released, and what the blocked disposal never reached is closed from other threads
([section 15.2](../../guide/nettiller/15-known-limitations.md#152-transport-sessions-and-leases)).

**Enforced by** `TeardownTests` (a close loop of 300 cycles against an in-process server, trait `Slow`: every close
within its bound and no `nt-ssh-reader` or `nt-ssh-close` thread left; abort from many threads; a dropped connection
wakes the reader), `ChaosScenarioTests` of `NetTiller.Protocol.Ssh.Tests` (a close that races the close of the server,
and the close of a connection whose server answers nothing, end with no abandoned close and no thread left), the
Docker-tier `OpenSshServerLimitTests.FrozenServer_AbortReturnsAtOnce_DisposeIsBounded_AndNoSessionIsLeftBehind` and the
`Abort_*` and `Dispose_*` scenarios of the transport contract.

#### Server keep-alive probes are answered

A server that wants to know whether the client is alive (OpenSSH `ClientAliveInterval`) sends a `keepalive@openssh.com`
request on the shell channel and counts the unanswered ones. The library knows that request name but never replies to it
on a shell channel, so the carrier removes the name from the `ChannelRequests` of the connection information; the
library then answers it with a channel failure, like any request it does not know, and a server counts that as proof of
life. This does not depend on the client's own `SshOptions.KeepAliveInterval` (10 s by default), which only keeps
firewall and address-translation state alive and detects no dead peer: a frozen device is detected by the read timeouts.

**Enforced by** `ProbeTests` (the name is removed from the connection information, and kept when the internal switch is
off; a command that is silent for 9 s survives a server that probes every 2 s) and, with a negative control, the
Docker-tier `OpenSshProbeTests` against a real OpenSSH server: the same silent command completes with the probes
answered, and the server cuts the session when they are left to the library. The server of the carrier tests
(`CarrierServer`) is the only in-process server that sends probes, and its probes are global requests, which the library
always answers, so only the Docker tier shows what the removal does. The client's own `KeepAliveInterval` is checked by
`SshFaultTests`, which counts what an idle connection sends through a TCP relay (probes at the interval, nothing for an
interval of zero, and probes to the bastion through a jump host).

#### Channels are budgeted before the library is asked

A connection may have `SshOptions.MaxConcurrentChannels` channels open at once (4 by default, 1 to 100), the shell
included. The library blocks without a timeout on the first channel beyond its own session limit, so the carrier
reserves a channel before it calls the library and refuses the channel beyond the budget at once with a
`DeviceBusyException`; it also lets the library try a channel open once, so a channel whose open the server refuses is
reported the same way and the connection survives. A server that agrees to the open, refuses the exec request and then
ends the channel is not reported at the open: an SCP transfer on it fails with a `DeviceFileTransferException` (the
device ended the channel before the transfer started; `FileTransferFailed`, retriable, impact `Unknown`), the budget
slot is given back and the connection survives.

**Enforced by** `ChannelTests.Budget_RefusesAtOnce_AndAClosedChannelGivesItsSlotBack`, `SshFaultTests` (a channel beyond
the budget of the client never reaches the server; a server that refuses the exec request, with and without a transfer),
`ChaosScenarioTests` of `NetTiller.Protocol.Ssh.Tests` (opens and reservations that race the budget admit exactly the
free channels) and, against a server that allows fewer sessions than the budget, the Docker-tier
`OpenSshServerLimitTests.MaxSessions_AChannelBeyondTheServersLimit_IsADeviceBusyFailure_AndTheConnectionSurvives`.

#### Unread output is bounded

The shell stream of the library keeps every byte it receives until someone reads it and does not slow the device down,
so a client that does not read is flooded at wire speed. The carrier therefore reads continuously into a bounded inbox
(`NetTillerOptions.MaxBufferedOutputLength`, 16 Mi characters by default) and never lets the receiving thread block; when
a device floods a session nobody reads, the backlog and every later byte are dropped, the connection is torn down, and
the next read fails with a `DeviceOutputLimitExceededException` that names the limit and none of the output. Exec and
port-forwarded channels are bounded the same way by `SshChannelOptions.MaxBufferedBytes` (16 MiB), and an overflow
closes only that channel.

**Enforced by** `TransportInboxTests`, `SshChannelBufferTests`,
`ChannelTests.OutputNobodyReads_ClosesOnlyThatChannel_AtItsLimit`, the `Output_AtTheLimit_IsDeliveredComplete` and
`Output_BeyondTheLimit_FailsWithTheLimitAndNoOutput` scenarios of the transport contract and `ChaosScenarioTests` of
`NetTiller.Protocol.Ssh.Tests` (a flood over SSH that nobody reads ends the connection at the limit, and the next read
names the limit only).

#### Output sent before a close is still read

A device that prints its last output and closes the channel (a logout, a session it refuses with a message) must not
lose that output. The library keeps the bytes of a shell stream until they are read and reports the end only after them,
but it raises the close event while the reader thread may still hold the last chunk it took or may not yet have taken
it, and an inbox that was completed drops every later piece of text. The close event therefore only marks the transport
closed (`IsAlive` turns `false`); the reader thread completes the inbox after its last read, so everything the device
sent before the close is queued first and a pending wait returns `false` as soon as the reader has finished. A shell
that the device closed before the transport started receiving is handled the same way. A lost connection, an abort and a
dispose complete the inbox at once instead: a pending wait must end promptly there, even when the teardown is slow, and
output that had not reached the inbox by then is not guaranteed to be delivered.

**Enforced by** `TeardownTests.OutputBeforeARemoteClose_IsStillReadable` (the device answers and closes),
`OutputBeforeARemoteClose_IsStillReadable_WhenTheReaderIsBehindTheClose` (a test encoding holds the reader thread while
the device answers and closes), `OutputOfAShellClosedBeforeTheTransportStarted_IsStillReadable`,
`TransportStartedOnAClosingConnection_IsClosedAtOnce` and `ChaosScenarioTests` of `NetTiller.Protocol.Ssh.Tests` (output
sent before the close, with the reader behind the stream, is read whole and in order).

#### One reader thread per shell session

Because the library reads a shell stream with blocking calls only, every shell transport starts one background thread
(`nt-ssh-reader`) that blocks in `Read`, never in `Expect`, and moves each chunk into the inbox; each SSH client also
has the message-loop thread of the library, and a teardown thread exists only while a connection is being closed.
Nothing in the code limits the number of sessions a process runs: `MaxConcurrentSessionsPerDevice` counts sessions per
device, so the reader threads grow with the sessions a worker holds
([section 17.5](../../guide/nettiller/17-design-guarantees.md#175-what-the-design-deliberately-does-not-do)).

**Enforced by** `TeardownTests`, which assert that no reader or closer thread is left after the closes; nothing
enforces or measures a per-process ceiling.

### 17.3 Engineering rules

#### Time comes from the TimeProvider, and nothing sleeps

`NetTiller.Core` and the protocol packages read the clock and wait only through an injected `TimeProvider`
(`TimeProvider.System` unless the application or a test supplies another), so a fake clock drives every deadline, settle
window, retry delay and expiry without real waiting. In the read engine and the drivers every wait is a
`WaitForDataAsync` for the time that is left; there is no `Task.Delay`, `Thread.Sleep`, `Stopwatch` or timer that
ignores the provider there, and a settle time is a window in which the engine keeps reading, not a pause. The workflow
step layer and the DTFx activity layer read the `TimeProvider` of their executor (`TimeProvider.System` unless the host
registers another) for the durations they report, so the `Duration` of every result and the duration metric follow a
fake clock like the deadlines do; neither layer reads a `Stopwatch`.

**Enforced by** `BannedApiScanTests.ScannedFolders_ShouldNotSleepOrReadTheSystemClock`, with a negative control for
every banned call. It scans `Core/Engine` and `Core/Drivers`, `Drivers` (the umbrella and the vendor packages), the four
governance packages, `Inventory`, `Management`, `Profiles`, `Resilience` and `Testing` (except `Testing/Contracts`, whose
scenarios time real implementations), all below `src/nettiller`, and every `Workflow/Steps` and `DTFx/Activities` folder
below it. Outside those folders the rule is kept by convention and by the tests that run on `ManualTimeProvider`
([section 13.2](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

#### A change that breaks the public surface of Core raises the contract

`CoreContract.Current` is the number that a package built outside this repository compares with the one it was built
for (`FeatureOperations.RequireContract`). A change that breaks the public surface of `NetTiller.Core` raises it, in the
same change as the new major version; an addition does not. It stays 1 for the whole 3.x line.

**Enforced by** `CoreContractTests.Current_IsOne`, which makes a change of the value a deliberate edit. That a change
breaks the surface is judged at review.

#### Nothing in the core or the protocols uses reflection

`NetTiller.Core`, the protocol and driver packages, `NetTiller.Profiles`, the governance packages, `NetTiller.Health`,
`NetTiller.Inventory`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, the `NetTiller.Management` packages,
`NetTiller.Testing` and the TextExtract engine discover and bind nothing at run time: no `System.Reflection`,
`Activator`, `ActivatorUtilities`, `Type.GetType`, `MakeGenericType`, `Assembly.Load`, `AssemblyLoadContext`, `dynamic`,
expression trees, member lookup by name or manifest-resource call (`GetManifestResourceStream`,
`GetManifestResourceNames`, `GetManifestResourceInfo`). The only exemption is a file on an allow-list, each entry with a
reason, for a file that exists and still needs it. The list
holds one entry, `Core/Parsing/EmbeddedTemplateSource.cs`, the one reader of embedded resources in the scanned
libraries: a vendor package passes its assembly to it to serve its templates and calls no resource API itself, and the
resource calls carry no trimming or native-AOT annotation.

**Enforced by** `ReflectionScanTests`, which scan the folders of those packages (`src/nettiller/Core`, `Drivers`,
`Governance/*`, `Health`, `Inventory`, `Leasing`, `Management`, `Profiles`, `Protocol`, `Resilience`, `Testing`, and
`src/foundation/TextExtract`) for code and for project-level global usings, with a negative control per construct, a
violating fixture for a vendor file that reads a resource, a test that the allow-list holds exactly that one entry and a
violating fixture for each rule of the list. The template package (`src/nettiller/Templates`) and the workflow and
Durable Task layers are not scanned.

#### The core and both transports are AOT-clean

`NetTiller.Core`, the transports, drivers, profiles, templates, health, inventory, resilience, lease, governance, testing,
configuration archive and compliance packages are marked `IsAotCompatible`, so the trim and AOT analyzers run in every
build of them; the Durable Task projects, `NetTiller.ContainerLab` and the workflow layers opt out. The native-AOT smoke
host references the core, both transports and further runtime packages, twelve NetTiller projects in all
([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host)), and nothing that is not meant to be AOT-clean.
Packages are compile-time references: no code is found by name or in a directory.

**Enforced by** the analyzers, the reflection scan above, `NetTillerAotSmokeRuleTests` (the references of the smoke host)
and the CI job `aot-smoke`, which publishes the host native and compares its output with the managed build
([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host), [section 15.8](../../guide/nettiller/15-known-limitations.md#158-native-aot-and-trimming)).

#### Metric tags are bounded

A metric of the Core client carries two tag keys at most, `device.type` and `outcome`; every value comes from a closed
set or a set bounded by shape and length, and a value outside its set maps to a fixed fallback, so a free string never
becomes a series. A host, a port, a user, a command, a credential domain and every session, instance or execution
identifier are never tags; the ones that identify a session are attributes of a span
([section 10](../../guide/nettiller/10a-instruments-and-logging.md#10-telemetry-and-logging)).

**Enforced by** `NetTillerTagSourceScanTests` (every tag and attribute key is a `NetTillerTelemetryNames` constant and
its value comes from the expression that bounds it), `NetTillerTagValuesTests`, `NetTillerMetricsTests`
(`Workload_WithHostileInput_StaysInsideTheTagAllowListAndTheValueSets`) and, for the instance and execution id keys in
every source file under `src/`, `TelemetryCardinalityRuleTests` in `test/architecture`.

#### Logs carry no device text

In `NetTiller.Core` every log message is a source-generated message with an explicit event id and name in the id block
of its assembly, none takes an exception (a failure is logged by its sanitized type), and a message at Information or
above carries bounded values only and no host, except the Warning of an abandoned close. Device output, commands,
prompts and credentials never appear in a message ([section 10.3](../../guide/nettiller/10a-instruments-and-logging.md#103-logging)).

**Enforced by** `NetTillerLogHygieneTests` (unique explicit ids, fixed templates, no exception parameter, no parameter
named like device text or a secret at Information or above, the endpoint exemption for the abandoned close only, and
no logging outside the generated messages).

#### Contracts are tested by shared scenario sets

A seam that several implementations satisfy is specified once, as a framework-neutral scenario set (a name, the clause
it checks and a delegate over a harness that the implementation supplies). The sets of the public seams ship in
`NetTiller.Testing`, so a package outside the repository can run them; those of the SSH channel provider, the session
write gate and the connection guard stay in `NetTiller.TestKit`, because they need its doubles. An implementation runs a
set through a thin xunit adapter with one test per scenario or as a theory over all scenarios, and shared test code
travels as a project reference, never as a linked source file. The SSH carrier shares scenarios in the same way: those
in `test/nettiller/Protocol/Ssh/Scenarios` run once against the in-process server and once against a real OpenSSH server
in the Docker tier. Which set runs where is listed under [contract suites](testing.md#contract-suites).

**Enforced by** `ContractSuiteGuardTests` (for the transport, SSH channel provider, capability provider and driver sets:
adapter and scenario names match one to one, names are unique, every scenario states its clause; for the files of all
sets: no test framework and no reflection), `StructuredParserContractGuardTests`,
`SessionTranscriptSinkContractGuardTests`, `LeaseCoordinatorContractGuardTests`, `LeaseStoreContractGuardTests`,
`SessionWriteGateContractGuardTests`, `ConnectionGuardContractGuardTests`, `FeatureVerbContractGuardTests` and
`PackageSeamContractGuardTests` for their sets, the `*ContractSuiteTests` classes, which run a set against
implementations that are broken on purpose, and `BuildSystemInvariantTests.TestProjects_ShouldLinkNoSourceFiles`. A new
set needs a guard or suite class of its own, because the checks of `ContractSuiteGuardTests` do not cover it.

#### Live labs are deployed alone and mount nothing

A lab that NetTiller code or a NetTiller test deploys publishes a Docker-assigned port and adds no bind mount, because
on a Docker engine that runs in a virtual machine a bind source that is missing turns into a private tmpfs; labs are
deployed one at a time under a machine-wide lock, and every CI job that selects the lab tier ends after a timeout
([shared labs and the deploy lock](../containerlab/integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)).

**Enforced by** `LabBindMountScanTests.NetTillerCodeAndTests_ShouldAddNoBindMountToALab` (it scans `src/nettiller` and
`test/nettiller`), `CiTimeoutTests.LabJobs_OfTheWorkflow_HaveATimeout` and `ContainerLabDeployLock`
(`ContainerLab.Testing`), whose behaviour `ContainerLabDeployLockTests` pins.
