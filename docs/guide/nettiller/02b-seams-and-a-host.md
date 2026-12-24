# NetTiller — Projects and packages: seams and a host end to end

#### The seams

Each seam is one row of the table: what a package implements (the contract), the verb that registers it, whether the
registration is **shared** (one for the container, whichever credential domain adds it) or belongs to **a domain** (the
builder that adds it), what a second registration does (add, replace, or nothing when it is the same), and the contract
scenario set that checks an implementation (**none** where no set exists). The sets are framework-neutral classes of
`NetTiller.Testing` (namespace `GoldBull.NetTiller.Testing.Contracts`), except those of the SSH channel provider, the
session write gate and the connection guard, which live in the repository's test kit; the test kit also has xUnit adapters
(`*ContractTests`), and section 13 of `docs/dev/nettiller/testing.md` says which projects run them. A verb is called once on the builder of each credential domain it should serve, so a verb for a shared seam registers
with a form that recognizes what the container already holds, by type, by reference or by value; the
[feature-verb contract](02c-third-party-package-and-standalone-guarantee.md#checking-a-feature-verb) checks that a verb called twice changes nothing.

| Seam | Contract | Registered with | Shared or per domain | Replace and duplicate semantics | Contract scenarios |
|---|---|---|---|---|---|
| Session protocol | `IDeviceTransportFactory` (`Name`, `CreateAsync(DeviceTransportRequest, ct)`) returning an `IDeviceTransport` (`WriteAsync`, `ReadAvailable`, `WaitForDataAsync`, `IsAlive`); `IAbortableTransport` when a blocked call can be freed from another thread; `TransportDescriptor` declares the protocol to the core; `ISecretsContributor` supplies the secrets the protocol holds | `UseSshProtocol`, `UseTelnetProtocol`, `UseReplayProtocol`, `UseFakeDeviceProtocol`, `UseCustomProtocol(owner, descriptor, factory)` | A factory and a descriptor for each domain: unkeyed in the default domain, keyed in a keyed one | One protocol per domain: a selection removes the factory, the descriptor and the secrets contributors the domain had, and the same verb again leaves one; calling the verb is all it takes to use a protocol; the catalog records `Selected` or `Replaced` | `TransportContractScenarios` for the transport, `FeatureVerbContractScenarios` for the verb |
| Protocol key and platform matching | `TransportDescriptor.Key`, a string of 1 to 32 lower-case letters, digits or hyphens that starts with a letter (`SshOptions.PROTOCOL_KEY`, `TelnetOptions.PROTOCOL_KEY`), and `TransportDescriptor.Login`, a `TransportLoginStyle` (`TransportAuthenticated` or `InBandDialog`; `Unspecified` is refused) | The descriptor of the protocol, and `PlatformDescriptor.AcceptedLogins` of the platform (default `TransportAuthenticated`) | Shared (the driver registry) | A call is accepted when the platform lists the login style of the protocol of its credential domain, and refused with a fixed text otherwise. `generic`, Cisco IOS, XR and NX-OS, Arista, Huawei VRP, PAN-OS and Junos also list `InBandDialog` ([A host, end to end](#a-host-end-to-end)) | `DriverContractScenarios` |
| Transport primitives | `TransportInbox`, `BoundedCloser`, `DisposalSequence`, `IStartBoundedFileTransferProvider` | Nothing: a transport uses them inside its own code | Not registered | Not applicable | `TransportContractScenarios` (a transport built on them passes it) |
| Capability provider | `IDeviceCapabilityProvider<T>` (`TryProvideAsync(DeviceCapabilityContext, ct)`; `DeviceCapabilityContext.Transport` is the descriptor of the protocol) | `AddCapabilityProvider<TCapability, TProvider>()`, on `ICapabilitiesBuilder` (`UseSshProtocol` adds the SSH channel, `ISshChannelProvider` of the SSH package, the experimental protocol-neutral `IDeviceChannelProvider` of Core, and SCP) | Shared; the provider tells alternatives apart by the transport of the lease | Additive: a provider type is registered once, from any domain; the lease asks in registration order and keeps the first answer for its lifetime ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)) | `DeviceCapabilityProviderContractScenarios`, and `SshChannelProviderContractScenarios` for the SSH channel |
| Driver | `DeviceDriver` over a `PlatformDescriptor`, added as a `DriverDefinition(Group, Platform, Factory)`; a driver in another assembly reaches the engine through the protected members of `DeviceDriver` and needs no internals | `ConfigureDrivers(drivers => drivers.Add(owner, definition))` and the other verbs of `IDriversBuilder`; the [vendor verbs](02a-layering-and-feature-model.md#vendor-driver-and-template-verbs) | One registry for the container, shared by every domain | The callbacks apply in one order, which is call order. A key that another owner holds is a problem and changes nothing; the same owner adding it again changes nothing; `Update` changes a driver in place and `Remove` takes the key with everything attached to it ([section 14](14-adding-a-platform.md#14-adding-a-driver)) | `DriverContractScenarios` |
| File-transfer command set | `FileTransferCommandSet`, selected by `PlatformDescriptor.FileTransferPlatform` | `drivers.AddFileTransferCommandSet(set)`, in the callback that adds the driver | Shared (the registry) | Held by name, compared exactly; a name held with another instance is a problem (remove it first with `RemoveFileTransferCommandSet`); a name that no set answers to is found at the transfer, not when the registry is built ([section 6](06-file-transfer.md#6-file-transfer)) | `DriverContractScenarios` (the descriptor names a set the registry holds) |
| Platform extension, such as the port-state profile | `IPlatformExtension` (`Key`, `Validate(path, violations)`), held in `PlatformDescriptor.Extensions`; `PortStateProfile` of `NetTiller.Profiles` | `descriptor.WithExtension(extension)`; `AddPlatformExtension`, `UpdatePlatformExtension`, `RemovePlatformExtension` (`AddPortStateProfile`, `UpdatePortStateProfile`) on the drivers scope; a package uses `DriverOperations.AddExtension(builder, owner, platform, extension, attachIfPresent)`, `UpdateExtension` and `RemoveExtension` | Shared: an attachment from a keyed builder is seen by every domain | The same value twice is one value; a key that holds another value is a problem, and `Update` replaces the value. With `attachIfPresent` the entry attaches only if a driver of the container answers to the platform name or an alias when the registry is built, and an entry that none takes is no problem (`Update` keeps this, and an equal add without it makes the entry strict); a host's own `AddPlatformExtension` that no driver takes stays a problem. The platform-data keys are `alias.<alias>`, `command-set.<name>`, `extension.<platform>.<extension key>` and `signature.<platform>.<fingerprint>` ([Platform extensions](#a-host-end-to-end)) | `DriverContractScenarios` (the extension keys a platform declares) |
| Template engine | `TemplateEngineRegistration(Format, Platforms, Owner, CreateParser)` and its `ITemplatesBuilder` | `UseTextExtractTemplates(templates => ..., options => ...)`; another engine package registers with `TemplateEngineRegistration.AddTo(builder, packs)` | Shared (the container); an engine added with a templates builder that carries a service key serves that credential domain | One engine for a format. A second selection of a format is information from one builder and a problem from two. An engine that holds a pack it reads for a platform answers it before an engine that only lists the platform; of two claims of one kind the later registration answers; two explicit claims on one platform are a problem (the findings of the claims are recorded under the core). The packs of one engine on one platform are tried in order and the first match wins. A single engine of the container answers every platform | none |
| Template pack | `TemplatePack(Id, Platforms, Variants)`, each `TemplateVariant(Format, FormatVersion, ITemplateSource)` | `templates.AddPack(owner, pack)`, `RemovePack`, `UpdateTemplate`, `RemoveTemplate`; the vendor verbs | Shared | A pack serves a platform only while a registered device type lists it: a pack follows the removal of a driver, a directory or a provider does not | `TemplateSourceContractScenarios` (the source) |
| Template provider | `ITextExtractTemplateProvider` (`Find`, `GetTemplate`) | `AddTemplateProvider(provider)` or `AddTemplateProvider<T>()` (package `NetTiller.Templates.TextExtract`); it requires the template engine, so the host also calls `UseTextExtractTemplates` | The default builder: every domain; a keyed builder: that domain only | Additive; the sources are asked in a fixed order: the template directory, the providers of the options, the added providers, then the packs. The same instance or type is added once for a domain; the first source with an entry for the command decides ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)) | none |
| Output parser | `ICliOutputParser` | `UseOutputParser<T>()`; otherwise the router of the template engines | `UseOutputParser<T>()`: a keyed builder: that domain; the default builder: every domain without a parser of its own | Replaces, and wins over a template engine in either order. A keyed domain with a template provider of its own has a parser of its own; one with an engine of its own asks it first and the parser of the default domain for the other platforms; one with both a provider and an engine of its own is a problem | none |
| Structured parser | `IStructuredOutputParser` (`Name`, `Priority`, `TryParse`) | `AddStructuredOutputParser<T>()` | A keyed builder: the chain of its domain; the default builder: every chain | Additive, a parser type once in a chain (a type registered both without a key and for the key of a domain is asked once in that domain, in its keyed place); asked lowest priority first, equal priorities in registration order ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)) | `StructuredOutputParserContractScenarios` |
| Configuration line rules | `VolatileLineRule`, `SecretLineRule`, `StatefulSecretLineRule` (a scan, `IStatefulSecretLineScan`, per call), `FamilyVolatileLineRule` | `AddVolatileLineRule`, `AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule` and their `Remove` verbs, `AddConfigFamilyName`, `AddConfigFamilyPrefix`, on `IConfigRulesBuilder` | Shared, because the hash is a function of the device type and the text | Additive, added once; a pattern that is refused throws at the call. A family rule refuses the family `All`; a name or prefix switched to a second family is a problem. A scan can only mask: a result that does more (or `null`) masks the whole line, and an exception from it escapes the redaction, so no text is returned. A `ConfigNormalizer` that the host registered before `AddNetTiller` wins over the volatile-line rules ([section 5](05-configuration-utilities.md#5-configuration-utilities)) | none |
| Transcript sink | `ISessionTranscriptSink` (`OpenAsync(TranscriptSessionInfo, ct)`) returning an `ISessionTranscript` | `AddTranscriptSink<T>()` or `AddTranscriptSink(sink)`, `RemoveTranscriptSink`, on `IObservabilityBuilder`; `AddFileTranscriptSink()` and `RemoveFileTranscriptSink()` for the file sink | The default builder: every domain; a keyed builder: that domain only. The file sink: the domain of the builder only | Additive, fanned out in registration order and next to the file sink of `SessionLogDirectory`, a default group of each domain; one sink of each type for a domain ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts), [default groups](02a-layering-and-feature-model.md#default-groups)) | `SessionTranscriptSinkContractScenarios` |
| Audit sink | `IAuditSink` (`WriteAsync(AuditEvent, ct)`) | `AddAuditSink<T>()` or `AddAuditSink(sink)`; `RemoveAuditSink<T>()` or `RemoveAuditSink(sink)` | Shared; each event names its credential domain | Additive; one sink of each type. A removal takes out every registration of that type ([section 10.7](10c-health-and-audit.md#107-audit-events)) | `AuditSinkContractScenarios` |
| Operation filter | `INetTillerOperationFilter` | `AddOperationFilter<T>()`, `RemoveOperationFilter<T>()` | Shared | Additive; the filters wrap an operation in registration order; a removal takes out every registration of the type ([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters)) | none |
| Approval hook | `IApprovalHook` (`RequestAsync(DeviceOperationContext, ct)`) | `AddApprovalHook<T>()` or `AddApprovalHook(hook)`; `RemoveApprovalHook` | Shared | Additive; one hook of each type; asked in registration order, the first denial wins; a removal takes out the type ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)) | `ApprovalHookContractScenarios` |
| Command policy | `ICommandPolicy` (`Evaluate(PolicyContext, commands)`), `CommandPolicyOptions` | `AddCommandPolicy(configure)`, `AddCommandPolicy<T>()` or `AddCommandPolicy(policy)`; `RemoveCommandPolicy` | Shared | Additive; any denial wins. The options form adds a policy on every call, so a verb called from two domains adds two equal ones; the other forms add one of each type. A removal takes out every registration of the type and leaves the policies of the options form ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)) | `CommandPolicyContractScenarios` |
| Session write gate | `ISessionWriteGate` (`EvaluateAsync(WriteGateRequest, ct)`) over `GatedWrite` and `WriteKind` | `AddSessionWriteGate<T>()` or `AddSessionWriteGate(gate)`; `RemoveSessionWriteGate` | Shared | Additive and opt-in; one gate of each type; asked in registration order, all must allow, the first denial wins; a gate that fails denies; a removal takes out every registration of the type. An upload also asks once (`WriteKind.FileTransfer`), covering its staged move and clean-up deletes; a download is not asked ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)) | `SessionWriteGateContractScenarios` (test kit) |
| Connection guard | `IConnectionGuard` (`EvaluateAsync(ConnectionAttempt, ct)`, `ObserveAsync(attempt, outcome)`) over `ConnectionGuardDecision`, `ConnectionRefusal` and `ConnectionAttemptOutcome` | `AddConnectionGuard<T>()` or `AddConnectionGuard(guard)`; `RemoveConnectionGuard` | Shared | Additive and opt-in; one guard of each type; asked in registration order, all must allow, the first refusal stops the chain, and `ObserveAsync` goes to the guards that allowed the attempt; a guard that fails refuses; a removal takes out every registration of the type ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)) | `ConnectionGuardContractScenarios` (test kit) |
| Lease coordinator | `IDeviceLeaseCoordinator` | `UseLeaseCoordinator<T>()` or `UseLeaseCoordinator(coordinator)`; `UseInProcessLeases()` selects the default again | One for the container | Replaces the default (the in-process coordinator, a default group that no verb removes); the last registration wins; a selection made from two builders is reported as a problem ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities) also describes the older way, a registration in the service collection, which the feature log does not see) | `LeaseCoordinatorContractScenarios` |
| Lease store | `IDeviceLeaseStore` (`TryAcquireAsync`, `RenewAsync`, `ReleaseAsync`) over `DeviceLeaseClaim`, `DeviceLeaseGrant` and `DeviceLeaseAcquisition` | `UseLeaseStore<T>()`, `UseLeaseStore(store)` or `UseLeaseStore(owner, factory)`; `UseInMemoryLeaseStore()` of `NetTiller.Leasing.InMemory`; `UsePostgreSqlLeaseStore()` of `NetTiller.Leasing.PostgreSQL`. A store package writes its own verb as one call of the factory form | One for the container; it shares the `lease-coordinator` seam | Replaces the lease coordinator and any earlier store with a coordinator that keeps its leases in the store; the last registration wins; a selection made from two builders is reported as a problem ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)) | `LeaseStoreContractScenarios` |
| Actor provider | `IActorProvider` (`GetActor()`) | `UseActorProvider<T>()` or `UseActorProvider(provider)`, on `INetTillerBuilder` | One for the container | Exclusive: replaces the provider the container had (a provider the host registered in the service collection included); the last registration wins; a selection made from two builders is reported as a problem ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)) | none |
| Credential provider | `IDeviceCredentialProvider` | `UseCredentialProvider<T>()` | A keyed builder: that domain only, and a keyed client never falls back to the default provider | Replaces | `DeviceCredentialProviderContractScenarios` |
| Secret decoder | `ISecretDecoder` (`Scheme`, `DecodeAsync(reference, ct)`) | `AddSecretDecoder<T>()` or `AddSecretDecoder(decoder)` | The default builder: every domain; a keyed builder: that domain only, where it shadows a shared decoder of the same scheme | Additive; a type once for each key, an instance once by reference (two instances of one type are both registered, so give them different schemes); two decoders for one scheme in one place are reported when the options are validated, and neither answers until that is settled ([Secret references](01-standalone-use.md#secret-references)) | `SecretDecoderContractScenarios` |
| State source | `IStateSource` (`Name`) | `AddStateSource<T>()`, `RemoveStateSource<T>()` and `UpdateStateSourceOrder(deviceType, names...)`, on `IStateBuilder`; read through `StateSourceRegistry` | Shared | A source type once; one source for a name, the first registered wins; the last order list of a device type wins; ordering while no state source is registered is a problem ([State sources](#a-host-end-to-end)) | `StateSourceContractScenarios` |
| Inventory source | `IDeviceInventorySource` (`Name`, `ListAsync(ct)`) | `AddInventorySource<T>()`, `AddInventorySource(source)` or `AddConfigurationInventorySource(...)`; `RemoveInventorySource`; read through `InventorySourceRegistry` | Shared | A type once; an instance once by reference; one source for a name, the first registered wins ([Inventory sources](#a-host-end-to-end)) | `DeviceInventorySourceContractScenarios` |
| Device type detector | `IDeviceTypeDetector` (`DetectAsync(session, hintedDeviceType, options, ct)`) | `UseDeviceTypeDetector<T>()` or `UseSignatureDetector()` | A domain; a keyed domain without a detector of its own uses the one of the default builder | Exclusive: a selection replaces the detector the domain had and is read once, when the client is first resolved; `AddNetTiller` selects the signature detector for the default domain as a default group, and a later selection replaces it (information) ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection), [default groups](02a-layering-and-feature-model.md#default-groups)) | none |
| Session factory | `IDeviceSessionFactory` | `UseSessionFactory<T>()` | A domain; a factory selected on the default builder also serves the keyed domains that have none of their own | Exclusive; the built-in factory alone opens a connection without a shell, so a file transfer asks a replaced factory for a shell session ([section 6](06-file-transfer.md#6-file-transfer)) | none |
| Connect retry policy | `IConnectRetryPolicy` (`MaxAttempts`, `IsTransient`, `DelayAfter`) | `UseConnectRetryPolicy()` (with options) or `UseConnectRetryPolicy<T>()`, `UpdateConnectRetry(options => ...)`, all of `NetTiller.Resilience` | A domain; a domain never falls back to the policy of another | Exclusive; without a verb a client makes one attempt. The client keeps the loop and the policy only answers its questions. `UpdateConnectRetry` tunes the built-in policy, so it comes after `UseConnectRetryPolicy()`: called before, or after a policy of the host's own was selected, it is a problem ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)) | none |
| Failure classifier | `IFailureClassifier` (`Classify(exception)`) | `AddFailureClassifier<T>()`, `RemoveFailureClassifier<T>()`, `UpdateFailureClassifierOrder(types...)` | One chain for the container (`FailureClassifierChain`), shared by every domain | Ordered, in registration order with no numeric priority; a type once; the first classifier that returns a classification decides, and an exception of NetTiller classifies itself | none |
| Transport decorator | the transports of the session protocol of the domain | `AddRecording()`, `AddFaultInjection(FaultPlan)` (`NetTiller.Testing`), on `IDecoratorsBuilder` | A domain | Ordered: the decorator added first is the outermost; a second call of one for a domain changes nothing | none |

**Governance features of packages.** The governance packages and `NetTiller.Resilience` add items to the governance and
platform-data seams.

| Package | Verbs (on `IGovernanceBuilder` unless said) | Feature key | Registers | Configuration section |
|---|---|---|---|---|
| `NetTiller.Governance.PolicyEngine` | `AddPolicyEngine()`, `RemovePolicyEngine()`, `UpdatePolicyEngine(configure)` | `policy-engine` | a command policy and a session write gate over one rule set (`PolicyEngineOptions`) | `NetTiller:Governance:PolicyEngine` |
| `NetTiller.Governance.Approval` | `AddCallbackApproval(ApprovalCallback)`, `RemoveCallbackApproval()` | `callback-approval` | an approval hook | none |
| `NetTiller.Governance.AuditChain` | `AddHashChainedAudit(destination)` or `(destination, AuditChainHead)`, `RemoveHashChainedAudit()`; also `AuditChainVerifier`, `AuditChainVerification`, `AuditChainFailure`, `IAuditChainStatus` | `hash-chained-audit` | an audit sink and `IAuditChainStatus` (`AuditChainOptions.MaxPendingRecords` bounds the pending appends) | `NetTiller:Governance:AuditChain` |
| `NetTiller.Governance.DenyLists` | on `IDriversBuilder`: `AddDangerousCommandLists()`, `AddDangerousCommandLists(deviceType, list)`, `UpdateDangerousCommandLists(deviceType, list)`, `RemoveDangerousCommandLists(deviceType)` | the platform extension `extension.<platform>.dangerous-commands` | the lists; the first add also registers a command policy, a session write gate and `DenyListsOptions`, which stay when lists are removed | `NetTiller:Governance:DenyLists` |
| `NetTiller.Resilience` | `AddTokenBucket()`, `AddCircuitBreaker()`, `AddLockoutGuard()`, each with `Remove...` and `Update...(configure)` | `token-bucket`, `circuit-breaker`, `lockout-guard` | a connection guard each; the lockout guard also `ILockoutGuard` | none |

All of these verbs act on the whole container, so a call from a keyed builder applies to every credential domain, which an
information finding says. A second `Add` with the same arguments changes nothing (another list, callback, destination or
head is a problem), and an `Update` of an item that is not there is a problem. The items on the governance seam have fixed
keys and are internal types, so the `Remove...<T>()` verbs of the core do not take them out: the `Remove` verb of the
package takes out exactly what its `Add` and `Update` registered, whatever the feature log holds. The deny lists are the
exception: their command policy and write gate stay once any list was added. An `Update` of a token bucket or circuit
breaker whose key another package holds changes nothing. A policy, gate, guard or hook of a package is registered where
its verb is called, so it is asked after the items added before it and before those added later. It has no priority of
its own, and because all must allow, the order only decides which refusal wins and which reason code is audited.

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureGovernance(governance => governance
        .AddPolicyEngine()
        .AddCallbackApproval(approve)
        .AddHashChainedAudit(openAuditStream)
        .AddTokenBucket()
        .AddCircuitBreaker()
        .AddLockoutGuard())
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists());
```

**The test support of `NetTiller.Testing`.** `UseReplayProtocol` (key `replay`) and `UseFakeDeviceProtocol` (key `fake`)
are session protocols that stand in for a device on any platform that accepts `TransportAuthenticated`: no user name, no
secret, no file channel and no connection without a shell (nominal default port 22). The replay protocol answers from the
`ReplayRecordings` of the container, the fake from an `InMemoryDevice` of the host in `InMemoryDevices`; both need a
`ManualTimeProvider` as the `TimeProvider` of the container and refuse a connection otherwise. `AddRecording()` puts a
recording transport in front of every transport of the domain and writes under `SessionLogDirectory/recordings` (a
connection is refused without a directory, or with `RedactCommandOutput`); `AddFaultInjection(faults)` puts a
fault-injecting one there and needs the manual clock. With `AddRecording().AddFaultInjection(faults)` the recording holds the
faulted conversation; in the other order, the device as it was. Both decorators replace the session factory registration
of the domain in place by one that runs the original against a view with wrapped transport factories. This works whether
the decorator or the protocol came first. A `UseSessionFactory<T>()` called later replaces them, and a session factory
registered earlier by type or instance is a problem. A keyed domain whose factory does not take the transport factories
of the domain (it shares a factory of the default domain) fails with an `InvalidOperationException` when the factory is
resolved
(section 13 of `docs/dev/nettiller/testing.md`).

A package needs nothing of the core outside these rows and the [public types](02a-layering-and-feature-model.md#the-feature-model) above. What a seam does
not do, and what is absent, is in [section 15.7](15-known-limitations.md#157-extension-seams-and-absent-features).

#### A host, end to end

A host takes the packages whose verbs it calls (here `NetTiller.Core`, `NetTiller.Drivers`, `NetTiller.Protocol.Ssh`,
`NetTiller.Protocol.Telnet`, `NetTiller.Templates.TextExtract` and `NetTiller.Health`); the web sample
`samples/Web/NetTiller` is a complete host with the same driver, SSH, template and
health verbs (both of its credential domains use SSH; it adds no Telnet package). `AddContosoAuditSink` and
`RedisLeaseCoordinator` below stand for a verb of a package and a coordinator of the host.

```csharp
services.AddNetTiller("NetTiller", validateOptionsOnStart: true)
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers())                  // the vendor drivers; without it only generic exists
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)              // exclusive for the domain: replaces a selected Telnet
    .UseTextExtractTemplates(templates => templates.AddDefaultTemplates())     // the template engine and the vendor template packs
    .ConfigureObservability(observability => observability.AddHealthChecks())  // NetTiller.Health (section 10.6)
    .ConfigureGovernance(governance => governance.AddContosoAuditSink())       // a verb of a package on a scope, run at once
    .UseLeaseCoordinator<RedisLeaseCoordinator>();                             // an exclusive seam of the whole container

// A second, keyed domain for the Telnet devices: a domain has one session protocol.
services.AddNetTiller("NetTiller:Legacy", serviceKey: "legacy", validateOptionsOnStart: true)
    .UseTelnetProtocol("NetTiller:Legacy:Telnet");

FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
foreach (FeatureRecord feature in catalog.Effective)
{
    Console.WriteLine($"{feature.Seam} {feature.Key} {feature.Scope} {feature.Domain ?? "-"} {feature.Owner}");
}

bool sshInDefaultDomain = catalog.Has(FeatureSeams.SESSION_PROTOCOL, SshOptions.PROTOCOL_KEY);   // domain: null is the default domain
```

`UseSshProtocol().UseTelnetProtocol()` on one builder leaves Telnet only and records `Replaced` (information). A mixed
SSH and Telnet fleet uses one keyed credential domain for each protocol, as above, and the caller resolves the client of
the domain that serves the device. Leaving a verb out disables its feature: a domain that never calls `UseTelnetProtocol`
never reaches a device over Telnet (which also stays off until `TelnetOptions.Allow` is set), and a host that never calls
`AddFeatureHealthCheck<T>` has no feature health check. The one exception is a default group of `NetTiller.Core`, which is
in force until `RemoveDefaults()` or its own remove verb takes it out ([default groups](02a-layering-and-feature-model.md#default-groups)). The health
checks also have to be added to the health check service of the host ([section 10.6](10c-health-and-audit.md#106-health-checks)).

**Capability providers** are unkeyed singletons shared by every domain; a provider tells alternatives apart by the
transport of the lease it is asked about, returns `null` when it does not apply, and must be safe for concurrent
calls. A lease takes the registered providers in registration order and keeps the first value for its lifetime (a
`null` answer is kept too, so a declined facility is asked once). A provider that throws, or whose creation fails,
surfaces to the requester as a `NetTillerException` with fixed text and the classification of the first NetTiller
failure in the chain; an `OperationCanceledException` of the caller's token passes through; a provider that asks,
directly or through others, for the facility it is providing gets an `InvalidOperationException`. A facility that
implements `IAsyncDisposable` or `IDisposable` is disposed when the lease ends, newest first, each within
`SessionCloseTimeout`. How a caller gets a facility is described in
[section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities).

**Device types, protocol keys and platforms.** A device type names a platform and never a protocol. `AddNetTiller` alone
registers the `generic` platform (the keys `generic`, `generic_termserver` and `terminal_server`) and `endpoint_only`;
`AddDefaultDrivers()` brings the registry to 22 keys, the names and aliases of 15 platforms (25 and 17 with the
experimental drivers added). No key carries a protocol: a
name with an `_ssh` or `_telnet` suffix is an unsupported device type in every lookup.

A **protocol key** is the `Key` of the `TransportDescriptor` of a protocol: a string of 1 to 32 lower-case ASCII
letters, digits or hyphens that starts with a letter (no underscore; the refusal never quotes the value). The first-party
protocol packages publish theirs as constants, `SshOptions.PROTOCOL_KEY` (`ssh`), `TelnetOptions.PROTOCOL_KEY`
(`telnet`) and `RestConfOptions.PROTOCOL_KEY` (`restconf`, an endpoint protocol that is offered beside the session protocol of the domain;
a call over it needs a device type, which is `endpoint_only` for a device with no shell, [chapter 19](19-restconf.md#192-registration-and-options)). The protocol of a call comes from its credential domain, which registered a descriptor when it selected the
protocol.

A platform accepts a protocol by the way the protocol logs in, not by its name. The descriptor states its
`TransportLoginStyle` (`Login`), and the platform lists the styles it accepts in `PlatformDescriptor.AcceptedLogins`
(default: `TransportAuthenticated` only). Every shipped platform with a shell accepts `TransportAuthenticated`;
`endpoint_only`, which has none (`PlatformDescriptor.HasNoShell`), accepts no style. `generic`,
`cisco_ios`, `cisco_xr`, `cisco_nxos`, `arista_eos`, `huawei`, `juniper_junos` and `paloalto_panos` also accept
`InBandDialog` (14 of the 25 keys, aliases included); the others, `huawei_vrpv8` and `cisco_asa` among them, do not.
`cisco_ios` therefore connects over SSH in a domain that selected `UseSshProtocol` and over Telnet in a domain that
selected `UseTelnetProtocol`, and a protocol that a package adds and that authenticates while it connects is accepted by
every shipped platform with a shell. Such a platform needs at least one style, and a platform with a login dialog
(`PlatformDescriptor.DialogLogin`) has to accept `InBandDialog`; `Validate()` reports both.

A call is refused with a `DeviceUnsupportedException` in these cases. The device type is judged before the protocol, and
the protocol before the port.

| Situation | Text |
|---|---|
| The connection options carry no driver registry (only options that a caller built by hand for `DeviceSession.CreateAsync` or a session factory; judged first) | `The connection options carry no driver registry, so the device type cannot be resolved. Set DriverRegistry to the registry that the driver configuration of the host builds.` |
| The device type is not registered (a suffixed name included) | `Unsupported device type '<type>'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.` |
| The credential domain selected no protocol | `No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.` |
| The platform does not accept the login style of the protocol of the domain | `The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.` |

The **`TransportDescriptor`** (namespace `GoldBull.NetTiller.Core.Transport`) is how a protocol package tells the core what
it is without the core knowing the protocol: a sealed record with these members, validated when they are set. A violation
throws an `ArgumentException` (`DefaultPort` and `Login` throw its subclass `ArgumentOutOfRangeException`) with a fixed
text that never repeats the value.

| Member | Meaning |
|---|---|
| `Key` (required) | The identity: the protocol key, and the name the transport factory is registered under. |
| `DefaultPort` | The port used when neither the target nor `NetTillerOptions.Port` names one: 1 to 65535, or `null` (the default) for a protocol with no default port, which then needs a port to be given. |
| `RequiresUsername` (required) | Whether a missing or blank user name is refused before a connection is opened (`DeviceAuthenticationException`). |
| `AcceptedSecrets` (required) | The kinds of secret the protocol authenticates with (`TransportSecretKinds.Password`, `PrivateKey`; `None` makes no statement and leaves the check to the factory). One of the accepted kinds has to be configured (`DeviceAuthenticationException`), and a secret of a kind that is not accepted is refused (`DeviceUnsupportedException`). |
| `Login` (required) | A `TransportLoginStyle`: `TransportAuthenticated` (1) when the transport authenticates while it connects (the session starts at an authenticated shell and runs the `LoginAsync` hook of the driver), `InBandDialog` (2) when the login is a dialog in the session (the `DialogLoginAsync` hook, bounded by the connection timeout). `Unspecified` (0, the value of `default`) and any number outside the enumeration are refused. A platform has to accept the style (`AcceptedLogins`). |
| `SupportsFileChannel`, `SupportsShelllessConnection` (both `true` by default) | Whether a connection can carry a file channel next to its shell, and whether it can be opened without a shell. A protocol that cannot is refused before anything is opened, with a fixed text. |
| `TelemetryName` (`other`) | The value of the `network.protocol.name` attribute of the telemetry: any text of the protocol key grammar. Every value is a metric series, so a package uses a constant. An operation that has no descriptor reports the transport name when it fits the grammar, else `other`. |
| `SkipsConfigPreflight` (`false`) | Whether a configuration read goes straight to the transport, because the checks that look up the configuration command of the platform do not apply. |

The first-party descriptors: SSH has default port 22, requires a user name, accepts a password or a private key, is
`TransportAuthenticated`, carries a file channel and a connection without a shell, and reports `ssh`. Telnet has default
port 23, requires no user name, accepts a password only, is an `InBandDialog`, carries neither a file channel nor a
connection without a shell, skips the configuration pre-flight, and reports `telnet`. The core reads the descriptor of
the active protocol for the port, the credential rules, the file-transfer refusal, the login, the pre-flight and the
telemetry tag. The replay and fake protocols of `NetTiller.Testing` are described under [the seams](#the-seams).

`ISecretsContributor` (`IEnumerable<string?> GetSecrets()`) is the other half of the contract. A layer above the core that
returns text (the workflow steps and the Durable Task activities) scrubs the secrets of the options of the domain, and
asks the contributors of its own credential domain for the secrets a protocol holds, so it needs no reference to the
protocol package: the SSH package contributes the password, private key and key passphrase of the jump host, Telnet
contributes nothing. The verb that selects a protocol registers its contributor for the domain (unkeyed in the default
domain, keyed in a keyed one), and selecting another protocol removes the contributors of the domain together with the
factory and the descriptor. An implementation is registered as a singleton, so it is thread-safe; it returns whole, raw
values (a multi-line key as one string), reads the current values on every call, and never logs them. A layer calls it
when it creates the object that runs an operation (the step or activity executor), not at registration, and an exception
of `GetSecrets` reaches the caller.

A package that adds a protocol:

- selects the factory with a verb of its own that calls `UseCustomProtocol(owner, descriptor, factory)`, which records
  the selection on the session-protocol seam, and registers an `ISecretsContributor` for the domain when the protocol
  holds secrets that the layers above must scrub (after the call, because the call removes the contributors the domain
  had). A protocol whose default port the host can configure uses the overload that takes a function of the service
  provider for `int? defaultPort`: it runs once, when the descriptor is first resolved, and a returned `null` keeps the
  port of the descriptor;
- needs nothing from the platforms when it is `TransportAuthenticated`; an `InBandDialog` protocol reaches the platforms
  that accept the dialog, and a platform of the package's own states its styles in `AcceptedLogins` and is added with
  `drivers.Add(owner, new DriverDefinition(...))` ([section 14](14-adding-a-platform.md#14-adding-a-driver)).

Selecting a protocol with `UseCustomProtocol` is the consent of the host to use it: no option gates it and no name is
filtered, the factory is registered under the key of the descriptor, and a host can replace a first-party transport (a
test double, a hardened build) by selecting its own under the same key. A connection whose protocol key has no registered
factory (options built by hand) fails with `No transport is registered for the requested session protocol in this
credential domain. Select its session protocol with the matching Use...Protocol verb on the NetTiller builder.`

The core treats every protocol by its descriptor alone. The port is the one of the target or the options, else
`DefaultPort`, and a call that none of them gives a port is refused before anything is opened with the fixed message of
the port rule ([section 1.3](01-standalone-use.md#13-using-the-client)). The credentials are judged by
`RequiresUsername` and `AcceptedSecrets`, and not at all when the descriptor makes no statement: the factory then
validates what its protocol needs. The session logs in as `Login` says. A file transfer is refused before anything is
opened when
`SupportsFileChannel` is `false`; otherwise the connection is judged when it is open, and a connection without a file
channel ends the transfer with
`The connection to this device offers no file channel. Select a protocol that provides one with the matching Use...Protocol verb.`
unless an `IFileTransferProvider` capability provider serves the protocol (`DeviceCapabilityContext.Transport` is the
descriptor; the member is abstract, so a context of your own supplies it). A platform that is reached over such a
protocol and transfers files sets `SupportsMultipleChannels` so that the file channel rides the one connection.

**State sources.** `AddStateSource<TSource>()` and `RemoveStateSource<TSource>()` (on `IStateBuilder`) register a source
once, whichever domain adds it, and take it out; `UpdateStateSourceOrder(deviceType, names...)` replaces the order list
of a device type, so a host overrides what a package set by calling it after the package's verb (the last call for a
device type wins, whoever made it). A name that no registered source answers to is skipped when the list is used, and a
device type without a list tries every registered source in registration order; the verb reports a problem only when the
container holds no state source at all. The contract carries a name only; the records a source returns are not part of
this release. **The state-source seam is experimental** (diagnostic `GBNP0002`): code that uses `IStateSource`,
`StateSourceRegistry` or one of the three verbs gets the id as a compile error until the project opts in, and the seam may
change, or go, in a minor release ([experimental packages](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)).

A host reads the outcome from `StateSourceRegistry` (namespace `GoldBull.NetTiller.Core.State`), a public sealed singleton
with an internal constructor, shared by every credential domain: `All` lists the sources in registration order, one per
name, and `For(deviceType)` returns the sources of a platform in the order it prefers. `AddNetTiller` registers the
registry, empty, so it resolves before any source is registered or any preference is set, and it lists what is
registered later. When two sources share a name, ignoring case, the one registered first is used. Two sources of
*different types* under one name are also a problem, for state sources and for inventory sources alike: a host that
validates on start fails (`NetTiller feature problem on the seam '<seam>' (key '<name>'): Two different sources answer to
this name, so only the first one registered would be used. Give each source a name of its own.`). A source whose name is
not valid fails the registry with a fixed message. The registry only answers: nothing in the library calls a source.

*The key of a list.* A device type is compared ignoring case and the white space around it, and a list is found by
exactly the key it was set under, whatever the session protocol of the call is: a name with a protocol suffix is
another key, which no call looks up. Aliases are not expanded: a list set for a platform name does not apply to an alias
of that platform; list the alias too when a host needs it.

**Inventory sources.** `IDeviceInventorySource` (`Name` and `ListAsync(ct)`, an `IAsyncEnumerable<DeviceInventoryEntry>`)
lists the devices of a fleet that lives outside NetTiller. NetTiller keeps no inventory of its own and calls no source
by itself. `NetTiller.Core` ships two sources, one over a file and one over configuration. The inventory packages add
sources for NetBox and Nautobot, and `CompositeDeviceInventorySource` and `CachedDeviceInventorySource`, which merge and
cache any sources ([chapter 20](20-inventory.md)). Without them, a host that wants one list from several sources
enumerates them in the order it prefers.

- **The entry.** `DeviceInventoryEntry` is a sealed record with init-only members: `Name` and `Host` (required), `Port`,
  `DeviceType`, `CredentialDomain`, `DeviceKey` and `EnterSequence` (optional) and `Attributes`, a read-only map of free text pairs that is
  copied when it is assigned and that NetTiller never interprets. `ToTarget()` returns the `DeviceTarget` (`Name`, `Host`,
  `Port`, `DeviceType`, `DeviceKey` and `EnterSequence`, no credentials). A `DeviceTarget` has no place for a credential domain, so the
  host reads `CredentialDomain` from the entry and picks the keyed client (`null` is the default domain). An entry holds
  no password, key or token, and a source must not put one in `Attributes`. The identifying fields (name, host, type,
  domain, key) are not blank, have no white space at either end, no control character and no Unicode line or paragraph
  separator (U+2028, U+2029), so that a line break cannot forge a log line; a port is 1 to 65535 and a device key has at
  most 512 characters; `ToTarget()` refuses an entry that breaks this with an `InvalidOperationException` of fixed text,
  and the sources of the library list valid entries only. Two entries are equal when their fields and attribute pairs
  are.
- **Registering.** All on `IStateBuilder`. `AddInventorySource<TSource>()` registers a type once, whichever domain adds
  it. `AddInventorySource(source)` registers an instance, which is identified by its `Name`: two instances of one type
  (a source for each of two files) are both kept when their names differ, and a second source under a name already in
  force is not registered. `AddConfigurationInventorySource()` is below. `RemoveInventorySource<TSource>()` and
  `RemoveInventorySource(source)` take a type or an instance out. Sources are kept in registration order, and
  `InventorySourceRegistry` (`All`, `Find(name)`) is the public singleton a host reads, with the same rules as the state
  registry: `AddNetTiller` registers it, empty; it holds one source per name ignoring case, the first registered wins, and
  an invalid name fails it with a fixed message. It lists the unkeyed registrations only, so a source that the host
  registered under a service key is not one of its sources.
- **The file source.** `FileDeviceInventorySource` reads one `.json` or `.csv` file (the extension decides the format,
  ignoring case) that is confined to a root.

```csharp
// Registered once for every credential domain; the file is read again on every listing.
services.AddNetTiller(options => options.Username = "netops")
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers())
    .UseSshProtocol()
    .ConfigureState(state => state.AddInventorySource(new FileDeviceInventorySource(new DeviceInventoryFileOptions
    {
        Root = "/srv/nettiller/inventory",   // an absolute directory only trusted principals can write
        Path = "fleet.csv",                 // relative to the root (or absolute inside it)
        Name = "fleet",                     // 1 to 64 letters, digits, '.', '-', '_'; default "file"
    })));

InventorySourceRegistry inventory = provider.GetRequiredService<InventorySourceRegistry>();
foreach (IDeviceInventorySource source in inventory.All)
{
    await foreach (DeviceInventoryEntry entry in source.ListAsync(ct))
    {
        INetTillerClient client = entry.CredentialDomain is null
            ? provider.GetRequiredService<INetTillerClient>()
            : provider.GetRequiredKeyedService<INetTillerClient>(entry.CredentialDomain);
        await client.TestConnectionAsync(entry.ToTarget(), ct);
    }
}
```

*Format.* Both file formats carry the fields of the entry and nothing else, and a member or column that is not part of the
format is refused (so a `password` put in a file by mistake is an error, never a value that is quietly ignored). The member or column
`enterSequence` holds the Enter key of the device, as characters or as `CR`, `LF` or `CRLF` ([Enter sequence](03-options.md#enter-sequence));
an entry whose value is not valid is not valid either.

```json
[
  { "name": "edge-1", "host": "10.0.0.1", "port": 22, "deviceType": "cisco_ios", "credentialDomain": "lab",
    "deviceKey": "cmdb-1042", "attributes": { "site": "ams", "role": "edge" } },
  { "name": "edge-2", "host": "edge-2.example.net" }
]
```

```csv
name,host,port,deviceType,credentialDomain,deviceKey,attributes.site,attributes.role
edge-1,10.0.0.1,22,cisco_ios,lab,cmdb-1042,ams,edge
edge-2,edge-2.example.net,,,,,,
"edge, 3","10.0.0.3",,,,,"line 1
line 2",
```

- **JSON** is an array of objects, read with `JsonDocument` (no serializer and no reflection). Member names are matched
  ignoring case, a `null` optional member is a missing one, `port` is a whole number, `attributes` is an object whose
  values are strings. Comments, trailing commas, a repeated member (also in another letter case: `host` and `HOST`, or
  `attributes` twice) and nesting beyond the array, an entry and its attributes are refused, and so is a string, a
  member name or an attribute name with an escaped surrogate that has no partner (`\ud800` alone), all as invalid
  JSON.
- **CSV** follows RFC 4180: a record ends at CRLF, LF or CR, a quoted field may hold commas, line breaks and a doubled
  quote, a quote inside an unquoted field or text after a closing quote is refused, and spaces are part of the field. The
  header row names the columns, ignoring case and in any order: `name` and `host` are required, and each attribute is a
  column `attributes.<key>` (the key is case-sensitive, and it is checked when the header is read, so an over-long key
  or one with a control character is refused although every cell of its column is empty). A row with another number
  of fields than the header, a column twice and an unknown column are refused. An empty cell is a missing value, and a
  line with nothing on it is skipped. The port is digits only.
- **Empty files.** A file with nothing in it, with white space or a byte order mark only, an empty JSON array and a CSV
  file with only a header are inventories without entries, not errors. The text is strict UTF-8, with or without a byte
  order mark. Names are unique ignoring case; a repeated name refuses the file.
- **Limits.** The file is read whole into memory, so the limits bound what a listing costs. Each is an option, checked when
  the source is created.

| Option | Default | Range | A file over the limit |
|---|---|---|---|
| `MaxFileBytes` | 4 MiB | 64 bytes to 64 MiB | is not read (the size is taken from the open file, and only that many bytes are read) |
| `MaxEntries` | 10,000 | 1 to 1,000,000 | is refused |
| `MaxFieldChars` | 1,024 | 16 to 65,536 | is refused (a name, a host, an attribute key or value) |

- **Confinement.** The path goes through the guard of the local files of a file transfer ([section 6](06-file-transfer.md#6-file-transfer)):
  no `..` segment, null character, UNC or device form, and the canonical path (every symbolic link and junction
  resolved) must be strictly below the canonical root. A link that leaves the root, an absolute path outside it, a
  directory, a missing file and a file that cannot be opened are refused with the same `IOException`, which does not say
  which. The guard checks and then opens: it cannot stop another process from swapping a directory for a link in
  between, so give the root to a directory that only trusted principals can write.
- **Errors are fixed text.** The file is read and checked whole before the first entry is returned: a refusal is thrown
  from the first step of the enumeration and nothing was yielded, so a consumer never holds half an inventory. No message
  quotes the file, a path, a member name or a value, and no exception keeps an inner exception that could. A read that
  fails after the file was opened (a network share that drops, a named pipe in the root, which has no length) ends in
  the same `IOException` as a file that cannot be opened. Cancellation is observed before the read, during it, and
  between entries.

| Exception | Fixed message |
|---|---|
| `IOException` | `The inventory file cannot be read. It must be a file below the inventory root that this process may open.` |
| `InvalidDataException` | `The inventory file is larger than the size limit.` |
| `InvalidDataException` | `The inventory file is not valid JSON.` / `The inventory file is not valid CSV.` |
| `InvalidDataException` | `The inventory file does not have the documented shape. Its members or columns and the types of its values are fixed.` |
| `InvalidDataException` | `An inventory entry is not valid. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.` |
| `InvalidDataException` | `The inventory file has more entries than the limit.` / `An inventory field is longer than the limit.` |
| `InvalidDataException` | `Two inventory entries have the same name. Names are compared ignoring case.` |

**The configuration source.** `AddConfigurationInventorySource()`, or with `DeviceInventoryConfigurationOptions`
(`SectionPath`, default `NetTiller:Inventory`; `Name`, default `configuration`; `MaxEntries` and `MaxFieldChars` with the
defaults and ranges of the file source), adds a `ConfigurationDeviceInventorySource` over the `IConfiguration` of the
container. It is opt-in, and `RemoveInventorySource` does not take it out; a host that wants that creates the source
itself and registers the instance.

- **Shape.** The section is an array: its children are the entries, under the keys `0`, `1`, `2`. An entry has the
  members of `DeviceInventoryEntry` and nothing else, matched ignoring case; `Name` and `Host` are required, `Port` is
  digits only, `Attributes` is a section of text pairs, and a member that holds no value is not there. A missing or empty
  section is an inventory without entries. As an environment variable a member is `NetTiller__Inventory__0__Name`.
- **No secrets.** A member that is not part of the format (a `Password`, a `Token`) refuses the whole inventory, and its
  value is never read. `Attributes` are free text that the source does not look into, so they must not hold a secret
  either. Credentials come from the credential provider or the options of the credential domain.
- **Reading and errors.** The section is read again on every call, so a reload is seen, and a listing is checked whole
  and taken as one snapshot before the first entry is returned. A reload that lands while the section is being read can
  give one listing that mixes old and new values. The entries are judged by the rules of the file source, and every
  refusal is an `InvalidDataException` with the fixed texts above (they speak of an inventory file whatever the source).
- **Raw configuration.** The source reads `IConfiguration` itself instead of bound options, because it needs the live
  section on every call and has to refuse the members that a binder would ignore.

**Configuration rules and sinks.** The line rules of configuration snapshots (`AddVolatileLineRule`,
`AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule`, their removals, `AddConfigFamilyName` and
`AddConfigFamilyPrefix`, on `IConfigRulesBuilder`) are described in [section 5](05-configuration-utilities.md#5-configuration-utilities); the
transcript sinks in [section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts) and the audit sinks in
[section 10.7](10c-health-and-audit.md#107-audit-events). Their registration and sharing rules are rows of [the seams](#the-seams).

**Platform extensions.** A package that builds a use case on NetTiller (a flow, a policy) needs data about a platform
that Core cannot interpret. It defines a sealed, immutable record that implements `IPlatformExtension` (`Key` and
`Validate(path, violations)`) and puts it on the platform; Core carries, validates and merges it and never reads what
it means. A reader asks for the type it knows with `descriptor.TryGetExtension<T>(key, out T? extension)`, a type
test that needs no reflection (a missing key, a `null` value and another type all answer `false`). The rules:

- **Key.** `[a-z][a-z0-9._-]{0,63}`: a lower-case letter, then at most 63 lower-case letters, digits, `.`, `-` and
  `_`. A package of this repository uses an undotted key; a third party prefixes its own name
  (`contoso.change-window`), so two packages never collide.
- **Validation.** `PlatformDescriptor.Validate()` checks the entries in ordinal order of the keys, after the detection
  signatures and before the agreement between the parts. A key that is not valid is reported by its position
  (`Extensions[0]`, the key is never quoted) and its value is not judged; a `null` value, and a value whose `Key` is
  not the key it is held under, are reported at `Extensions[<key>]`; then the extension validates itself under that
  path, so a bad member reads as `Extensions[<key>].Member[0]`. The `DeviceDriver` constructor throws an
  `ArgumentException` that lists the paths, so a driver with a bad extension fails when it is built. An extension's
  `Validate` is pure, uses fixed text, never quotes a value and never throws.
- **On the descriptor.** The dictionary is copied when it is assigned (a frozen dictionary that compares keys by exact
  text; `null` is empty), so the one a creator keeps cannot change a descriptor. `descriptor.WithExtension(extension)`
  returns a copy that holds one more entry or replaces the entry of the same key. A `with` expression shares the
  dictionary, so a derived descriptor inherits its extensions; one that must not assigns `Extensions` itself.
- **Attached from outside.** A package that does not own the descriptor attaches to a platform of the registry, by its
  name or an alias of its descriptor (letter case and surrounding white space do not matter). A host calls `AddPlatformExtension(platform,
  extension)`, `UpdatePlatformExtension(platform, extension)` and `RemovePlatformExtension(platform, key)` on the drivers
  scope; a package verb calls `DriverOperations.AddExtension(builder, owner, platform, extension)`, `UpdateExtension` and
  `RemoveExtension`, which record under the owner of the package. The feature key of the platform-data seam is
  `extension.<platform>.<extension key>`. A platform that another package registers before or after the call works too.
- **Add, update and remove.** For one platform and key, an add attaches when nothing holds the key; values that are the
  same instance or `Equals` are one value, and adding it again changes nothing. A different value under a key that an
  attachment holds, or any value (an equal one too) under a key that the description of the platform holds, is a problem
  of the feature log and nothing changes. An update replaces an attachment or the entry of the description (a problem when
  nothing holds the key); a removal takes out an attachment or hides the entry of the description (information when there
  is nothing to remove). A verb that is called from the builder of each credential domain attaches the same data more
  than once: a record that holds a list must therefore override `Equals` and `GetHashCode` to compare the list by content,
  because the equality a record generates compares a list by reference.
- **Attach if present.** `DriverOperations.AddExtension(builder, owner, platform, extension, attachIfPresent: true)` is
  for a package that supplies data for platforms it cannot know to be there. The extension reaches the registry only when
  a driver of the container answers to the platform name or an alias (one added with `AddAlias` included) when the
  registry is built, so the order of the calls does not matter, and one that no driver takes is left out without a
  problem. An update keeps the option, and an equal add without it makes the entry strict. Without the option, which is
  what `AddPlatformExtension` does, an extension that no driver takes stays a problem.
- **Eager checks.** The arguments are checked at the call, so the failing stack is the verb of the package:
  `null` arguments, a platform that is not a platform name (trimmed and lower-cased: letters, digits and underscores,
  starting with a letter), a key that breaks the grammar, and an extension whose `Validate` reports a problem (the message
  lists every path). The messages are fixed text and never quote the platform; the key is quoted only inside the
  `Extensions[key]` path of the message about an extension that is not valid, after the key has passed the grammar of a
  key.
- **Name-based, lazy application.** An attachment is applied when a descriptor is read; nothing is stored in a driver
  registration. An extension goes with its platform, so a driver that is removed and added again starts without one.
  Every key of a platform answers the same merged descriptor, `DeviceDriverRegistry.Default` never sees an attachment,
  `DeviceDriverRegistry.TryGetPlatform` returns the merged descriptor, and a driver that `Resolve` creates reports its own
  descriptor without them. An attachment that is in force wins over the entry the descriptor holds under the same key.
- **Order.** The verbs of the drivers scope and the `ConfigureDrivers` callbacks apply in call order.
- **Conflicts.** `DeviceDriverRegistry.VerifyExtensions()` returns a fixed message per problem: an attachment to a
  platform no driver is registered under; an attachment to a key whose driver describes another platform (the message
  names the platform to attach to; a strict attachment under an alias added with `AddAlias` is such a case); and two
  different values that reach one key of a platform under different names, for example an alias used before the driver
  was added and the platform name (the last one is used meanwhile). The validation of `NetTillerOptions` reports them
  through the same channel as the problems of the feature log: `ValidateOnStart` fails the start of the host, otherwise
  the first use of the client throws an `OptionsValidationException`. The problem that an add with another value records
  is settled with `UpdatePlatformExtension`.
- **Keyed domains.** The registry is one for the container, so an attachment from a keyed builder is seen by every
  credential domain, exactly like a driver added there. The same data from two domains is no conflict.
- **A registry the application registered.** It is used as it is and the verbs of the drivers scope are not applied to it.
  An operation would be lost without a trace, so the validation of the options fails with `N driver operation(s) were
  recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none
  of them applies. Remove that registration, or build that registry with the same drivers.` The extensions of such a
  registry are verified like any other.
- **Compatibility.** A package that calls an extension verb against an older `NetTiller.Core` fails when it binds the
  method; the version range of its package reference is the guard.
