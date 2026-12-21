# NetTiller — Testing your application

## 13. Testing

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.1 Running the tests

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.2 Test doubles (`NetTiller.TestKit` and `test/nettiller/Core/TestDoubles`)

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.3 Workflow step test doubles

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.4 The workflow replay harness (`test/nettiller/Workflow/Harness`)

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.5 Integration tests against a real SSH server

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.6 The standalone integration project (`test/nettiller/Integration/Standalone`)

Contributor material, moved to `docs/dev/nettiller/integration-tiers.md`.

### 13.7 The workflow integration project (`test/nettiller/Integration/Workflow`)

Contributor material, moved to `docs/dev/nettiller/integration-tiers.md`.

### 13.8 The native-AOT smoke host

Contributor material, moved to `docs/dev/nettiller/integration-tiers.md`.

### 13.9 The coverage gate

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.10 The public testing package (`NetTiller.Testing`)

`GoldBull.NetTiller.Testing` (`src/nettiller/Testing`) is the test support that an application, a driver package or a
protocol package adds to its own tests. It needs no test framework. It holds the replay and fake-device session
protocols, the recording and fault-injection decorators, the manual clock they run on, and the
contract scenario sets (`docs/dev/nettiller/testing.md`) of the public seams. Its namespaces are `GoldBull.NetTiller.Testing` (types and
verbs) and `GoldBull.NetTiller.Testing.Contracts` (scenario sets); the package adds both as global usings (`build/` and
`buildTransitive/` props).

- **Weight.** The project references `NetTiller.Core` and declares one package, the abstractions of dependency
  injection. It brings no test framework, no `NetTiller.TestKit`, no
  `NetTiller.Drivers`, no protocol package and no wire library (`Architecture.Tests` pins this).
- **Package contents.** The assembly and its XML documentation under `lib/net10.0`, the `build/` and `buildTransitive/`
  props with the global usings, and the licence.
- **Properties.** It is AOT-compatible and grants no `InternalsVisibleTo` to any assembly. The owner it records in the
  feature log is `GoldBull.NetTiller.Testing`.
