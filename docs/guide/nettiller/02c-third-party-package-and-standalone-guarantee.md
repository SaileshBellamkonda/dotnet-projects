# NetTiller — Projects and packages: a third-party package, profiles and the standalone guarantee

#### A third-party package: the sample

`samples/NetTiller/ThirdPartyExtension`
is a set of verbs written the way a package outside this repository writes them, to prove that the public surface of the
product is enough for the seams it shows and to show the shape. It references `NetTiller.Core`, `NetTiller.Profiles` and
`NetTiller.Templates.TextExtract` (the core and the two packages whose seams it uses) and nothing else, declares no package
(the architecture suite pins both), grants no `InternalsVisibleTo`, and is a library that is not packed. It adds a
transport named `sample` that connects to an in-memory `LoopbackDevice` (no socket) and a platform `loopback`, so its
device type is `loopback`. The platform lists no protocol: it accepts the login style of the transport
(`TransportAuthenticated`, the default of `AcceptedLogins`). The descriptor of the transport declares no default port, so
a request still needs a port from 1 to 65535 (a call without one is refused with the fixed text of the port rule), and
the sample is shaped like a TCP service and not like a serial line. The samples that add workflow steps and Durable Task
activities on top of it are described in [section 18](18-satellite-authoring.md#18-satellite-authoring-guide).

Every record that a verb of the sample writes itself carries one owner, `SampleNames.OWNER` (`GoldBull.NetTiller.Sample`,
the full name of the assembly; a test compares it with the assembly name). The records of the secret decoders, of the
write gate and of the connection guard are written by the verbs of the core that those verbs call, so they carry the
owner of the core (`GoldBull.NetTiller.Core`) and a key made of the kind of the item and the name of its type
(`session-write-gate.LoopbackWriteGate`, `connection-guard.LoopbackConnectionGuard`, on the `governance` seam). The verbs
sit on the root builder (`SampleBuilderExtensions`) and on two scope builders (`SampleScopeBuilderExtensions`), and
`AddSample(...)` does nothing but call the others, in this order: the protocol, the driver, the templates, the
configuration rules, the transcript sink, the governance verbs (audit sink, approval hook, command policy, write gate,
connection guard), the inventory source and the decoders. A host that wants part of the sample calls the verbs it wants:

| Verb | Registers | Seam of the table |
|---|---|---|
| `UseSampleProtocol(device)` | `UseCustomProtocol(OWNER, SampleTransportFactory.Descriptor, new SampleTransportFactory(device))`. The descriptor needs no user name and no secret (the loopback device has no login), authenticates in the transport, keeps the defaults of carrying a file channel and a connection without a shell, declares no default port and reports `other` to the telemetry. A domain has one session protocol, so a second call, for example with another device, replaces the first and the catalog shows the replacement as information. | Session protocol |
| `AddSampleDriver()` | In one `ConfigureDrivers` callback: `Add(OWNER, new DriverDefinition("Sample", SamplePlatform.Descriptor, factory))` and `AddFileTransferCommandSet(new LoopbackFileTransferCommandSet())`. The descriptor of the platform names the command set (`FileTransferPlatform = "loopback"`), names the command that shows the configuration (`Retrieval`) and carries a `PortStateProfile` that it attaches with `WithExtension`, because the sample owns the descriptor; a package that adds a profile to a platform it does not own calls `AddPortStateProfile`. | Driver, file-transfer command set, platform extension |
| `AddSampleTemplates()` | `AddTemplateProvider(provider)` for `show version`: a `TemplateLibrary` built from a catalog and a template held in strings. The host must also call `UseTextExtractTemplates`, which no verb of the sample calls, because a later call replaces the sources of an earlier one; without it the options validation fails and says that the template engine is required. | Template provider |
| `AddSampleConfigRules()` | `AddVolatileLineRule(...)` for the clock comment the loopback device prints, limited to the device type `loopback` (a rule without a device type would change the hash of every platform of the host), and `AddSecretLineRule(...)` for the token line, whose pattern names the loopback device because secret rules apply to every device type. | Configuration line rules |
| `AddSampleInventorySource()` | `AddInventorySource<LoopbackInventorySource>()`, which lists the one loopback device. | Inventory source |
| `AddSampleEnvironmentSecrets(decoder)`, `AddSampleFileSecrets(decoder)` | `AddSecretDecoder(decoder)` for an `EnvironmentSecretDecoder` (`env`) always, and for a `FileSecretDecoder` (`file`) only when the host gives one: what a decoder may read is the host's decision, so there is no default directory. The decoders are registered as instances, so the same instances given to a second credential domain are registered again by reference and under that domain's key, and no domain holds two decoders for a scheme. The environment is read through the `Func<string, string?>` that the constructor of the decoder takes (the environment of the process by default) so that a test never touches the real one. | Secret decoder |
| `AddSampleTranscriptSink(sink)` on `IObservabilityBuilder` | A `RecordingTranscriptSink` that keeps the sessions in memory. A sink of the default builder is shared by every domain, one of a keyed builder serves that domain only. | Transcript sink |
| `AddSampleAuditSink(sink)` on `IGovernanceBuilder` | A `RecordingAuditSink`. | Audit sink |
| `AddSampleApprovalHook(hook)` on `IGovernanceBuilder` | A `RecordingApprovalHook` that allows everything and records the kinds it was asked about. | Approval hook |
| `AddSampleCommandPolicy()` on `IGovernanceBuilder` | A policy that refuses the command the loopback device does not support (`reload`) before anything is sent. | Command policy |
| `AddSampleWriteGate()` on `IGovernanceBuilder` | `AddSessionWriteGate<LoopbackWriteGate>()`. The gate refuses the text of a dangerous command (`reload`, `erase`, `format`, `delete` and `write erase`, by the first word of a line, ignoring case) on every session of every credential domain, so it also covers what the policy cannot: the commands a caller sends on a session it holds. It answers with the reason code `sample.dangerous-command` and never with the text. | Session write gate |
| `AddSampleConnectionGuard()` on `IGovernanceBuilder` | `AddConnectionGuard<LoopbackConnectionGuard>()`. The guard counts, for each device and credential domain, the attempts that ended with a refusal of the credentials by the device (`IsDeviceRefusal`), for the credentials the attempts used (their fingerprint); after three in a row it refuses further attempts as locked out (`sample.too-many-refusals`, `ConnectionRefusal.LockedOut`). A connection clears the count of its credentials; other credentials have a count of their own, so they are not locked and the lock of the old ones stays; `Reset(identity, credentialDomain)` clears every count of a device by hand. It keeps no clock, so a guard for production adds a cooldown. | Connection guard |

A template provider has no seam of its own yet, so `AddSampleTemplates` records on `structured-parser`, the seam whose
chain the templates feed, under the key `SampleNames.TEMPLATES_KEY`; a host that reads the catalog finds the provider
there.

A verb claims its item once (calling it again changes nothing and records nothing) and records itself with the public
helper `RecordFeature`, except the verbs that call a verb of the core, which records the item itself: the secret
decoders, the write gate and the connection guard. A new package can instead write its verbs on `FeatureOperations` with
an owner of its own, which decides what a call means and writes the record and the finding
([Builders and scopes](02a-layering-and-feature-model.md#builders-and-scopes)). An item of the whole container that is added from the builder of a
credential domain applies to every domain and says so as information. The sinks and the hook are passed in and owned by
the caller (`AddSample` creates new ones when none is given), the way `Device` is, so that a test reads back what the
client did; the gate and the guard take no argument and are registered by their type, so they are one item of the
container however many domains call the verb. The sample supplies no lease coordinator (it replaces the one of the whole
container, which is for the host to choose), no state source (the contract carries a name and nothing reads more), no
capability provider, and no operation filter, credential provider or parser, which would repeat what the rows above show.

| Piece | What it shows |
|---|---|
| `SampleBuilderExtensions`, `SampleScopeBuilderExtensions`, `SampleNames` | The verbs listed above and the constants (the owner, the device type, the keys of the items). A host calls `AddSample(...)` or the verbs one by one, and calls `UseTextExtractTemplates`. |
| `SampleTransportFactory` | An `IDeviceTransportFactory`, with the `TransportDescriptor` of the sample transport (`Descriptor`), that refuses, before it connects, what the transport cannot serve: a connection without a shell (`DeviceUnsupportedException`) and an invalid request such as a port outside 1 to 65535 (`ArgumentException`), both with fixed text that quotes no value. |
| `SampleTransport` | An `IDeviceTransport` and `IAbortableTransport` built on the public primitives: a `TransportInbox` for the bounded, ordered text, a `BoundedCloser` that runs a `DisposalSequence` to release the connection for at most the close limit, a write gate, a `DeviceConnectionException` for a write after a close, and a `DisposeAsync` that every caller shares. |
| `SampleDriver`, `SamplePlatform` | A platform description (a prompt that ends in `#`, `>`, `$` or `%`, no modes, no setup, `exit` to log out, the retrieval command, the name of the command set and the port-state profile) and a driver that overrides `PrepareAsync` to show how a driver in another assembly uses `RunSetupAsync` and `RequireComplete`. |
| `LoopbackFileTransferCommandSet` | The smallest `FileTransferCommandSet`: one file system, `mem:`, and a rule that no path climbs out of it. It judges a request before anything is opened; it moves no bytes, because the loopback transport provides no file channel. |
| `LoopbackTemplates` | An `ITextExtractTemplateProvider` that delegates to a `TemplateLibrary` held in memory. |
| `RecordingTranscriptSink`, `RecordedTranscript`, `RecordingAuditSink`, `RecordingApprovalHook` | The smallest implementations of the three contracts, public so that a test reads them. |
| `LoopbackWriteGate` | An `ISessionWriteGate` over a list of dangerous commands. It keeps no state, answers at once, reads each line of each pending write (a raw write can hold several), and refuses with a fixed reason code. A gate judges text and is not authorization: a device accepts abbreviations that a list of written forms does not hold. |
| `LoopbackConnectionGuard` | An `IConnectionGuard` that locks a device out after repeated refusals of the same credentials by the device. State is a table guarded by a lock, bounded at 1024 entries (past that a refusal is not counted, which is the guard failing open rather than growing without limit); the calls never wait. |
| `LoopbackInventorySource` | An `IDeviceInventorySource` with one entry. |
| `EnvironmentSecretDecoder`, `FileSecretDecoder` | Two `ISecretDecoder`s, samples and not a recommendation: what a decoder may read is the host's decision. The first reads the variables whose name starts with a prefix, the second the files of one directory by name ([Secret references](01-standalone-use.md#secret-references)). Both are sealed and thread-safe, keep no value, and never put a reference or a value in a log or an exception message. `FileSecretDecoder` refuses a symbolic link with a check of the link (`FileSystemInfo.LinkTarget`) that a link swapped in between the check and the read defeats; a host that cannot accept that reads files another way. |
| `LoopbackDevice` | The device: a shell that echoes each line, prints the output scripted with `Respond(command, output)` and the prompt, and ends the connection on `exit`; or, made with a `null` prompt, a raw wire driven with `Send`, `Close`, `Drop` and `StopReading` (a device that stops reading fills a window of `WINDOW_WRITES` writes, after which the next write waits). `Commands`, `Received` and `OpenConnections` let a test see what the transport did. |

```csharp
LoopbackDevice device = new();
device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days");

services.AddNetTiller()
    .UseTextExtractTemplates(static _ => { })   // the template engine the provider of the sample joins: the host's call
    .AddSample(device);                          // selecting the sample protocol is the consent to use it

CommandResult result = await client.SendCommandAsync(
    new DeviceTarget("loopback.example.com", Port: 4000, DeviceType: SampleNames.DEVICE_TYPE), "show version",
    new CommandOptions { ParseOutput = true });          // result.Parsed: version = "1.0", uptime = "3 days"
```

The tests are `test/nettiller/Samples/NetTiller.Sample.Tests/NetTiller.Sample.Tests.csproj`,
which references the sample and `NetTiller.TestKit` only, and has two halves.

- **The contract suites.** `SampleTransportContractTests` derives the transport contract
  (section 13.2 of `docs/dev/nettiller/testing.md`) and runs every scenario; none is
  skipped, because the harness clears no capability. `SampleFeatureVerbContractTests` runs feature-verb scenarios by name
  ([below](#checking-a-feature-verb)) against the protocol verb, the governance verbs, the transcript sink and the
  inventory source, the scenarios of the container seams (the actor provider of the core, the write gate and the guard)
  and the scope-opener scenario; the scenario about `Update` is not run, because the sample offers no such verb, and the
  log-block scenario is not applicable. `SampleTranscriptSinkContractTests` derives the transcript sink contract for
  `RecordingTranscriptSink`; the failing-store scenario is skipped, because memory cannot fail that way.
  `SampleWriteGateContractTests` derives the write gate contract for `LoopbackWriteGate` ([section
  4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)); the gate has nothing that can fail, so that
  scenario is skipped. `SampleConnectionGuardContractTests` derives the connection guard contract for
  `LoopbackConnectionGuard` ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)).
  `SampleSeamContractTests` runs the suites of the
  audit sink, approval hook, command policy, secret decoders and inventory source.
- **The effect of every seam, through the client or the registry a host reads.** `SampleDriverSeamTests` (the port-state
  profile, the command set, a transfer refused before anything is opened and one that ends at the transport, the
  retrieval command), `SampleTemplateSeamTests` (the record of `show version`, a keyed domain, and the failure of the
  client without `UseTextExtractTemplates`), `SampleConfigRuleSeamTests` (two reads that differ only in the clock line
  have one hash, the token is masked), `SampleSinkSeamTests`, `SampleGovernanceSeamTests` (the kinds the hook was asked
  about, `reload` refused by the policy before a connection, one audit event, `Denied` with the reason code
  `policy.denied`), `SampleWriteGateSeamTests`, `SampleConnectionGuardSeamTests`, `SampleInventorySeamTests` and
  `SampleSecretSeamTests` (`env` always and `file` only with a directory, a password given as `secret:env:<NAME>` or
  `secret:file:<name>` that reaches the transport factory decoded, a decoded value that the transcript never holds).
  `LoginStyleMatchingTests` shows that a shipped platform accepts a protocol the library never heard of by its login
  style, and `SampleClientEndToEndTests` runs commands through the real client with no option set. The decoders, the gate,
  the guard, the factory, the transport, the device and the verbs (`SampleVerbTests`, `SampleFeatureCatalogTests`) are
  also tested on their own.

#### Checking a feature verb

`NetTiller.Testing` holds the feature-verb contract suite, `FeatureVerbContractScenarios` (namespace
`GoldBull.NetTiller.Testing.Contracts`): framework-neutral lists of named scenarios that use no reflection and no
`InternalsVisibleTo`, so a package outside this repository runs them from the package. The test kit of the repository
adds the xunit adapter `FeatureVerbContractTests` (namespace `GoldBull.NetTiller.TestKit.Adapters`, not packaged), with one
test per scenario, named like it. A package derives a test class and gives it a harness that lists its verbs by seam;
every scenario then builds service collections of its own and reads only the public catalog (and the service collection,
for the probes of a set):

```csharp
internal sealed class ContosoFeatureVerbHarness : IFeatureVerbContractHarness
{
    public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
    [
        new()
        {
            Seam = FeatureSeams.GOVERNANCE,
            Scope = FeatureScope.Container,
            Keys = ["contoso-audit", "contoso-approval"],              // two different items the verbs accept
            Add = static (builder, key) => builder.ConfigureGovernance(scope => scope.AddContosoItem(key)),
            Remove = static (builder, key) => builder.ConfigureGovernance(scope => scope.RemoveContosoItem(key)),
            Update = static (builder, key) => builder.ConfigureGovernance(scope => scope.UpdateContosoItem(key)),
        },
    ];

    public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

    public FeatureCatalog ReadCatalog(IServiceCollection services) => services.BuildServiceProvider().GetRequiredService<FeatureCatalog>();
}

public sealed class ContosoFeatureVerbContractTests : FeatureVerbContractTests
{
    protected override IFeatureVerbContractHarness CreateHarness() => new ContosoFeatureVerbHarness();
}
```

A package outside this repository has no adapter: it writes one test per scenario that calls
`FeatureVerbContractScenarios.Find(name).RunAsync(harness, cancellationToken)` and treats a
`ContractNotApplicableException` as skipped.

A `FeatureVerbSet` names the seam, the scope of the records (`Domain` or `Container`), at least two keys, and the verbs
the package supplies on that seam. A delegate takes the root builder and a key, so it opens the scope builder where the
verb lives; a verb left `null` is not tested.

| Member | Meaning |
|---|---|
| `Seam`, `Scope`, `Keys` (required) | The seam id, the scope of every record, and the keys of two different items. |
| `Use`, `Add`, `Remove`, `Update` | The verbs. `Use` belongs to an exclusive seam, `Add` and `Remove` to a keyed, multiple or ordered one (the suite checks the kind of the seam); `Update` changes an item in force. |
| `Owns` | A probe of the service collection (services, key, domain). With it the suite also checks what a verb registers and drops; without it, the catalog only. |
| `AddOverload`, `Owner` | The second route of `Add` (for example the instance overload) and the owner that every record and finding of the set carries. Optional. |
| `Configure` | The call that opens the scope builder of the seam with a callback that does nothing. Optional. |
| `LogBlock`, `LogEventIds` | The block of log event ids that the package reserves and the ids of its log methods. Optional. |

The adapter runs the six scenarios of `FeatureVerbContractScenarios.All`:

| Scenario | What it checks |
|---|---|
| `Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned` | A second selection replaces the first: only the new one is in force, the history keeps both, and (with `Owns`) the registrations of the first are gone. |
| `Add_TheSameItemTwice_ChangesNothingTheSecondTime` | An item added again by the same package to the same builder changes nothing in force, adds no registration and no record. |
| `Remove_OfAnAbsentItem_RecordsInformationNotAProblem` | Removing an item that was never added leaves nothing in force and records information, not a problem. |
| `Update_OfAnAbsentItem_RecordsAProblem` | Updating an item that was never added puts nothing in force and records a problem, because a verb that was called must not do nothing without saying so. |
| `Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone` | A selection in one credential domain does not displace the selection of another, and a second selection in a domain replaces only that domain's. |
| `ContainerVerb_FromAKeyedBuilder_RecordsInformation` | A verb of the whole container called on the builder of a credential domain records information ("applies to every domain") and its effect is in force. |

The class is partial and has further lists that the adapter does not run. A test class runs them by name with
`FeatureVerbContractScenarios.Find`, which searches every list:

| List | Scenarios | For sets that |
|---|---|---|
| `ContainerSeams` | `Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation`, `Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem`, `Add_TheSameItemThroughItsOtherOverload_ChangesNothing`, `Add_TwoItems_AreInForceInTheOrderTheyWereAdded`, `Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers`, `Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding` | cover seams of the whole container (`AddOverload` and `Owner` for the scenarios that need them) |
| `PackageSeams` | `LogBlock_OfAPackage_IsFreeAndHoldsTheEventIdsOfThePackage` | state `LogBlock` |
| `ScopeOpeners` | `Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged` | state `Configure` |
| `DomainItems` | `Add_AndRemove_InOneDomain_LeaveTheDefaultAndTheOtherDomainsAlone` | have `Add` and `Remove` with the `Domain` scope |
| `TemplateVerbs` | `AddPack_TheSamePackTwice_ChangesNothingTheSecondTime`, `RemovePack_OfAnAbsentPack_RecordsInformationNotAProblem`, `UpdateTemplate_OfAnAbsentTemplate_RecordsAProblem`, `RemoveTemplate_OfAnAbsentTemplate_RecordsInformationNotAProblem` | sit on the `template-engine` seam: a set of packs (`Add` and `Remove`, the key is the pack id) or of templates (`Update` and `Remove`, the key is the platform, a dot and the template), each verb one call of the engine verb whose templates callback does the operation; run by `TemplateVerbContractTests` in the TextExtract tests |

Every scenario filters the catalog by the seam, the key and the credential domain it is about, so a package that records
features of its own does not disturb it. A scenario is applied to each verb set it fits and is not applicable (the
adapter reports it as skipped, with the reason) only when no set fits.

`NetTiller.Acme.Tests` (`test/nettiller/Acme`) stands in for an external package and is the pattern to copy: it references
only `NetTiller.Core` and `NetTiller.TestKit` (the architecture suite pins that, and the core grants it nothing), writes its
verbs on `FeatureOperations` with an owner constant of its own, runs the six scenarios of the adapter plus the container
seam and log-block scenarios, none of which may be not applicable to it, and covers each seam it can extend. The sample
and the test projects of the core, the SSH protocol, the template engine, health, resilience, in-memory leasing, the
profiles and the four governance packages also run scenarios of the contract (section 13 of `docs/dev/nettiller/testing.md`).
`NetTiller.Resilience.Tests` also runs `ConnectionGuardContractTests` for its token bucket, circuit breaker and lockout
guard.
`FeatureVerbContractSuiteTests` runs the scenarios against harnesses that are broken on purpose, to prove that each one
fails when it should. The suite checks the rules that every verb shares; whether a seam does what it should is the job of
the contract suite of that seam (the last column of [the seams](02b-seams-and-a-host.md#the-seams)) and of the tests of the package.

### The profiles package

`NetTiller.Profiles` is the one shared project that holds the words of the use cases built on NetTiller, so that
`NetTiller.Core` can stay generic. Core carries, validates and merges `IPlatformExtension` values and never reads what
they mean. The typed data of a use case, the way to read it and the sugar to add it live here, in a folder and a
namespace of their own for each use case (`Port/`, namespace `GoldBull.NetTiller.Profiles.Port`). The step and activity
layers of the workflow and Durable Task products reference the package and hand the result to the workflow body or the
orchestration as plain data; a body or an orchestration references neither `NetTiller.Core` nor `NetTiller.Profiles`. The
package references `NetTiller.Core` only, declares no package, and reaches the core through its public surface alone: the
descriptor checks of `DescriptorChecks` (`Add`, `Command`, `Pattern`, `Copy`) and `DriverOperations.AddExtension` and
`UpdateExtension` under its own owner, `GoldBull.NetTiller.Profiles`. The core grants it no internals
(`CoreBoundaryTests`). The core keeps no word of a use case: `UseCaseFreeSurfaceTests` (`NetTiller.Core.Tests`) fails
when a public type or member of `NetTiller.Core` is named for the port-state profile, or when `DeviceDriver.Platform` is
public again (the registry's `TryGetPlatform` is the one public read of a platform's data).

The first use case is `Port`, the data the Port/Down flow needs about a platform:

- **`PortStateProfile`** is a sealed, immutable record that implements `IPlatformExtension` under the key
  `PortStateProfile.KEY` (`"port-state"`): the status and diagnostic commands, the lines that shut an interface down and
  bring it back, the patterns that read the output (admin down, operationally up and down, error-disabled, not found),
  the management-interface and name patterns, `RequiresExplicitAllow`, `SupportsRemediation`, `EmptyReplyIsNotFound`
  (whether a status read that prints nothing means that the device has no such interface; `false` unless the profile
  says so) and `ExceptDeviceTypes`. Lists are copied when assigned and compared by content, so equal profiles from two
  packages or two credential domains are no conflict. `Validate` reports under `Extensions[port-state]` with fixed texts
  that never quote a value.
- **Putting a profile on a platform.** A driver that owns its descriptor holds it with `descriptor.WithExtension(profile)`
  (the `DeviceDriver` constructor then validates it). A package that does not own the platform calls
  `AddPortStateProfile(platform, profile)` or `UpdatePortStateProfile(platform, profile)` from a verb on the drivers
  scope, with the same checks, order and conflict rules as a [platform extension](02b-seams-and-a-host.md#a-host-end-to-end). Because an add on a
  key that the description of an already added driver holds is a problem, a host changes the profile of a vendor platform
  with `UpdatePortStateProfile`, after the driver verb (an add made before the driver verb is recorded and replaces the
  entry of the description).
- **The profiles of the vendor platforms.** Every vendor platform carries its own profile on its descriptor, in its vendor
  package; `huawei_vrpv8` derives its descriptor from `huawei` and so has the same one. The profiles package holds no
  table of them, and `generic` has none by design. With all vendor drivers, the experimental ones included, 20 of the 25 keys have a profile (the three
  of `generic`, `endpoint_only` and `cisco_ioswlc` do not).
- **Reading it.** `registry.GetPortStateProfile(deviceType)` returns a `ResolvedPortStateProfile(Profile, CommitAfter,
  SharedCandidate)` or `null`. It finds the platform with `TryGetPlatform` (so an attachment counts) and takes the entry
  under `port-state`. The answer is `null` for a blank or unknown device type, a platform without the entry, an entry of
  another type, and a device type named in `ExceptDeviceTypes` (compared after trimming, ignoring case: `cisco_ioswlc`
  has no profile, `cisco_xe` has the one of `cisco_ios`). The two flags are derived from the descriptor of the platform:
  `CommitAfter` is `Commit.Model == Candidate` and `SharedCandidate` is that and `Commit.Lifetime == Shared`, so a
  profile cannot contradict the commit model. The method is named so that no instance member of `DeviceDriverRegistry`
  can shadow it.

**The rule for the next use case.** Add a folder `Profiles/<UseCase>/` with the namespace
`GoldBull.NetTiller.Profiles.<UseCase>` (and its `<Using>` in the project file and in `build/Project.props`). Give the
value type a `public const string KEY` (undotted in this repository, `owner.name` for a third party) and make it a sealed
immutable record that implements `IPlatformExtension`: init-only members, lists copied on assignment, `Equals` and
`GetHashCode` over the lists by content, a `Validate` with fixed text and member paths, no reflection, no product prefix
in a type name. Write a reader `Resolved<X>? Get<X>(this DeviceDriverRegistry, string? deviceType)` that takes the entry
under the key (another type answers `null`), checks applicability and derives what it can from the descriptor, named so
that no instance member shadows it, with an optional one-line `Add<X>` / `Update<X>` on the drivers scope. Keep no
built-in table: a vendor declares its data on its descriptor. Test it in `test/nettiller/Profiles/<UseCase>` and give it
a folder entry in `coverage-thresholds.json`. A new key, type, folder, sugar method or test project is never a reason
for a second shared project. One is justified only in these cases: the contract must be referenced by a project that may
not reference `NetTiller.Core` (a workflow or Durable Task body, an Abstractions project, the AOT smoke host, an app);
it needs a reference the profiles package must not carry; its release cadence or owner differs (a third party that ships
its own `IPlatformExtension` types included); it holds interfaces for packages to implement (then a `.Abstractions`
Contract-tier project); or it would otherwise create a project cycle.

### The standalone guarantee and the rule that enforces it

Contributor material, moved to `docs/dev/nettiller/architecture.md`.

#### Package map

References point towards `NetTiller.Core`, which references no NetTiller project. What each project declares is in the
[project table](02a-layering-and-feature-model.md#2-projects-packages-and-layering) at the start of this section. Most names below leave out the
`NetTiller.` prefix.

```text
NetTiller.Core
  <- Profiles, Protocol.Ssh, Protocol.Telnet, Protocol.RestConf, Protocol.NetConf, Health, Resilience, Leasing.InMemory,
     the four Governance.* packages, Testing
  <- Templates.TextExtract   (also references the foundation TextExtract)
  <- ContainerLab            (also references the foundation ContainerLab)
NetTiller.Core + the foundation PostgreSQL project
  <- Leasing.PostgreSQL
NetTiller.Core + NetTiller.Profiles
  <- Drivers.<Vendor>        (11)
NetTiller.Core + Drivers.<Vendor>
  <- Drivers                 (the umbrella; under src/ referenced by Apps.* only)
NetTiller.Core + Profiles + Templates.TextExtract
  <- Workflow.Steps          (also NetTiller.Workflow.Abstractions and the workflow engine)
  <- DTFx.Activities         (also NetTiller.DTFx.Abstractions and the DTFx.Core project of the repository)
NetTiller.Core
  <- Management.Archive
NetTiller.Core + Management.Archive + the foundation PostgreSQL project
  <- Management.Archive.PostgreSQL
NetTiller.Core + Management.Archive
  <- Management.Compliance <- Management.Compliance.Baselines
Management.Compliance + Workflow.Steps
  <- Management.Compliance.Workflow.Steps  (also its own Workflow and Workflow.Abstractions, and the workflow engine)
Management.Compliance + DTFx.Activities
  <- Management.Compliance.DTFx.Activities (also its own DTFx and DTFx.Abstractions, and the DTFx.Core project)
NetTiller.Core + Protocol.RestConf
  <- Protocol.RestConf.Workflow.Steps  (also Workflow.Steps, Workflow.Abstractions, its own Workflow.Abstractions and the workflow engine)
  <- Protocol.RestConf.DTFx.Activities (also DTFx.Activities, DTFx.Abstractions, its own DTFx.Abstractions and the DTFx.Core project of the repository)
NetTiller.Core + Protocol.NetConf
  <- Protocol.NetConf.Workflow.Steps   (also Workflow.Steps, Workflow.Abstractions, its own Workflow.Abstractions and the workflow engine)
  <- Protocol.NetConf.DTFx.Activities  (also DTFx.Activities, DTFx.Abstractions, its own DTFx.Abstractions and the DTFx.Core project)
Protocol.NetConf.DTFx.Abstractions + the DTFx.Core project
  <- Protocol.NetConf.DTFx             (no NetTiller.Core reference of its own)
NetTiller.Workflow.Abstractions <- NetTiller.Workflow     (no NetTiller.Core)
NetTiller.DTFx.Abstractions     <- NetTiller.DTFx         (no NetTiller.Core)
```

#### Core boundary

Contributor material, moved to `docs/dev/nettiller/architecture.md`.

#### Package weights

Each budget below is pinned by `test/architecture` (the repository's other budgets are in
`docs/dev/architecture.md#package-weight-budget`).

| Project | May reference | Declared packages |
|---|---|---|
| `NetTiller.Core` | no NetTiller project | `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions`; no SSH library |
| `NetTiller.Protocol.Ssh` | `NetTiller.Core`, and `Ssh.Client` of the SSH product | no package of its own |
| `NetTiller.Protocol.Telnet` | `NetTiller.Core` | none |
| `NetTiller.Protocol.RestConf` | `NetTiller.Core` | none; HTTPS is carried by `System.Net.Http`, and a step or activity layer of it is the only code under `src/` that references it besides an `Apps.*` project |
| `NetTiller.Protocol.NetConf` | `NetTiller.Core` | none; TLS is `System.Net.Security`, and a step or activity layer of it is the only code under `src/` that references it besides an `Apps.*` project |
| `NetTiller.Profiles`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, the four `NetTiller.Governance.*` | `NetTiller.Core` only | none |
| `NetTiller.Leasing.PostgreSQL` | `NetTiller.Core` and the foundation `PostgreSQL` project | none of its own |
| `NetTiller.Health` | `NetTiller.Core` only | exactly `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions` |
| `NetTiller.Testing` | `NetTiller.Core` only | exactly `Microsoft.Extensions.DependencyInjection.Abstractions`; no framework reference and no test framework |
| `NetTiller.Drivers.<Vendor>` | `NetTiller.Core` (required) and `NetTiller.Profiles` | none (`VendorDriverRuleTests`) |
| `NetTiller.Drivers` | `NetTiller.Core` and vendor projects | none; under `src/` only an `Apps.*` project may reference it |
| `samples/NetTiller/ThirdPartyExtension` | exactly `NetTiller.Core`, `NetTiller.Profiles`, `NetTiller.Templates.TextExtract` | none |

#### InternalsVisibleTo grants

Contributor material, moved to `docs/dev/nettiller/architecture.md`.
