# NetTiller — Standalone use

## 1. Standalone use in ASP.NET and the Generic Host (no workflow engine)

`NetTiller.Core`, a transport package (`NetTiller.Protocol.Ssh`, plus `NetTiller.Protocol.Telnet` for the few devices
that need it), the driver packages of the platforms of the fleet (a vendor package `NetTiller.Drivers.<Vendor>`, or the
umbrella `NetTiller.Drivers`) and, for structured output, `NetTiller.Templates.TextExtract` work in any application that
has `Microsoft.Extensions.DependencyInjection`: ASP.NET Core (minimal APIs or MVC), Generic Host workers, console apps.
They never need the workflow engine or the Durable Task Framework and do not reference either, directly or transitively
(see [section 2](02a-layering-and-feature-model.md#2-projects-packages-and-layering)). `NetTiller.Core` depends only on the dependency-injection, logging
and options packages (with configuration binding), with no ASP.NET Core, hosting or health-check package, so it runs in
every host. It contains no wire code: a device is reached only after a transport package is added to the credential
domain ([section 1.1](#11-registration)).

### 1.1 Registration

The types of the core live in `GoldBull.NetTiller.Core` (registration, options, client, builder extensions) and in its
`.Capabilities`, `.Configuration`, `.Connections`, `.Detection`, `.Drivers`, `.Exceptions`, `.Features`, `.Files`,
`.Governance`, `.Health`, `.Parsing`, `.Sessions`, `.State`, `.Structured`, `.Telemetry` and `.Transport` namespaces.
The other packages use their own namespaces: `GoldBull.NetTiller.Protocol.Ssh`, `GoldBull.NetTiller.Protocol.Telnet`, `GoldBull.NetTiller.Protocol.RestConf`,
`GoldBull.NetTiller.Templates.TextExtract`, `GoldBull.NetTiller.Drivers` and `GoldBull.NetTiller.Drivers.<Vendor>`,
`GoldBull.NetTiller.Health`, `GoldBull.NetTiller.Leasing.InMemory`, `GoldBull.NetTiller.Leasing.PostgreSQL`,
`GoldBull.NetTiller.Profiles.Port`,
`GoldBull.NetTiller.Resilience` (with `.CircuitBreaker`, `.Lockout` and `.TokenBucket`),
`GoldBull.NetTiller.Governance.<Name>` and `GoldBull.NetTiller.Testing` (with `.Contracts`). The packages export global
usings for these namespaces (repository Rule 3), so a consuming project normally needs no `using` lines for them.

This is the registration of `samples/Web/NetTiller`, which references
`NetTiller.Core`, `NetTiller.Drivers`, `NetTiller.Health`, `NetTiller.Protocol.Ssh` and `NetTiller.Templates.TextExtract`:

```csharp
// Program.cs: ASP.NET Core or Generic Host, no workflow engine anywhere.
builder.Services
    .AddNetTiller("NetTiller", validateOptionsOnStart: true)             // default credential domain, bound to the "NetTiller" section
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers())   // the vendor drivers; without a driver verb only "generic" exists
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)      // the SSH transport; host-key pins live in this section
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates())      // ParseOutput over the vendor template packs
    .ConfigureObservability(static observability => observability.AddHealthChecks());  // the NetTiller health checks

// a second, keyed credential domain with its own SSH options, so its own pins
builder.Services
    .AddNetTiller("NetTiller:Lab", serviceKey: "lab", validateOptionsOnStart: true)
    .UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true)
    .ConfigureObservability(static observability => observability.AddHealthChecks());

// NetTiller cannot add itself to the host's health check service: add the registrations (null is the default domain).
IHealthChecksBuilder checks = builder.Services.AddHealthChecks();
foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null, "lab"]))
{
    checks.Add(registration);
}
```

The drivers and the template engine belong to the whole container, so the `lab` domain has them too. The health checks
are described in [section 10.6](10c-health-and-audit.md#106-health-checks).

`AddNetTiller` (class `CoreNetTillerServiceCollectionExtensions`) has two overloads:

| Overload | Use |
|---|---|
| `AddNetTiller(this IServiceCollection, Action<NetTillerOptions>? configure = null, string? serviceKey = null)` | Programmatic options. `configure` runs each time the registration is added, in order. |
| `AddNetTiller(this IServiceCollection, string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)` | Binds `NetTillerOptions` from a configuration section (`BindConfiguration`). The container must provide `IConfiguration`; every ASP.NET Core and Generic Host application does. |

Both return an `INetTillerBuilder` (`Services`, `Name` = the service key or `null`). A blank service key is no key; a key
that contains `/` is refused with an `ArgumentException` before anything is registered
([section 1.2](#12-keyed-credential-domains)). When you call `AddNetTiller` with a
`null` literal for `configure` and also want a service key, use named arguments
(`AddNetTiller(configure: null, serviceKey: key)`): the two overloads are otherwise ambiguous.

**A session protocol is required.** `NetTiller.Core` opens no socket itself. A call in a domain that selected no session
protocol fails with a `DeviceUnsupportedException` whose fixed text says to select one with the matching `Use...Protocol`
verb (`UseSshProtocol` for SSH, `UseTelnetProtocol` for Telnet). A device type names a platform and never a protocol:
`cisco_ios` is the same key in every domain, and the protocol of a call is the one its credential domain selected. The
platform has to accept the login style of that protocol (`PlatformDescriptor.AcceptedLogins`, by default
`TransportAuthenticated`; a platform that is reached over Telnet also lists `InBandDialog`, see [the seams](02b-seams-and-a-host.md#the-seams));
a platform that does not is refused with a second fixed text, and a name that carries a protocol suffix (a base type
followed by `_ssh` or `_telnet`) is an unsupported device type. Selecting a protocol with its verb is the host's consent
to use it, a protocol of the host's own included: no option of `NetTiller.Core` gates the selection. A domain has one
session protocol, so a fleet that is reached over both SSH and Telnet uses one keyed credential domain for each
([section 1.2](#12-keyed-credential-domains)). The Telnet package keeps a switch of its own: `UseTelnetProtocol` selects
Telnet, which stays off until `TelnetOptions.Allow` is set ([section 3](03-options.md#3-options-and-validation),
[section 9](09-security-model.md#9-security-model)).

**Drivers beyond `generic` are added by the host.** `AddNetTiller` registers the `generic` platform, under the keys
`generic`, `generic_termserver` and `terminal_server`, and `endpoint_only`, the type of a device without a shell
(`DeviceDriverRegistry.Default` holds the same four keys). Every other platform comes with a vendor package and is added in `ConfigureDrivers`: `AddDefaultDrivers()` of
`NetTiller.Drivers` for all of them but the experimental Huawei ones, or the `Add...Driver` verbs of the vendors the host talks to
([vendor driver and template verbs](02a-layering-and-feature-model.md#vendor-driver-and-template-verbs)). A device type that no registered driver answers
to is refused with a `DeviceUnsupportedException` whose text ends "Drivers beyond the generic one are registered with
ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the
experimental drivers, which have Add verbs of their own." The workflow steps and the Durable Task activities need such a
driver: a host that registers them with the generic driver only fails to start, with a fixed message
([section 11](11a-registration-and-step-catalogue.md#11-workflow-steps)). A driver brings no templates: parsing the output of a vendor
needs its template pack as well.

Builder extensions return the builder they were called on. Most of them record themselves in the feature log
([the feature model](02a-layering-and-feature-model.md#the-feature-model)). The first table lists the methods of `INetTillerBuilder`; the second the verbs
of the scope builders, which a host calls inside the callback of a `Configure<Area>` opener
([builders and scopes](02a-layering-and-feature-model.md#builders-and-scopes)). A package verb needs its package to be referenced.

| Extension | Effect |
|---|---|
| `UseSshProtocol(Action<SshOptions>? configure = null)`, `UseSshProtocol(string configurationSectionName, bool validateOptionsOnStart = false)` (package `NetTiller.Protocol.Ssh`) | Selects SSH as the session protocol of the domain: the `ssh` transport factory and its `TransportDescriptor` (default port `SshOptions.DefaultPort`, else `SshOptions.DEFAULT_PORT`, 22), the SSH channel, neutral channel (`IDeviceChannelProvider`, experimental) and SCP file-transfer providers, the `ISecretsContributor` that hands the jump-host secrets to the layers that scrub text, and the `SshOptions` of the domain. A domain has one session protocol, so the call replaces the one the domain had. Calling it again for the same domain leaves one factory; the option callbacks run in order. |
| `UpdateSshProtocol(Action<SshOptions> configure)` (package `NetTiller.Protocol.Ssh`) | Changes the `SshOptions` of the domain after the selection. SSH has to be the protocol of the domain: if none was selected, or another replaced it, the call is a problem of the feature log (it fails the start of the host) and `configure` does not run. |
| `UseTelnetProtocol(Action<TelnetOptions>? configure = null)`, `UseTelnetProtocol(string configurationSectionName, bool validateOptionsOnStart = false)` (package `NetTiller.Protocol.Telnet`) | Selects Telnet as the session protocol of the domain: the `telnet` transport factory, its `TransportDescriptor` (default port `TelnetOptions.DefaultPort`, else `TelnetOptions.DEFAULT_PORT`, 23) and the `TelnetOptions` of the domain. Selecting it does not enable Telnet. |
| `UseRestConfProtocol(Action<RestConfOptions>? configure = null)`, `UseRestConfProtocol(string configurationSectionName, bool validateOptionsOnStart = false)` (package `NetTiller.Protocol.RestConf`) | Adds RESTCONF to the domain as an endpoint protocol beside the session protocol, which it does not select or replace, and registers the `IRestConfClient` of the domain ([chapter 19](19-restconf.md)). A call needs a device type: for a device that has no command line set `NetTillerOptions.DeviceType` (or `DeviceTarget.DeviceType`) to `endpoint_only`, or the call fails with `DeviceUnsupportedException` ("The device type is not configured"). |
| `UseReplayProtocol()`, `UseFakeDeviceProtocol()` (package `NetTiller.Testing`) | Test protocols with the keys `replay` and `fake` that stand in for a device on any platform: they answer from recordings or from an in-memory device, and need a `ManualTimeProvider` as the clock of the container (section 13 of `docs/dev/nettiller/testing.md`). |
| `UseCustomProtocol(string owner, TransportDescriptor descriptor, IDeviceTransportFactory factory)`, `UseCustomProtocol(owner, descriptor, Func<IServiceProvider, IDeviceTransportFactory> factory)`, `UseCustomProtocol(owner, descriptor, Func<IServiceProvider, int?> defaultPort, Func<IServiceProvider, IDeviceTransportFactory> factory)` | Selects a transport factory and its `TransportDescriptor` as the session protocol of this domain, in place of the one it had, removes the `ISecretsContributor` registrations of the domain, and records the selection with `owner` (a constant: the full name of the assembly that supplies the verb). `descriptor.Key` is the protocol key and the name of the factory. The third form reads the override of the default port once, when the container first resolves the descriptor (`null` keeps the port of the descriptor). See [transport kinds](02b-seams-and-a-host.md#a-host-end-to-end). |
| `UpdateCustomProtocol(string owner, string name, Action update)` | Runs `update`, usually a change of the options of a protocol, only while the protocol of that key is in force in the domain; if it is not, the call is a problem of the feature log and `update` does not run. |
| `UseTextExtractTemplates(Action<ITemplatesBuilder> configureTemplates, Action<TextExtractTemplateOptions>? configure = null)` (package `NetTiller.Templates.TextExtract`) | Registers the TextExtract template engine for structured output, one for the whole container (a second call replaces the first). The engine ships no template: the callback adds template packs (`AddDefaultTemplates`, or the `Add<Vendor>Templates` verbs), and `configure` names a template directory or providers. A call without any of them is valid and finds no template. A pack serves a platform only while a registered device type lists it, so it follows the removal of a driver; a template directory or a provider does not ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). |
| `AddTemplateProvider(provider)`, `AddTemplateProvider<T>()` (package `NetTiller.Templates.TextExtract`) | Adds a template provider to the sources of the template engine without replacing them, so that packages and the host can each contribute templates. It needs the engine, so the host also calls `UseTextExtractTemplates`. A provider added through the default builder is shared by every domain, one added through a keyed builder serves that domain only ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). |
| `UseOutputParser<T>()` | Replaces the `ICliOutputParser` of the domain with your own. A keyed builder registers it for its key only; a keyed client without its own parser falls back to the unkeyed one. It records nothing in the feature log. |
| `AddStructuredOutputParser<T>()`, `RemoveStructuredOutputParser<T>()`, `UpdateStructuredParseLimits(Func<StructuredParseLimits, StructuredParseLimits>)` | Adds an `IStructuredOutputParser` to the parser chain; nothing is replaced. A keyed builder adds it to the chain of its own domain, an unkeyed one to every chain. The other two verbs take a parser out of the chain and change its limits ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). |
| `UseCredentialProvider<T>()` | Registers an `IDeviceCredentialProvider` singleton. A keyed builder registers it for its key only, and a keyed client never falls back to the default provider, so credential domains cannot leak into one another. |
| `AddSecretDecoder<T>()`, `AddSecretDecoder(ISecretDecoder)`, `RemoveSecretDecoder(string scheme)` | Registers an `ISecretDecoder` that turns a secret reference in a credential (`secret:<scheme>:<reference>`) into the secret when a connection is resolved ([secret references](#secret-references)). One added through the default builder serves every domain, one added through a keyed builder serves that domain only and shadows the shared decoder of the same scheme there; two decoders for one scheme in one place are reported as a problem when the options are validated. `RemoveSecretDecoder` takes the decoders of a scheme out of the place of the builder (the shared ones for the default builder, those of the domain for a keyed one). |
| `UseLeaseCoordinator<T>()`, `UseLeaseCoordinator(IDeviceLeaseCoordinator)` | Replaces the in-process `IDeviceLeaseCoordinator` with your own, from a package or the host. The coordinator is one per container and shared by every domain (a keyed builder registers the same one), the last registration wins, and a selection made from two different builders is reported as a problem ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). |
| `UseInProcessLeases()` | Selects the in-process `IDeviceLeaseCoordinator` again, after a package or the host selected another one (a lease store included). It is the coordinator that `AddNetTiller` provides as a default group, so the verb is for going back; it has the rules of `UseLeaseCoordinator<T>()` (one coordinator for the container, the last selection wins, a selection made from two builders is a problem) and records the selection ([default groups](02a-layering-and-feature-model.md#default-groups)). |
| `UseLeaseStore<T>()`, `UseLeaseStore(IDeviceLeaseStore)`, `UseLeaseStore(owner, Func<IServiceProvider, TStore>)` | Keeps the device leases in an `IDeviceLeaseStore` instead of in the process. The call removes every registration of the store and of the coordinator, whoever made it, and registers the store and a coordinator over it: the coordinator asks the store for the slots, renews each lease at a third of its time-to-live, cancels `DeviceLease.LostToken` when a lease is lost and applies the failure policy of each request when the store cannot be reached. The store is one per container and is shared by every domain; it shares the `lease-coordinator` seam, so a later `UseLeaseCoordinator<T>()` replaces it and the rules of that verb apply (the last selection wins, a selection made from two builders is a problem). The form with a factory records `owner` (the other two record the core), and a store package writes its verb on it. |
| `UseInMemoryLeaseStore()` (package `NetTiller.Leasing.InMemory`) | Selects `InMemoryLeaseStore`, a lease store that limits the sessions of one process only ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). |
| `UsePostgreSqlLeaseStore()` (package `NetTiller.Leasing.PostgreSQL`) | Selects `PostgreSqlLeaseStore`, a lease store that limits the sessions across the workers that share one PostgreSQL database ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). |
| `UseActorProvider<T>()`, `UseActorProvider(IActorProvider)` | Selects the `IActorProvider` that tells who is calling when neither the target nor an ambient `ActorScope` names the actor ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)). One provider for the container, shared by every credential domain; it replaces a provider that the host registered in the service collection, the last selection wins, and a selection made from two builders is a problem. It is recorded on the `actor-provider` seam. |
| `UseDeviceTypeDetector<T>()`, `UseSignatureDetector()` | Selects the `IDeviceTypeDetector` of the domain (exclusive: the call replaces the one the domain had). `UseSignatureDetector()` selects the built-in `SignatureDeviceTypeDetector`, which `AddNetTiller` already selected for the default domain as a default group, so the verb is for going back after a selection of your own. A keyed domain without a detector of its own uses the one of the default builder ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection), [default groups](02a-layering-and-feature-model.md#default-groups)). |
| `UseSessionFactory<T>()` | Selects the `IDeviceSessionFactory` of the domain, in place of the built-in one. A factory selected on the default builder also serves the keyed domains that have none of their own. |
| `UseConnectRetryPolicy(Action<ConnectRetryOptions>? configure = null, bool validateOptionsOnStart = false)`, `UseConnectRetryPolicy<T>(bool validateOptionsOnStart = false)`, `UpdateConnectRetry(Action<ConnectRetryOptions> configure)` (package `NetTiller.Resilience`) | Selects the `IConnectRetryPolicy` of the domain and changes the options of the built-in one. Without one a client makes one attempt; the built-in policy also makes one until `MaxAttempts` is raised. `UpdateConnectRetry` comes after `UseConnectRetryPolicy()`: called before it, or after a policy of your own was selected, it is a problem ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)). |
| `UpdateSessionPool(Action<NetTillerOptions>)` | Changes the session pool options of the domain in code; the pool itself is internal and has no other surface ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)). It records nothing in the feature log. |
| `AddFailureClassifier<T>()`, `RemoveFailureClassifier<T>()`, `UpdateFailureClassifierOrder(params IEnumerable<Type>)` | Adds, removes and orders the classifiers of the failure chain (`FailureClassifierChain`). The chain is one for the container, shared by every domain and read when it is first resolved; a classifier type is added once, and the classifiers are asked in registration order, with no numeric priority ([the seams](02b-seams-and-a-host.md#the-seams)). |
| `ConfigureDrivers(Action<IDriversBuilder>)` | Opens the drivers scope and runs the callback at once. The driver registry is one singleton per service provider, shared by every credential domain. See [section 14](14-adding-a-platform.md#14-adding-a-driver). |
| `ConfigureGovernance(Action<IGovernanceBuilder>)`, `ConfigureConfigRules(Action<IConfigRulesBuilder>)`, `ConfigureState(Action<IStateBuilder>)`, `ConfigureObservability(Action<IObservabilityBuilder>)`, `ConfigureCapabilities(Action<ICapabilitiesBuilder>)`, `ConfigureDecorators(Action<IDecoratorsBuilder>)` (namespace `GoldBull.NetTiller.Core.Features`) | Open the scope builder of an area and run the callback at once. The verbs that supply items to the area are extension methods on the scope interface, written by the packages that supply them ([builders and scopes](02a-layering-and-feature-model.md#builders-and-scopes)). |
| `RequireFeature(seam, key)` (namespace `GoldBull.NetTiller.Core.Features`) | States that a feature has to be in force in this domain; the options validation reports it when it is not ([severities, the catalog and the start-up check](02a-layering-and-feature-model.md#severities-the-catalog-and-the-start-up-check)). |
| `RemoveDefaults()` | Takes out the removable default groups of `NetTiller.Core`: the built-in volatile-line rules of the container, and the file transcript sink and the `FleetRunner` of the credential domain of the builder (a runner that the host registered is kept). It leaves the signature detector, the in-process lease coordinator and the built-in redaction rules, and never touches the options, the validators, the clock, the telemetry or the driver registry. It records nothing itself; the remove verbs it calls do ([default groups](02a-layering-and-feature-model.md#default-groups)). |

| Scope | Verbs | Effect |
|---|---|---|
| `IDriversBuilder` (`ConfigureDrivers`) | `Add(owner, DriverDefinition)`, `Update(owner, deviceType, change)`, `Remove(owner, deviceType)`, `RemoveGroup(owner, group)`; `RemoveDriver(deviceType)`, `RemoveGroup(group)`, `AddAlias(alias, existing)`, `RemoveAlias(alias)`, `AddFileTransferCommandSet(set)`, `RemoveFileTransferCommandSet(name)`, `AddPlatformExtension(platform, extension)`, `UpdatePlatformExtension(...)`, `RemovePlatformExtension(platform, key)`, `AddDetectionSignature(platform, signature)`, `RemoveDetectionSignature(...)`, `ConfigureConfigRules(...)`; `AddPortStateProfile(platform, profile)`, `UpdatePortStateProfile(platform, profile)` (package `NetTiller.Profiles`); `AddDangerousCommandLists()`, `AddDangerousCommandLists(deviceType, list)`, `UpdateDangerousCommandLists(deviceType, list)`, `RemoveDangerousCommandLists(deviceType)` (package `NetTiller.Governance.DenyLists`, [section 4.17](04h-governance-packages.md#417-dangerous-command-lists)); the `Add...Driver` and `Remove...Driver` verbs of the vendor packages (with `AddCiscoDrivers`, `AddHuaweiDrivers` and `UpdateLinuxDriver`); `AddDefaultDrivers()`, `RemoveDefaultDrivers()`, `AddLinuxDrivers()` (package `NetTiller.Drivers`) | Add, change and remove drivers and the data attached to a platform. The vendor and umbrella verbs are listed in [vendor driver and template verbs](02a-layering-and-feature-model.md#vendor-driver-and-template-verbs) and [the umbrella package](02a-layering-and-feature-model.md#the-umbrella-package). Drivers and platform data belong to the whole container: a call from a keyed builder applies to every domain and says so as information. Removing a driver removes everything attached to its key. `ConfigureConfigRules` reaches the configuration rules from the drivers scope, for a package that ships rules with its driver, and records no "applies to every domain" finding. See [section 14](14-adding-a-platform.md#14-adding-a-driver) and [platform extensions](02a-layering-and-feature-model.md#the-feature-model). |
| `IGovernanceBuilder` (`ConfigureGovernance`; namespace `GoldBull.NetTiller.Core.Governance`) | `AddAuditSink<T>()`, `AddAuditSink(IAuditSink)`; `AddApprovalHook<T>()`, `AddApprovalHook(IApprovalHook)`; `AddCommandPolicy(Action<CommandPolicyOptions>)`, `AddCommandPolicy<T>()`, `AddCommandPolicy(ICommandPolicy)`; `AddSessionWriteGate<T>()`, `AddSessionWriteGate(ISessionWriteGate)`; `AddConnectionGuard<T>()`, `AddConnectionGuard(IConnectionGuard)`; `AddOperationFilter<T>()`; and a `Remove...` verb for each (a policy added with a callback has no type to name and cannot be removed). Of packages: `AddPolicyEngine`, `AddCallbackApproval`, `AddHashChainedAudit`, `AddTokenBucket`, `AddCircuitBreaker`, `AddLockoutGuard`, each with a `Remove...` verb, and `Update...` for the policy engine, the token bucket, the circuit breaker and the lockout guard | Audit sinks receive one `AuditEvent`, without free text, for every operation and for every refusal by governance ([section 10.7](10c-health-and-audit.md#107-audit-events)). An approval hook approves or refuses an operation before anything is opened; hooks are asked in registration order, the first denial wins, and a hook that throws or does not answer within `ApprovalTimeout` denies ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). A command policy judges the commands of a request, with the `PolicyContext` of the call, next to the pre-flight: the options form is the reference policy over deny and allow patterns on the linear-time regex engine (patterns are checked when added), the others take your own `ICommandPolicy`; all policies must allow. A session write gate judges the exact text a session writes for its caller, inside the session, so it also covers what runs on a leased session and inside the steps and activities of the product ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)). A connection guard is asked before every attempt to connect and told how the attempt ended: the seam of a rate limit, a circuit breaker or a lockout guard ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). An operation filter (`INetTillerOperationFilter`) wraps every operation, in registration order ([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters)). All of it is shared by every domain. The gate and the guard are opt-in: `NetTiller.Core` ships their contracts and no implementation, and the optional packages supply some ([the seams](02b-seams-and-a-host.md#the-seams), [sections 4.15 to 4.20](04h-governance-packages.md#415-optional-governance-packages)). |
| `IConfigRulesBuilder` (`ConfigureConfigRules`; namespace `GoldBull.NetTiller.Core.Configuration`) | `AddVolatileLineRule(VolatileLineRule)`, `AddSecretLineRule(SecretLineRule)`, `AddStatefulSecretLineRule(StatefulSecretLineRule)`, `AddFamilyVolatileLineRule(FamilyVolatileLineRule)`, each with its `Remove...` verb; `AddConfigFamilyName(deviceType, family)`, `AddConfigFamilyPrefix(prefix, family)`; `AddBuiltInVolatileLineRules()`, `RemoveBuiltInVolatileLineRules()` | A volatile-line rule leaves a line out of the configuration hash, for one device type, for every device type, or for a config family (a family rule refuses `ConfigFamilyId.All`). A secret-line rule masks the secret of a line in redacted text; a stateful one follows the lines of a block through an `IStatefulSecretLineScan`, which can only mask. A family rule has no owner of its own: two packages that add the same family and pattern share one rule, and either removal takes it out. The family switches send a device type name or name prefix to a config family; switching one to a second family is a problem. All rules are shared by every credential domain and are checked when they are added ([section 5](05-configuration-utilities.md#5-configuration-utilities)). The two built-in verbs take out and put back the default group of volatile-line rules; the built-in redaction rules cannot be removed ([default groups](02a-layering-and-feature-model.md#default-groups)). |
| `IStateBuilder` (`ConfigureState`; namespace `GoldBull.NetTiller.Core.State`) | `AddStateSource<TSource>()`, `RemoveStateSource<TSource>()`, `UpdateStateSourceOrder(deviceType, names...)`; `AddInventorySource<TSource>()`, `AddInventorySource(source)`, `AddConfigurationInventorySource()`, `AddConfigurationInventorySource(DeviceInventoryConfigurationOptions)`, `RemoveInventorySource<TSource>()`, `RemoveInventorySource(source)`; `AddNetBoxInventorySource` and `AddNautobotInventorySource` of the [inventory packages](20-inventory.md) | State sources and inventory sources, shared by every domain; `UpdateStateSourceOrder` sets the order in which the sources of a device type are tried ([the seams](02b-seams-and-a-host.md#the-seams)). An inventory source lists the devices of a fleet that lives outside NetTiller; it is read through `InventorySourceRegistry`. The configuration source is described in [section 1.4](#14-configuration). |
| `IObservabilityBuilder` (`ConfigureObservability`) | `AddTranscriptSink<T>()`, `AddTranscriptSink(ISessionTranscriptSink)`, `RemoveTranscriptSink<T>()`, `RemoveTranscriptSink(sink)`, `AddFileTranscriptSink()`, `RemoveFileTranscriptSink()` (namespace `GoldBull.NetTiller.Core.Telemetry`); `AddHealthChecks(Action<NetTillerHealthOptions>? configure = null)`, `RemoveHealthChecks()`, `AddFeatureHealthCheck<T>(owner, name, failureStatus, tags)` (package `NetTiller.Health`) | A transcript sink receives the transcript of every session of the domain: a keyed builder adds it to its own domain, the default builder to every domain. One sink of each type per domain; several sinks, or a sink and `SessionLogDirectory`, are written by a composite ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)). `AddHealthChecks` registers the NetTiller health checks ([section 10.6](10c-health-and-audit.md#106-health-checks)). The file sink of `SessionLogDirectory` is a default group of each credential domain: `AddFileTranscriptSink` and `RemoveFileTranscriptSink` put it back and take it out for the domain of the builder only ([default groups](02a-layering-and-feature-model.md#default-groups)). |
| `ICapabilitiesBuilder` (`ConfigureCapabilities`) | `AddCapabilityProvider<TCapability, TProvider>()` | Registers a provider of a facility of a device lease ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). Management protocols are meant to arrive as capabilities of this scope. |
| `IDecoratorsBuilder` (`ConfigureDecorators`) | `AddRecording()`, `AddFaultInjection(FaultPlan)` (package `NetTiller.Testing`) | Wrap every transport of the credential domain. The decorator added first is the outermost, and a second call of one for a domain changes nothing. `AddRecording` writes an NDJSON transcript of each connection under `SessionLogDirectory/recordings`. The folder is created at each connect, so a folder that cannot be created fails the connect with the I/O exception of the platform and no session runs unrecorded; a domain without a directory, or with `RedactCommandOutput`, is refused; a write that was sent is recorded even when its token is cancelled afterwards. `AddFaultInjection` needs a `ManualTimeProvider`. For either verb, a session factory registered by type or instance is a problem of the feature log, and if the session factory of the domain does not take its transport factories from the container (a keyed domain that shares a session factory selected on the default domain, or a host factory that builds its own transports), resolving it fails with an `InvalidOperationException` whose fixed text names the domain ([section 13.11](13-testing-your-app.md#1311-recording-and-replaying-a-session), [section 13.13](13-testing-your-app.md#1313-fault-injection)). |
| `ITemplatesBuilder` (the callback of `UseTextExtractTemplates`; namespace `GoldBull.NetTiller.Core.Parsing`) | `AddPack(owner, pack)`, `RemovePack(owner, packId)`, `UpdateTemplate(owner, platform, templateName, content)`, `RemoveTemplate(owner, platform, templateName)`; `Add<Vendor>Templates()` and its siblings (vendor packages); `AddDefaultTemplates()`, `RemoveDefaultTemplates()` (package `NetTiller.Drivers`) | Template packs and single templates of the engine, which implements the interface (the core does not). It belongs to the whole container ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output), [vendor driver and template verbs](02a-layering-and-feature-model.md#vendor-driver-and-template-verbs)). |

Everything is registered with `TryAdd*`, or applied once by the default set, so calling `AddNetTiller` again (for the same or another key) never duplicates
a registration and never brings back a default group that was removed, and an application can pre-register its own implementation of a seam (for example a fake
`INetTillerClient`, or an `IDeviceSessionFactory` in tests) to keep it. The shared singletons are the lease coordinator
that limits the sessions to a device (replaced with `UseLeaseCoordinator`, or by a coordinator over a store with `UseLeaseStore`), the driver model that the drivers verbs change (registered as an instance) and the driver registry built from it, the failure classifier chain, the device type detector
(until a domain selects its own), the state-source and inventory-source registries, the configuration normalizer, the feature catalog, the counter that numbers the audit events, the instruments and health counters, `TimeProvider.System` and the options validators. `ILogger`, `IMeterFactory`, `ICliOutputParser`,
`IDeviceCredentialProvider` and `IActorProvider` are optional and used when present.

The first `AddNetTiller` of a service collection also puts the default groups of `NetTiller.Core` in force, before any
verb of the host: for the container the built-in volatile-line rules, the built-in redaction rules, the signature
detector and the in-process lease coordinator, and for each credential domain (once for each service key) the file
transcript sink and a `FleetRunner`. `RemoveDefaults()` takes out the ones that can be removed that way; the redaction
rules cannot be removed, and the detector and the coordinator are replaced by selecting another
([default groups](02a-layering-and-feature-model.md#default-groups)).

### 1.2 Keyed credential domains

A **credential domain** is one `NetTillerOptions` instance plus the client built on it: one set of credentials,
timeouts, limits and session settings, one session protocol, and, through its protocol package, one set of host-key pins
or one Telnet opt-in. Without a service key the registration is the default domain (`IOptions<NetTillerOptions>`, `INetTillerClient`).
With a service key the services are keyed singletons and the options name **equals** the service key
(`IOptionsMonitor<NetTillerOptions>.Get(key)`), so the options name, the configuration section owner and the resolution
key always agree. The options of `UseSshProtocol` and `UseTelnetProtocol` on a keyed builder have the same name. Resolve a keyed
client with `[FromKeyedServices("lab")] INetTillerClient` or
`provider.GetRequiredKeyedService<INetTillerClient>("lab")`.

A service key must not contain `/`, because it is the prefix of the names of the steps and activities of its domain and
`/` separates the segments of a name: `AddNetTiller` throws an `ArgumentException` of fixed text before it registers
anything. A blank key is no key. Each domain has its own client, endpoint resolver, structured-parser chain,
`FleetRunner` and file transcript sink. A keyed domain never falls back to the default one for its credential provider,
session protocol or connect retry policy; it does fall back for the output parser and the device type detector, and it
uses a session factory selected on the default builder when it has none of its own. The drivers, the template engine,
the lease coordinator, the actor provider and the governance items are shared by every domain.

The `NetTillerOptions` are read **once**, when the client is first resolved; a later configuration reload does not
change an existing client. The options of the protocol packages are different: a transport reads its `SshOptions` or
`TelnetOptions` from `IOptionsMonitor<T>` each time it opens a connection, so a reload applies to the next connection.
The one exception is `DefaultPort`: the `TransportDescriptor` of the protocol carries it, and the container reads it
**once**, when the first service of the domain that needs the descriptor (the client, the `IDeviceEndpointResolver`, a
step or activity class) is resolved. A later change of `DefaultPort` is not followed, and a failure of the options of the
protocol (an out-of-range `DefaultPort`, a `Strict` jump host without a pin, a section-bound `UseSshProtocol("...")` in a
container without `IConfiguration`) surfaces at that first resolution, not at the first connect.
Two domains that reach the same device share its session limit: the lease coordinator is one singleton, keyed by device
identity ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).

### 1.3 Using the client

```csharp
app.MapPost("/devices/{name}/show", async (string name, ShowRequest body, INetTillerClient client, CancellationToken ct) =>
{
    DeviceTarget target = inventory.Resolve(name);   // resolve NAMES to targets yourself; see the security note below
    CommandResult result = await client.SendCommandAsync(target, body.Command, new CommandOptions { ParseOutput = true }, ct);
    return Results.Ok(new { result.Output, result.Parsed, result.ParseError });
});

app.MapGet("/lab/{name}/version", async (string name, [FromKeyedServices("lab")] INetTillerClient lab, CancellationToken ct) =>
    (await lab.SendCommandAsync(inventory.Resolve(name), "uname -sr", null, ct)).Output);
```

A `BackgroundService` receives `INetTillerClient` by constructor injection the same way. Always pass the request's
cancellation token (`HttpContext.RequestAborted`, bound automatically to a `CancellationToken` parameter): a client
that hangs up cancels the operation, and a cancelled call releases its device slot.

Because NetTiller connects to whatever target it is handed, never build a `DeviceTarget` from an untrusted host string.
Resolve inventory names to hosts yourself, as `samples/Web/NetTiller` does (`DeviceInventory`), or as the standalone
integration project does (its `StandaloneApp` takes the host from the route and the port from the query only because
the target is a loopback test server).

| Type | Role |
|---|---|
| `INetTillerClient` | One-shot facade: every call resolves credentials, takes a slot on the device, connects, runs, disconnects. Thread-safe singleton. See [section 4](04a-client-and-sessions.md#4-sessions-the-client-api-and-parsing). |
| `INetTillerDeviceClient` | The other half: `OpenAsync` returns a `DeviceSessionLease` that the caller holds ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). The client of `AddNetTiller` implements both interfaces and both resolve to the same instance. |
| `DeviceTarget(string Host, int? Port = null, string? DeviceType = null, string? Name = null, DeviceCredentials? Credentials = null, string? DeviceKey = null)` | What callers address. A non-blank `Host` wins over `NetTillerOptions.Host`; a `null` port or device type falls back to the options. `Name` is diagnostic only. `Credentials` is in-process only. `DeviceKey` (at most 512 characters) is a stable identity, such as a CMDB key, under which the sessions to the device are counted; without it the identity is the resolved `host:port`. The init-only member `EnterSequence` (the characters or `CR`, `LF` or `CRLF`) sets the Enter key for this device, above the settings of the domain and the driver ([Enter sequence](03-options.md#enter-sequence)). The init-only member `Actor` (an `OperationActor`) names who the call is made for; it is in-process data like `Credentials` and takes part in the value equality of the target ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)). |
| `OperationActor`, `ActorScope`, `IActorProvider` | Who is calling: an identity and roles that the caller asserts, an ambient scope that names the actor of every call made inside it, and the provider of a host that knows the caller. Governance reads the actor; NetTiller does not verify it ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)). |
| `FleetRunner` | Runs one operation on many targets with a bounded number in flight, one result per target. `AddNetTiller` registers one for each credential domain, over the client of that domain (keyed like the client); a runner can also be built over an `INetTillerClient` by hand ([section 4.14](04g-connection-guard-dry-run-and-fleet.md#414-the-fleet-runner)). |
| `DeviceCredentials(Username, Password, PrivilegedModeSecret, PrivateKey, PrivateKeyPassphrase)` | Credentials for one device. `ToString()` prints `DeviceCredentials { redacted }`. |
| `IDeviceCredentialProvider` | `ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken)`. For per-device vault lookups. Return `null` to fall back to the options. |
| `ISecretDecoder` | `string Scheme` and `ValueTask<string?> DecodeAsync(string reference, CancellationToken)`. Turns a secret reference in a credential into the secret ([secret references](#secret-references)). |
| `IDeviceSessionFactory` | The lower-level seam: `ConnectAsync(DeviceConnectionOptions, ct)` returns a prepared `DeviceSession`. |
| `IDeviceEndpointResolver` | `bool TryResolve(DeviceTarget target, out DeviceEndpoint? endpoint)` (`DeviceEndpoint(Host, Port)`). Answers where a call for a target goes, by the port rule below, for the layers above the client (the workflow steps and the Durable Task activities use it to compare a request with the configured target and to report the port). One per credential domain, registered by `AddNetTiller`; it judges neither the device type nor the credentials. |
| `TransportDescriptor` | The declarative description of the session protocol of a domain (identity, default port, what the credentials must hold, where the login takes place, what the connection can carry). Registered by the verb that selects the protocol ([transport kinds](02b-seams-and-a-host.md#a-host-end-to-end)). |

**Resolution rules** (all checked before anything is opened). The host and the device type come from the target, else
from the options, else the call fails (`DeviceConnectionException` for a missing host, `DeviceUnsupportedException`
for a missing or unregistered device type). The session protocol is the one the credential domain selected: a domain
without one, and a platform that does not accept the login style of that protocol, are refused with a
`DeviceUnsupportedException` of fixed text (the device type is judged first, then the protocol, then the port). The port is the target's, else `NetTillerOptions.Port`, else the
`DefaultPort` of the options of the protocol (`SshOptions.DefaultPort`, `TelnetOptions.DefaultPort`), else the constant of
the protocol package (`SshOptions.DEFAULT_PORT` 22, `TelnetOptions.DEFAULT_PORT` 23), else the call is refused with a
`DeviceConnectionException` ("The device port is not configured, and the session protocol of this credential domain has
no default port. Set DeviceTarget.Port or NetTillerOptions.Port."). `NetTiller.Core` holds no port number: the protocol
package declares its default in the `TransportDescriptor`, and `IDeviceEndpointResolver` applies the same rule for the
layers above the client. A port outside 1 to 65535 is a `DeviceConnectionException`.

**Credential precedence** is `DeviceTarget.Credentials`, then the credential provider, then `NetTillerOptions`. The
first source that supplies a `DeviceCredentials` replaces the lower ones **entirely** (user name, password, enable
secret and key material together), so a caller's user name is never combined with another source's password. Supply
the enable secret in the same object. `DeviceCredentials` has no key *path*: `NetTillerOptions.PrivateKeyPath` applies
only when neither a target nor a provider supplied credentials. What the credentials must hold is decided by the
descriptor of the session protocol, not by the device type: over SSH a user name and one of password, private key or key
path are required (`DeviceAuthenticationException` otherwise); over Telnet a password is required, the user name is
optional, and a private key or key path is refused (`DeviceUnsupportedException`, with a fixed text that names no
protocol). A custom protocol declares its own requirements, or none, and then validates what it needs in its factory.

```csharp
internal sealed class VaultCredentialProvider(IVaultClient vault) : IDeviceCredentialProvider   // IVaultClient is illustrative
{
    public async ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default)
    {
        VaultSecret secret = await vault.GetAsync($"network/{target.Host}", cancellationToken);
        return new DeviceCredentials(Username: secret.User, Password: secret.Password, PrivilegedModeSecret: secret.PrivilegedModeSecret);
    }
}

builder.Services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").UseCredentialProvider<VaultCredentialProvider>();
```

#### Secret references

A credential does not have to hold the secret. The password, the enable secret, the private key and the key passphrase can each
be a **reference** that a registered `ISecretDecoder` turns into the secret when a connection is resolved, so the options, the
target and the data that carries them hold where the secret is and not the secret. Core ships no decoder: what a decoder may read
(a vault, an environment variable, a file) is a decision of the host. The decoders for environment variables and files are not
types of Core either; the sample (`samples/NetTiller/ThirdPartyExtension`) has them as samples, which a host copies and
fits to what it decides a decoder may read ([the sample](02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample)):

- **`EnvironmentSecretDecoder`** (scheme `env`): the reference is the name of an environment variable. It reads only a
  name that starts with a prefix (`NETTILLER_` unless the decoder is given another, compared ordinally); any other name, a
  name that cannot be a variable (it holds `=` or a control character), a variable that is not set and one that is empty
  are unknown, so `secret:env:HOME` fails with the fixed text of a decoder that has no value and does not even ask the
  environment.
- **`FileSecretDecoder`** (scheme `file`): the reference is the name of a file inside one directory that the decoder is
  given; the sample registers it only when the host passes one (`AddSampleFileSecrets`). A name with a path separator, a rooted path, `.`, `..`, a
  control character or an invalid file-name character, a missing file and a symbolic link are unknown. It reads the file
  as UTF-8 and removes exactly one final line break (`\r\n` or `\n`), because Core does not trim. Any other failure to
  read is an `IOException` with fixed text that quotes neither the name nor the path.

```json
{ "NetTiller": { "Username": "automation", "Password": "secret:vault:network/core-routers" } }
```

```csharp
internal sealed class VaultSecretDecoder(IVaultClient vault) : ISecretDecoder   // IVaultClient is illustrative
{
    public string Scheme => "vault";

    // null: the reference is unknown. Throw only when the vault itself fails. Never log the reference or the value.
    public async ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) =>
        await vault.TryReadAsync(reference, cancellationToken);
}

builder.Services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").AddSecretDecoder<VaultSecretDecoder>();
```

- **The marker is the whole value.** A value is a reference only when its whole text has the form
  `secret:<scheme>:<reference>`: the prefix `secret:` in lower case, a scheme of 1 to 32 characters (a letter, then letters,
  digits or hyphens; matched ignoring case, declared in lower case by the decoder), a second colon, and a reference that is not
  empty (everything after the second colon, exactly as written, colons included). Anything else is a **literal and is never
  touched**: `env:HOME`, `file:/etc/key`, `p4ss-secret:vault:x`, `Secret:vault:x`, ` secret:vault:x`, `secret:vault:` and
  `secret:bad_scheme:x` are all passwords as they stand. The price of an unambiguous marker is that a literal password that
  really has the form `secret:<letters>:<text>` cannot be used; it is refused as a reference with no decoder.
- **Where it applies.** The four members of the credentials the call uses, whichever source supplied them: the target's
  `Credentials`, the result of the `IDeviceCredentialProvider`, or `NetTillerOptions`. Only the source that was chosen is
  decoded (a reference in a source that lost is neither decoded nor reported). The user name, `PrivateKeyPath` and the commands of
  a configuration are never decoded. The credentials are checked first and decoded after that, so a call that is refused anyway
  (no user name, a key over Telnet) queries no decoder. Each reference is decoded **once for each resolution**, that is once for
  each call of the client and once when a lease is opened, never once for each command of a lease; nothing is cached by Core
  (a decoder may cache, and decides when a value is stale), so a rotated secret is used by the next call. With the session pool,
  a rotated value is a different set of credentials and gets a session of its own.
- **A reference without a decoder fails.** It is never sent to a device as a password. A host that has no decoder for the scheme
  gets the failure below, also when it registered no decoder at all.
- **What a decoder returns.** The value is used exactly as returned (Core neither trims nor changes it; a decoder that reads a
  file removes the final line break itself). It is refused when it is `null` or empty, when it is longer than **4096 characters**
  (a private key: **65536**), or when it holds a control character or a line break (a private key is text of several lines, so it
  may hold line breaks and no other control character; the Unicode line and paragraph separators are refused in every member).
  These checks apply to decoded values only; a literal is never checked.
- **The failure.** An unknown scheme, a decoder that has no value, a decoder that throws, and a value that breaks a rule above are
  a `DeviceAuthenticationException` (`AuthenticationFailed`, not retriable, no state impact: the failure of a credential that the
  library itself finds missing) with a fixed text that names the scheme and the credential member
  (`The secret decoder for the scheme 'vault' has no value for the Password of the device credentials.`) and nothing else: not the
  reference, not the value, and not the exception of the decoder, which is not kept as the inner exception because its text and
  stack can quote the reference. A cancellation of the caller passes through as a cancellation. The call fails before a lease is
  taken or a socket is opened. (A credential provider that throws is different: its exception reaches the caller unchanged.)
- **Domains.** A decoder added through the default builder is registered without a key and serves every credential domain. One
  added through a keyed builder serves that domain only, so a vault identity does not leak into another domain. The two merge, as
  the structured parsers do, and a decoder of the domain **shadows** the shared decoder of the same scheme in that domain only.
  A type is registered once for each of the two; an instance is registered once by reference, and two instances of one type are
  both registered (give them different schemes), as are a type and an instance of that type.
- **Problems are reported, not settled by order.** Two decoders for one scheme in the same place (both shared, or both of one
  domain) and a scheme that breaks the grammar (`[a-z][a-z0-9-]{0,31}`) are reported with fixed text when the options are
  validated, next to the other problems of the options (`ValidateOnStart` fails the start of the host; otherwise the first use of
  the client throws an `OptionsValidationException`); until they are settled neither decoder answers for the scheme. The report
  is read from the decoders the container creates, because the scheme of a decoder registered by type is known only then, so a
  decoder is created while the options are validated and its constructor must not read `NetTillerOptions` or resolve the client.
- **Scrubbing.** The decoded values are held by the session like literal ones: the password and the enable secret that the
  session types, and also the private key and its passphrase (which the session never types; literal ones are scrubbed as well), are masked (`********`) in the transcript and in the text of the exceptions of the session. No log line, span
  tag or metric tag carries a reference or a decoded value: Core logs none, and `NetTillerLogHygieneTests` and
  `SecretDecoderLogHygieneTests` keep it so. The records that hold credentials keep their redacted `ToString`.
- **Not covered.** The commands of a configuration (`ConfigChangeV2.Commands`, `SendConfigAsync`) are not decoded: a secret in a
  command is still cleartext in workflow history and in the device echo ([section 9](09-security-model.md#9-security-model)). The credentials of a
  **jump host** (`SshOptions`) are literals. A caller that builds a `DeviceConnectionOptions` itself and opens a session through
  `IDeviceSessionFactory` passes values, not references: only the client resolves them. The step layer's scrubber knows
  the text of the options, which for a reference is the reference and not the secret. And what a decoder keeps in memory, or logs
  on its own, is the decoder's.

### 1.4 Configuration

```json
{
  "NetTiller": {
    "DeviceType": "cisco_ios",
    "Username": "automation",
    "ConnectionTimeout": "00:00:15",
    "Ssh": {
      "HostKeyVerification": "Strict",
      "HostKeyFingerprints": {
        "core-sw1.example.net": "SHA256:<43 base64 characters>",
        "192.0.2.10@2222": "SHA256:<43 base64 characters>"
      }
    },
    "Lab": { "Username": "lab", "Ssh": { "HostKeyVerification": "Strict", "HostKeyFingerprints": {} } },
    "Inventory": [
      { "name": "core-sw1", "host": "core-sw1.example.net", "deviceType": "cisco_ios", "attributes": { "site": "ams" } },
      { "name": "lab-r1", "host": "192.0.2.10", "port": 2222, "credentialDomain": "lab" }
    ]
  }
}
```

Put `Password`, `PrivilegedModeSecret` and key material in user secrets, environment variables or a secret store, never in a
committed file. The `Ssh`, `Lab` and `Inventory` children of the `NetTiller` section are ignored when the
`NetTillerOptions` of the default domain are bound. `UseSshProtocol("NetTiller:Ssh")` binds the `Ssh` child to the
`SshOptions` of the default domain, and `AddNetTiller("NetTiller:Lab", serviceKey: "lab")` with
`UseSshProtocol("NetTiller:Lab:Ssh")` binds the options of the second domain. A `cisco_ios` default needs its driver to
be registered ([section 1.1](#11-registration)). Host-key pin syntax and the configuration-binding caveats are in
[section 3](03-options.md#3-options-and-validation).

**Inventory from configuration.** `ConfigureState(state => state.AddConfigurationInventorySource())` adds an inventory
source named `configuration` that lists the devices of the array under `NetTiller:Inventory`. It is opt-in and needs
`IConfiguration`. `DeviceInventoryConfigurationOptions` changes the `SectionPath`, the `Name` (1 to 64 letters, digits,
dots, hyphens or underscores), `MaxEntries` (10,000 by default, 1 to 1,000,000) and `MaxFieldChars` (1024, 16 to
65,536).

- **Members** of an entry, matched ignoring case: `name` and `host` (required), `port` (1 to 65535), `deviceType`,
  `credentialDomain`, `deviceKey`, `enterSequence` (the Enter key of the device, [Enter sequence](03-options.md#enter-sequence)) and `attributes` (a map of text values).
- **No secrets.** An entry holds no credential. Any other member, a password included, refuses the whole listing, and its
  value is not read. Do not put a secret in `attributes` either.
- **Reload.** The section is read at every listing, so a configuration reload is seen.
- **All or nothing.** A section of the wrong shape, an invalid entry, two entries with one name, too many entries or a
  field that is too long throws an `InvalidDataException` of fixed text, and no entry is listed.
- The remove verbs do not take out a source that this verb registered.

A host reads the sources through `InventorySourceRegistry`; NetTiller calls no source by itself
([inventory sources](02b-seams-and-a-host.md#a-host-end-to-end)).

### 1.5 Samples

| Sample | Shows |
|---|---|
| `samples/Web/NetTiller` | Standalone ASP.NET Core minimal API and a `BackgroundService` backup loop: two credential domains (the default one and the keyed `lab`), every vendor driver and template pack of the umbrella package, `INetTillerClient` in endpoints, parsing, config snapshots, health checks. Its restore graph contains no workflow-engine and no Durable Task package. It is a demo only: nothing under `src/` and no NetTiller test project depends on it, and its own HTTP endpoints are not covered by any automated test. The proof that the standalone surface works without the workflow engine lives in `test/nettiller/Integration/Standalone`. |
| `samples/Web/NetTillerWorker` | The workflow-engine counterpart: a Workflow worker hosting the steps and workflows of [sections 11 and 12](11a-registration-and-step-catalogue.md#11-workflow-steps), dispatching over a remote `Workflow.Api` deployment's store plane (`AddHttpWorkflowStore`), the same pattern `samples/Web/WorkflowWorker` uses. |
| `samples/Web/NetTillerDTFxWorker` | The Durable Task counterpart; see [the DTFx guide](../dtfx/index.md). |
| `samples/NetTiller/QuickStart` | Console: register, connect to an in-memory device, run a command and parse the output. |
| `samples/NetTiller/GovernedChanges` | Console: command policy, approval, dry run, session write gate and a verified audit chain. |
| `samples/NetTiller/FleetAndInventory` | Console: one command across the devices of an inventory source, with one failure reported. |
| `samples/NetTiller/ArchiveAndCompliance` | Console: a Git configuration archive, drift and a rule pack. Needs `git`. |
| `samples/NetTiller/FileTransfer` | Console: SCP upload and download with hash verification. Needs a container engine. |
| `samples/NetTiller/NetConfAndRestConf` | Console: NETCONF over TLS and RESTCONF against real servers. Needs a container engine. |
| `samples/NetTiller/ThirdPartyExtension` | Not a host but a library: a set of verbs written the way a package outside this repository writes them. An in-memory loopback transport and platform, and one verb for each of the seams it shows (port-state profile, file-transfer command set, template provider, configuration line rules, transcript and audit sinks, approval hook, command policy, session write gate, connection guard, inventory source, secret decoders), each checked through the real client by `test/nettiller/Samples/NetTiller.Sample.Tests/NetTiller.Sample.Tests.csproj`. The write gate and the connection guard are its two verbs on `IGovernanceBuilder` that call the verb of the core and record nothing of their own. It references `NetTiller.Core`, `NetTiller.Profiles` and `NetTiller.Templates.TextExtract` and nothing else ([a third-party package: the sample](02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample)). |
| `samples/NetTiller/Workflow/ThirdPartyExtension` | A package of the same kind that contributes a workflow step on top of the sample library (`AddNetTillerSampleSteps`), checked by `test/nettiller/Samples/NetTiller.Sample.Workflow.Steps.Tests/NetTiller.Sample.Workflow.Steps.Tests.csproj` ([section 18](18-satellite-authoring.md#18-satellite-authoring-guide)). |
| `samples/NetTiller/DTFx/ThirdPartyExtension` | The Durable Task counterpart: contributes an activity (`AddNetTillerSampleActivities`), checked by `test/nettiller/Samples/NetTiller.Sample.DTFx.Activities.Tests/NetTiller.Sample.DTFx.Activities.Tests.csproj` ([section 18](18-satellite-authoring.md#18-satellite-authoring-guide)). |