- **Tests.** `NetTiller.Testing.Tests` ([section 13.14](#1314-using-the-testing-package-in-your-own-tests)).

| Verb | Called on | Effect |
|---|---|---|
| `UseReplayProtocol()` | `INetTillerBuilder` | Selects the protocol `replay` for the credential domain in place of the one it had, and registers the `ReplayRecordings` directory once per container ([section 13.11](#1311-recording-and-replaying-a-session)). |
| `UseFakeDeviceProtocol()` | `INetTillerBuilder` | Selects the protocol `fake` and registers the `InMemoryDevices` directory once per container ([section 13.12](#1312-the-in-memory-device)). |
| `AddRecording()` | the scope of `ConfigureDecorators` | Records the transport decorator `recording` and wraps every transport of the domain in a `RecordingTransport`. |
| `AddFaultInjection(FaultPlan)` | the scope of `ConfigureDecorators` | Records the transport decorator `fault-injection` and wraps every transport of the domain in a `FaultInjectingTransport` ([section 13.13](#1313-fault-injection)). |

| Public type | Role |
|---|---|
| `ManualTimeProvider` | The manual clock (section 13.2 of `docs/dev/nettiller/testing.md`). |
| `RecordingTransport`, `ReplayTransport`, `FaultInjectingTransport` | The transports behind the verbs; each can also be constructed directly. |
| `ReplayRecordings`, `ReplayMode`, `ReplayMismatchException`, `ReplayProtocol` | Which recording each host replays, how strictly, the failure of a write that differs, and the key and descriptor of the protocol. |
| `FaultPlan` | The immutable description of the faults. |
| `InMemoryChannelPair`, `InMemoryChannelProvider`, `ChannelFaultPlan` | Experimental in-memory channels for the neutral channel contract ([section 13.16](#1316-in-memory-channels-and-the-channel-contract)). |
| `InMemoryDevice`, `InMemoryDevices`, `InMemoryDeviceFault`, `FakeDeviceProtocol` | The in-memory device, the directory of devices by host, its two commit faults, and the key and descriptor of the protocol. |
| `TestProtocolBuilderExtensions`, `TransportDecoratorBuilderExtensions` | The four verbs above. |

Both protocols are described the same way: they log in in the transport (`TransportAuthenticated`), have the nominal
default port 22, need no user name and no secret, offer neither a file channel nor a connection without a shell (a file
transfer is refused before anything is opened), and are reported to telemetry as `replay` and `fake`. The driver that
serves a session is the one the client resolves for the device type of the call from the registry of the container, and
it accepts the protocol by login style like any other. The options, validators and capability providers of the protocol
that the domain had stay registered and are inert.

**The clock.** Replay, the fake device and fault injection need a `ManualTimeProvider` registered as the `TimeProvider`
of the container: they advance it while a session waits, so nothing sleeps. Another clock is refused at the first
connection with a fixed message. Recording alone works on any clock.

### 13.11 Recording and replaying a session

**Recording.** `ConfigureDecorators(d => d.AddRecording())` records the conversation of every session of the domain into
the `recordings` folder of `NetTillerOptions.SessionLogDirectory`, one NDJSON transcript per session, which
`TranscriptReader.ReadFilesAsync` reads back (the default size limits of the file sink apply: a long session spans
several files, and one that exceeds the limits is truncated or holds cut text, which replay refuses). A client call
that opens its own session (`SendCommandAsync`, `SendConfigAsync`) leaves one recording each. Text is masked with the
secrets of the connection at the moment it is recorded. When the masked text still holds a secret that the masker
recognizes (in practice a secret that overlaps the mask `********` itself), the write or read fails with
`DeviceUnsupportedException` (fixed message) and nothing of it is recorded or sent. A domain with `RedactCommandOutput`
on and a log directory is refused when its options are validated; a domain without a log directory is refused at its
first connection. The `recordings` folder is created at each connection: a folder that cannot be created fails the
connection with the I/O exception of the platform, before anything is opened, so a session never runs without its
recording for that reason. A write that was sent is recorded even when its token is canceled afterwards.

Decorators wrap in the order they are added, the first outermost: `AddRecording().AddFaultInjection(faults)` records what
the faults left to the session, the reverse order records the conversation of the device before the faults.

Limits of recording:

- Only the secrets of the connection are masked: the password, private key and passphrase of the request and of the
  options, the enable secret of the options and the values of the secrets contributors of the domain. Any other secret
  that the device prints (a password hash, an SNMP community, a key in a configuration listing) is recorded as printed;
  the redaction rules, `RedactConfigSecrets` and `SecretLinePatterns` do not apply to a recording.
- A recorded transport offers the transport, abort and connection-details interfaces only. The capabilities that a
  protocol package reaches through an interface of its own transport (the exec and SFTP channels of the SSH package) are
  not offered while the domain is recorded, although the descriptor of SSH still advertises a file channel.
- The enable secret of a credential that belongs to one target is recorded as it was typed. A secret of fewer than three
  characters is never masked, and one of three to seven characters inside a longer word can survive; neither is refused.
- A write is masked on its own, while reads are masked as one stream: a secret that raw writes split over two calls is
  recorded in clear. The engine types a secret in one write.
- A `UseSessionFactory` call after the verb replaces the registration that records. A session factory selected before the
  verb cannot be wrapped; the verb records a problem on the seam instead. A keyed domain that shares the factory of the
  default domain is recorded by the decorator of the default domain; the verb on such a domain itself, like a host factory
  that builds its own transports, fails the creation of the session factory (`InvalidOperationException`).

**Replaying.** `UseReplayProtocol()` serves a session from a recording instead of a device. The verb takes no recording:
set one per host on the directory of the built container, `ReplayRecordings.Set(host, recording, mode)` (hosts compare
without regard to case; setting is thread-safe). Every connection replays from the start. A host without a recording is
refused at the connection. Only the interactive channel is replayed; for typed messages see
[section 13.18](#1318-replaying-typed-messages).

| `ReplayMode` | A write matches when |
|---|---|
| `Strict` | It is the recorded text, in the recorded order, character for character. |
| `Tolerant` | It is the recorded text in order, ignoring line endings (CR LF, LF, CR), `ESC [` sequences (also when cut across calls), the length of runs of spaces and tabs, and spaces at the start and end of a line. |
| `Fuzzy` | Each recorded line, compared as in `Tolerant`, is a regular expression that must match a whole line the session writes, in any order. A line gets the reads of the first unused recorded line that matches it, and the reads of the last matching one once every line that matches it is used. The secret mask in a recorded line is matched literally. |

The comparison runs on the written text as one stream, so how it is cut into calls does not matter (secrets excepted).

- **Timing.** Reads recorded before the first write become readable at their offset. A read that follows a write becomes
  readable at the recorded distance from that write (a read recorded at or before its write is due at once), and reads
  are delivered in the order of their due times. A wait moves the manual clock to the next due read, or by its whole
  timeout. A wait that nothing ends trips a fuse six hours of clock time after the transport was created
  (`InvalidOperationException`). Recorded `close` and `error` entries are not replayed (replay passes over them, and
  only an entry after a `close` is refused); use `Close()` to make the replayed device hang up, and `Emit`, `EmitAfter`
  and `Writes` for the rest of the device side.
- **Mismatch.** A write the recording does not expect throws `ReplayMismatchException` (a `NetTillerException`), and every
  later write throws the same one. Its message is a masked diff: lines are masked with the secrets of the connection and
  the configuration rules of `SecretMasker.MaskConfig` before they are cut to 100 characters (a secret that neither
  recognizes, such as the enable secret of one target's credential, is shown). A secret that the session writes in two
  calls is masked in neither and is therefore a mismatch.
- **Refused when set** (`InvalidDataException`, fixed message): a transcript that is not of a command-line session, a
  truncated or empty one, one that holds text that was cut, entries after the close, an entry whose time is negative or
  beyond 24 hours and, in `Fuzzy` mode, a line that is not a regular expression.

`ReplayTransport` also runs the transport contract suite (`ReplayTransportContractTests`, a fuzzy recording that accepts
any line): it declares no real-time waiting, no binary input, no abort, no stalled peer and no concurrent use, so 28 of
the 39 scenarios run and 11 are reported as not applicable.

### 13.12 The in-memory device

`UseFakeDeviceProtocol()` connects sessions to an `InMemoryDevice`, a model of a device's configuration.
`provider.GetRequiredService<InMemoryDevices>().For(host)` returns the one device of a host (case-insensitive,
thread-safe, shared by all credential domains), before a call to set a fault and after it to inspect what happened.

The configuration belongs to the device, not to a connection; the configuration mode belongs to the connection.

| State | Meaning |
|---|---|
| `Running`, `Candidate` | The configuration in force, and the lines staged in configuration mode (shared by every connection). A commit appends the candidate to the running configuration. |
| `Startup` | What `save` persisted; `Reload()` puts it back in force, so unsaved changes are lost. |
| `AwaitsConfirmation` | A `commit confirmed N` is waiting; the device rolls it back after N minutes of the manual clock unless another `commit` confirms it. |
| `Rejected`, `Commits`, `Rollbacks`, `Saves`, `Ports` | The refused lines, the counts, and the port of each connection. |

The device speaks one fixed command language, whatever platform the session names: the prompt is `name>`, `configure`
(exactly) enters configuration mode with the prompt `name(cfg)#`, and in that mode:

| Line | Effect |
|---|---|
| `commit` | Applies the candidate (`commit complete`). |
| `commit check` | Answers `check ok`; changes nothing and is never faulted. |
| `commit confirmed N` | A commit that is rolled back after N minutes unless confirmed. Any other `commit` option is an error. |
| `rollback` | Restores the configuration before the last commit that was not yet rolled back. |
| `save`, `diff`, `discard` | Persists the running configuration; prints the candidate; empties it. |
| `exit`, `end` / `exit discard` | Leaves configuration mode, keeping / emptying the candidate. |
| a line starting with `bad ` | Refused with `% Error: rejected`. |
| any other line | Staged. |

Every command is echoed. Outside configuration mode, every line but `configure` is only echoed.

`InMemoryDevice.Fault` makes the device close every connection when a commit arrives: `DropBeforeCommit` (nothing was
applied) or `DropAfterCommit` (applied, never answered). The client sees the same `DeviceCommitOutcomeUnknownException`
for both; the device shows the difference.

The package ships no driver or platform description for this language, and the transport factory of the protocol reads
none: a host registers a platform of that shape for the device type its calls name (a `DriverDefinition` whose commit
commands, config mode and error pattern match the table; [section 13.14](#1314-using-the-testing-package-in-your-own-tests)).

### 13.13 Fault injection

`ConfigureDecorators(d => d.AddFaultInjection(faults))` puts a `FaultPlan` between the sessions of a domain and their
protocol (any protocol). A plan is immutable and built by chaining from `FaultPlan.Empty`.

| Fault | Effect |
|---|---|
| `DropBefore(line)` | The connection drops when the session writes the line; the device never receives it. |
| `DropAfter(line)` | The device receives the line, then the connection drops before the answer is read. |
| `Delay(line, delay)` | The answer is released later on the manual clock. |
| `FloodGarbage(line, characters)`, `FloodAnsi(line, characters)` | The answer is replaced by a flood of garbage or of escape sequences that never ends in a prompt. |
| `SplitPrompt(line, tail, gap)` | The last `tail` characters of the answer arrive after a gap. |
| `ExpirePassword()` / `ExpirePassword(output)` | The shell asks for a new password in place of its banner and prompt. |

- A fault belongs to one exact written line, compared ordinally without its line ending (`commit` and
  `commit confirmed 5` differ). The first fault added for a line wins, and faults apply to every connection of the domain.
- A delay and a gap are longer than zero and at most 365 days; a longer one is refused when the fault is added.
- A fault changes the text that is readable when the write returns. A carrier that makes its answer readable later gets
  no delay, split or flood (drops and the expired password still apply).
- A faulted transport offers the transport, abort and connection-details interfaces only, so the exec and SFTP channels
  of the SSH package are not offered while a domain is faulted. One reader and one writer may overlap; a lock guards the
  held text.

How the engine reacts (`FaultInjectingTransportTests`):

| Situation | Result |
|---|---|
| Drop after the commit line | `DeviceCommitOutcomeUnknownException`, not retriable, impact `Unknown`; the session is poisoned. |
| Drop before the commit line | `DeviceConnectionException`, not retriable; the device never saw the commit, which the session cannot know. |
| Delay beyond the echo wait | `DeviceReadTimeoutException`. A delay holds the echo too, so the wait that ends is the echo wait (the read timeout, capped at 10 s); on a commit line the result is an unknown commit outcome. |
| Split whose gap is beyond the read timeout or commit wait | The echo arrives at once, so the whole read timeout or commit wait passes (on a commit, an unknown outcome). |
| Split of a prompt that the read takes as unfinished | Assembled when the next piece comes within 250 ms; the read does not wait longer for it. |
| Flood of garbage or escape sequences | `DeviceOutputLimitExceededException`; on a commit line, an unknown commit outcome that wraps it. The size is counted after line-feed normalization. |
| Expired password | `DeviceAuthenticationException` at the open; nothing is typed in answer. |

### 13.14 Using the testing package in your own tests

A test that records and replays needs a `ManualTimeProvider` as the container's `TimeProvider`, one of the two protocol
verbs, a driver for the dialect it talks, a `SessionLogDirectory` for recording, and `ReplayRecordings.Set` for replay.
`LabDriver` below stands for the test's own driver of the [in-memory device's language](#1312-the-in-memory-device):

```csharp
services.AddSingleton<TimeProvider>(new ManualTimeProvider());
services.AddNetTiller(options => options.SessionLogDirectory = directory)       // absolute path
    .ConfigureDrivers(drivers => drivers
        .AddDefaultDrivers()                                                   // NetTiller.Drivers
        .Add("My.Tests", new DriverDefinition("Lab", LabDriver.Describe(), platform => new LabDriver(platform))))
    .UseFakeDeviceProtocol()
    .ConfigureDecorators(decorators => decorators.AddRecording());
// Replay instead: .UseReplayProtocol(), then
// provider.GetRequiredService<ReplayRecordings>().Set(host, recording, ReplayMode.Tolerant);
```

`NetTiller.Testing.Tests` (`test/nettiller/Testing`) references `NetTiller.Testing`, `NetTiller.TestKit` and, for tests only,
`NetTiller.Leasing.InMemory`. Besides the tests of the package (clock, recording transport and `AddRecording` at unit and
container level, replay, fake device, fault injection, the scenario sets and
`PublicInMemoryLeaseStoreContractTests`), it has two folders:

- `Consumer/` (namespace `GoldBull.NetTiller.Testing.Consumer`; run with `--filter-namespace "*Consumer*"`): samples
  written as a project outside the repository would write them. They record a session on the in-memory device (also with a
  password masked), replay it in all three modes (also in another order and with fewer or more lines), confirm a commit
  whose deadline is read from the recording and see it rolled back at the deadline and not before, read the driver
  registry of the host, and show the fixed refusals of a host with no recording, no manual clock or no log directory.
  `ConsumerSourceGuardTests` scans every sample file (comments removed) for names a consumer would not have (`TestKit`,
  `InternalsVisibleTo`, the types and static methods of the TestKit and of the enclosing test namespace), and checks that
  no referenced GoldBull package grants internals to the test project.
- `Chaos/`: deterministic provocations of the races named by the engine invariants
  (section 17.1 of `docs/dev/nettiller/design-rules.md`), through the public surface, on the manual clock.

### 13.15 Vendor test projects and the aggregate checks

Contributor material, moved to `docs/dev/nettiller/testing.md`.

### 13.16 In-memory channels and the channel contract

🧪 A package that talks over `IDeviceChannelProvider`
([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)) is tested without a device
and without a network. These types are experimental, like the contract: opt in with `GBNP0005`.

| Type | What it does |
|---|---|
| `InMemoryChannelPair` | One channel with both ends: `Channel` for the code under test, `ServerStream` and `ServerErrorStream` for the test. `Exit` ends a command and `LoseConnection` drops the connection. |
| `InMemoryChannelProvider` | An `IDeviceChannelProvider` that hands each request and its pair to a callback, which plays the server. It holds the channel budget, counts `BytesSent` and has `LoseConnection`. |
| `ChannelFaultPlan` | Faults in what the server writes: `DropMessage`, `DelayMessage`, `CloseMidMessage`, `Truncate` and `CorruptFraming`. A message is one write, or ends at the delimiter given to `Delimited`. |

```csharp
InMemoryChannelProvider provider = new((request, pair) => pair.ServerStream.Write("ok\n"u8))
{
    Faults = ChannelFaultPlan.Empty.DropMessage(1),
};
```

A package that provides the contract itself runs `DeviceChannelProviderContractScenarios.All`
(`GoldBull.NetTiller.Testing.Contracts`) with its test framework. Each scenario takes a fresh
`IDeviceChannelProviderContractHarness`, which supplies the provider, the bytes that reached the network, a request for a
given behaviour of the remote end and a way to lose the connection. The harness also states what the provider cannot do,
such as half-closing a forwarded connection. A scenario that cannot run throws `ContractNotApplicableException`.

### 13.17 The endpoint contract suite

🧪 A protocol package for the [device operation runner](04e-sessions-leases-and-filters.md#endpoint-leases) proves that
its operations are governed like command-line calls with `EndpointContractScenarios.All`
(`GoldBull.NetTiller.Testing.Contracts`). The harness is experimental (`GBNP0003`). `NetTiller.Protocol.RestConf` runs
the set in its own tests, with a harness that is written for its internal descriptor: the scenarios that cannot apply to it
are skipped with their reason, and a test pins which they are.

Run each scenario with your test framework and give it a fresh `IEndpointContractHarness`. The harness supplies the
runners (the normal one, one that fails closed, one without an approval hook and one that redacts command output), the specs and work of a read, a write
and a control operation, a request for a host, and ways to lose the leases or fail the lease store. It says in
`EndpointContractCapabilities` what it cannot do, and a scenario that cannot run throws
`ContractNotApplicableException`. Register `RecordingSinks.Transcripts` in the host of each runner for the transcript
scenarios, or set `RecordsTranscripts` to `false`.

Three members are `null` unless the harness builds them, and their scenarios are then reported as not applicable:
`RunnerWithResilience` (the circuit breaker and the lockout guard), `PolicyDenyingWrites` (the policy engine with a rule
that denies writes) and `RunnerWithDenyLists` (the deny lists, with the name of the control operation declared as
dangerous).

| Double | What it does |
|---|---|
| `RecordingSinks` | Stands for the audit and transcript sinks, the logger, the span and meter listeners, the command policy, the approval hook, the write gate and the connection guard. It records every call and can be told to refuse or throw. |
| `LoopbackDeviceBase` | The base of a test device. It counts the connections, requests and bytes, so that a test can assert that nothing was sent. |
| `InMemoryEndpointDevice` | A message device whose replies (`Reply`), faults (`Fail`) and delays you script. Delays run on the `TimeProvider` that you give it. |

### 13.18 Replaying typed messages

🧪 `ReplayMessageTransport` answers the typed messages of an endpoint protocol from a transcript. It is experimental
(`GBNP0003`). `NetTiller.Protocol.RestConf` records transcripts that it reads, and its own tests replay them to the same
statuses, entity tags and bodies. That replay is a technique of the package's tests: its exchange is internal, so a host
cannot serve a RESTCONF client from a recording, and a test of yours uses a stand-in HTTPS server behind the client
([section 19.11](19-restconf.md#1911-transcripts-redaction-and-replay)).

`RecordingMessageExchange` wraps the delegate that exchanges one message with the device and records each request and reply
in the transcript of the operation; the protocol needs payload redaction, or the bodies are withheld and cannot be
replayed. `ReplayMessageTransport.FromTranscriptAsync` then reads the transcript of one session, of at most 16 MiB, and
`ReplyAsync` answers a request with a recorded exchange of the same operation and matching content, preferring the one with
the same correlation, and uses each exchange once. It refuses a truncated recording and one with a cut or withheld body.
Give it the `SecretMasker` of the recording session, when there is one, so that a secret in a request
matches its masked form.

| `ReplayMode` | A request that the recording does not hold |
|---|---|
| `Strict` | Fails with `ReplayMismatchException` |
| `Tolerant` | Is answered with the only unused exchange of the operation, and the difference is listed in `Mismatches`; it fails when several are left or none |

`CanonicalPayloadMatcher`, the default `IPayloadMatcher`, ignores white space around text, the order of attributes and
properties, masked values and the values of `message-id`, `id`, `timestamp` and `time`. Pass it other names, or none.

```csharp
#pragma warning disable GBNP0003
await using FileStream recording = File.OpenRead("session.jsonl");
ReplayMessageTransport replay = await ReplayMessageTransport.FromTranscriptAsync(recording, ReplayMode.Strict);
OperationPayload reply = await replay.ReplyAsync(
    "interface.get", "1", new OperationPayload(PayloadFormat.Json, "{\"name\":\"eth0\"}"), CancellationToken.None);
#pragma warning restore GBNP0003
```
