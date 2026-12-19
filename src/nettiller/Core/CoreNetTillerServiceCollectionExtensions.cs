// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The state-source seam is experimental; NetTiller.Core registers, validates and lists it itself.
#pragma warning disable GBNP0003 // The endpoint model is experimental; NetTiller.Core registers its registry.

using System.Diagnostics.Metrics;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Extension methods for registering NetTiller in a dependency-injection container (ASP.NET Core, Generic Host, console).
/// </summary>
/// <remarks>
/// <para>
/// Each call registers one <b>credential domain</b>: an <see cref="INetTillerClient"/> bound to one <see cref="NetTillerOptions"/>
/// instance. Without a service key the registration is the default (unkeyed) one and
/// reads <c>IOptions&lt;NetTillerOptions&gt;</c>; with a service key the client is a keyed singleton that reads the named
/// options whose name equals the key (<c>IOptionsMonitor&lt;NetTillerOptions&gt;.Get(key)</c>), so the options name, the
/// configuration section owner, and the resolution key always agree. A service key holds no slash, because the key is the prefix of the names of the steps and activities of its domain, and the slash separates the segments of a name: a key with a slash is
/// refused with an <see cref="ArgumentException"/> before anything is registered, and a blank key is no key. The options are read once, when the client is first
/// resolved.
/// </para>
/// <para>
/// Everything is registered with <c>TryAdd*</c>, so calling <c>AddNetTiller</c> again (for the same or another key) never duplicates
/// a registration, and an application can pre-register its own implementation (for example a fake
/// <see cref="INetTillerClient"/> in tests) to keep it. The registrations shared by all keys are singletons: the
/// driver registry (built from the driver model that the first call seeds with the generic driver of the library, and that
/// <see cref="NetTillerBuilderExtensions.ConfigureDrivers"/> changes: a host adds the drivers of its platforms with the <c>Add...Driver</c> verbs or with <c>AddDefaultDrivers</c>), the instruments, <see cref="TimeProvider"/>, and the options
/// validators (the second reports the problems of the extensions attached to platforms, and of the driver operations that a registry of the application leaves unused). The
/// catalog of the features (<see cref="FeatureCatalog"/>) is registered too, so it resolves from every host that called <c>AddNetTiller</c>; it starts with the records of the default groups, which the first call writes, and then holds what the verbs of the host
/// record; the first record also registers the validator that reports the problems of the feature log. <c>ILogger</c>, <c>IMeterFactory</c>, <see cref="ICliOutputParser"/>, and
/// <see cref="IDeviceCredentialProvider"/> are optional and resolved when present, and so is <c>ILogger&lt;T&gt;</c>. Each domain also has a <see cref="StructuredOutputParserChain"/> (see
/// <see cref="NetTillerStructuredParserBuilderExtensions.AddStructuredOutputParser{T}"/>), built when it is first
/// resolved from the structured parsers registered for the domain and for no key, and the adapter of its
/// <see cref="ICliOutputParser"/>. The detector of device types (<see cref="IDeviceTypeDetector"/>) is registered over
/// the driver registry
/// and is kept when the application registered its own, and a domain selects another one with <see cref="DetectorBuilderExtensions.UseDeviceTypeDetector{T}"/>; a keyed domain can have a detector of its own, and falls back to the shared one. Every domain also has a connect retry policy
/// (<see cref="IConnectRetryPolicy"/>), which allows one attempt, so a plain client never repeats a connect; a package or a host that wants a repeat registers a policy for the domain (the NetTiller.Resilience package has one, with a verb). It has a session factory too
/// (<see cref="ConnectBuilderExtensions.UseSessionFactory{T}"/>); the client keeps the retry loop and resolves both, the detector and the normalizer from the container.
/// </para>
/// <para>
/// The client registered here is also the <see cref="INetTillerDeviceClient"/> of its credential domain: both services resolve to the same instance (keyed by the same service key), so a session lease and a one-shot call to
/// one device count against the same limit of sessions. An application that registered its own <see cref="INetTillerClient"/> (a fake) keeps it; asking such a container for <see cref="INetTillerDeviceClient"/> fails with
/// <see cref="InvalidOperationException"/> and fixed text, unless the application registered that service too. The capability providers that plugins register (<see cref="Capabilities.NetTillerCapabilityBuilderExtensions.AddCapabilityProvider{TCapability, TProvider}"/>)
/// are shared by every domain and are asked, in registration order, when a lease is asked for a facility.
/// </para>
/// <para>
/// A client owns resources only when the options switch on the session pool (<see cref="NetTillerOptions.SessionPoolEnabled"/>): the container disposes the client with the provider, and the sessions that the pool keeps are closed
/// then, each with the close bound of <see cref="NetTillerOptions.SessionCloseTimeout"/>. A session log directory (<see cref="NetTillerOptions.SessionLogDirectory"/>)
/// needs no registration; it is read from the options when the client is created. A plugin (or the host) can also give the client sinks for the transcripts of its sessions
/// (<see cref="TelemetryBuilderExtensions.AddTranscriptSink{T}"/>), which the client then writes next to the files of the directory, and sinks for an audit event of every operation
/// (<see cref="GovernanceBuilderExtensions.AddAuditSink{T}"/>). The transcript sinks belong to the domain of the builder that added them (the default builder: every domain); the audit sinks are shared by every domain, and
/// the client puts an audit filter in front of the registered filters only when one exists.
/// </para>
/// <para>
/// Every credential domain also has an <see cref="IDeviceEndpointResolver"/> over its own options and the descriptor of its own session protocol, which tells the layers above the client the host and the port a call will use; it is kept when
/// the application registered its own. A credential domain also has its own transport factories: <c>UseSshProtocol</c> and <c>UseTelnetProtocol</c> register theirs with the domain's service key, and
/// <see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/> registers one under a name of the host's choice. The lease coordinator that limits the sessions to a device is one singleton shared by every
/// domain; so are the operation filters (<see cref="GovernanceBuilderExtensions.AddOperationFilter{T}"/>). So is the <see cref="ConfigNormalizer"/> that the client hashes a configuration snapshot through: it has the built-in
/// patterns and the volatile-line rules that a plugin or the host added
/// (<see cref="ConfigBuilderExtensions.AddVolatileLineRule"/>), and it reads the config family of a device type from
/// the driver registry, so a platform that the host registered is normalized by its own family. A
/// <see cref="ConfigNormalizer"/> registered before <c>AddNetTiller</c> is kept. An
/// <see cref="IDeviceLeaseCoordinator"/> registered before
/// <c>AddNetTiller</c> is kept, and <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> replaces the default,
/// or that one, from a plugin or the host after it. A client reaches the coordinator through a wrapper that counts the
/// slots for the health checks of the health package (<c>AddHealthChecks</c>) and changes nothing else.
/// </para>
/// <para>
/// The defaults of NetTiller.Core are groups: the first call of <c>AddNetTiller</c> for a service collection applies them
/// once (the detector of device types, the in-process lease coordinator, the file transcript sink, the fleet runner and
/// the built-in volatile-line and redaction rules of the configuration, today), and no later call applies them again,
/// whoever
/// makes it; the workflow steps and the durable task activities call <c>AddNetTiller</c> themselves, so a group that was removed must stay out. A group of the container is applied once for the collection and a group of a credential domain once for each service key.
/// <see cref="NetTillerBuilderExtensions.RemoveDefaults"/> removes the groups that can be removed, and leaves the options, the validators, the clock, the telemetry, the drivers and the exclusive defaults alone (a host replaces the lease coordinator with
/// <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> and goes back to the default with <see cref="NetTillerBuilderExtensions.UseInProcessLeases"/>). The verbs of the host apply after the defaults, in the order they are called, whichever package called <c>AddNetTiller</c> first.
/// </para>
/// <para>
/// Nothing here depends on a workflow engine, a host, or ASP.NET Core: only the dependency-injection, options, and logging
/// abstractions.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller").UseTextExtractTemplates(static _ => { });  // default credential domain
/// services.AddNetTiller("NetTiller:Lab", serviceKey: "lab");                    // second, keyed domain
/// </code>
/// </example>
public static class CoreNetTillerServiceCollectionExtensions
{
	/// <summary>The fixed text of the failure to resolve <see cref="INetTillerDeviceClient"/> when the registered <see cref="INetTillerClient"/> is not the client of NetTiller.</summary>
	internal const string NOT_A_DEVICE_CLIENT_MESSAGE = "The registered INetTillerClient does not support opening a session lease. Register an INetTillerDeviceClient as well, or remove the replacement of INetTillerClient.";

	/// <summary>The separator of the segments of a name, which a service key never holds.</summary>
	private const char SERVICE_KEY_SEPARATOR = '/';

	/// <summary>The fixed text of the refusal to build the driver registry of a container that holds no driver model.</summary>
	private const string NO_DRIVER_MODEL_MESSAGE = "The driver registry is built from the drivers of the NetTiller registration, and this container holds none. Register NetTiller with AddNetTiller, which seeds the drivers that ConfigureDrivers changes.";

	/// <summary>The fixed text of the refusal of a service key with a slash.</summary>
	private const string SERVICE_KEY_SLASH_MESSAGE = "The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain.";

	/// <summary>Registers NetTiller with programmatic options.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configure">Optional options callback. It runs each time the registration is added, in order, after configuration binding of earlier calls.</param>
	/// <param name="serviceKey">Optional service key selecting a keyed credential domain; the options name equals the key. Blank means the default registration. The key holds no slash, because it is the prefix of the names of the steps and activities of the domain.</param>
	/// <returns>A builder for further configuration.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="serviceKey"/> contains a slash; nothing is registered.</exception>
	/// <remarks>
	/// Registers <see cref="INetTillerClient"/> (keyed by <paramref name="serviceKey"/> when one is given) and the shared singletons
	/// described on <see cref="CoreNetTillerServiceCollectionExtensions"/>.
	/// </remarks>
	public static INetTillerBuilder AddNetTiller(this IServiceCollection services, Action<NetTillerOptions>? configure = null, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		string? key = NormalizeKey(serviceKey);
		OptionsBuilder<NetTillerOptions> optionsBuilder = AddOptionsFor(services, key);
		if (configure is not null)
		{
			optionsBuilder.Configure(configure);
		}

		AddCoreServices(services, key);
		return new NetTillerBuilder(services, key);
	}

	/// <summary>Registers NetTiller binding options from a configuration section.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller</c>.</param>
	/// <param name="serviceKey">Optional service key selecting a keyed credential domain; the options name equals the key. Blank means the default registration. The key holds no slash, because it is the prefix of the names of the steps and activities of the domain.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, an invalid options instance fails application start instead of the first use.</param>
	/// <returns>A builder for further configuration.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank, or <paramref name="serviceKey"/> contains a slash; nothing is registered.</exception>
	/// <remarks>
	/// <para>
	/// The container must provide <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does). Start-up
	/// validation uses the options validation of <c>Microsoft.Extensions.Options</c> (<c>ValidateOnStart</c>): a host that runs it
	/// (the Generic Host does) fails to start with an <c>OptionsValidationException</c> listing every problem.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder AddNetTiller(this IServiceCollection services, string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		string? key = NormalizeKey(serviceKey);
		OptionsBuilder<NetTillerOptions> optionsBuilder = AddOptionsFor(services, key).BindConfiguration(configurationSectionName);
#pragma warning disable GBNP0003 // the endpoint options have their own experimental type and are read from a subsection
		OptionsBuilder<EndpointPoolOptions> endpoints = services.AddOptions<EndpointPoolOptions>(key ?? Options.DefaultName)
			.BindConfiguration(Microsoft.Extensions.Configuration.ConfigurationPath.Combine(configurationSectionName, EndpointPoolOptions.SECTION_NAME));
		OptionsBuilder<PayloadRedactionOptions> redaction = services.AddOptions<PayloadRedactionOptions>(key ?? Options.DefaultName)
			.BindConfiguration(Microsoft.Extensions.Configuration.ConfigurationPath.Combine(configurationSectionName, PayloadRedactionOptions.SECTION_NAME));
#pragma warning restore GBNP0003
		if (validateOptionsOnStart)
		{
			optionsBuilder.ValidateOnStart();
			endpoints.ValidateOnStart();
			redaction.ValidateOnStart();
		}

		AddCoreServices(services, key);
		return new NetTillerBuilder(services, key);
	}

	// A blank key is no key. A key is the prefix of the names of the steps and activities of its domain, and the slash is the separator of a name, so a key with a slash is refused before anything is registered.
	private static string? NormalizeKey(string? serviceKey)
	{
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			return null;
		}

		return serviceKey.Contains(SERVICE_KEY_SEPARATOR, StringComparison.Ordinal)
			? throw new ArgumentException(SERVICE_KEY_SLASH_MESSAGE, nameof(serviceKey))
			: serviceKey;
	}

	private static OptionsBuilder<NetTillerOptions> AddOptionsFor(IServiceCollection services, string? key) =>
		key is null ? services.AddOptions<NetTillerOptions>() : services.AddOptions<NetTillerOptions>(key);

	private static void AddCoreServices(IServiceCollection services, string? key)
	{
		// The catalog of the features resolves after AddNetTiller alone; the default groups applied below are the first records in its log.
		FeatureLog.RegisterCatalog(services);
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, NetTillerOptionsValidator>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, DriverExtensionValidator>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerOptions>, AuditFailureModeValidator>());
#pragma warning disable GBNP0003 // the validator of the experimental endpoint options
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<EndpointPoolOptions>, EndpointPoolOptionsValidator>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PayloadRedactionOptions>, PayloadRedactionOptionsValidator>());
#pragma warning restore GBNP0003
		services.TryAddSingleton(TimeProvider.System);
		services.TryAddSingleton(static provider => new NetTillerTelemetry(provider.GetService<IMeterFactory>(), provider.GetRequiredService<TimeProvider>()));
		services.TryAddSingleton(static provider => provider.GetRequiredService<NetTillerTelemetry>().Metrics);
		services.TryAddSingleton(static provider => provider.GetRequiredService<NetTillerTelemetry>().Health);

		// The driver model, with the generic driver of the library, is in the collection from the first call, so the registry is built from it whether or not a verb of the drivers scope is ever called; a later call finds the model and leaves it as it is.
		_ = DriverModel.For(services);
		services.TryAddSingleton(CreateDriverRegistry);

		// The registries that a host reads the state sources and the inventory sources from exist after AddNetTiller alone, empty until a source is registered; the first registration of either kind keeps the one added here.
		services.TryAddSingleton(static provider => new StateSourceRegistry(provider.GetServices<IStateSource>(), provider.GetService<StateSourcePreferences>() ?? new StateSourcePreferences()));
		services.TryAddSingleton(static provider => new InventorySourceRegistry(provider.GetServices<IDeviceInventorySource>()));

		// The normalizer of the snapshot hash has the built-in patterns and the volatile-line rules of a plugin, and takes the config family of a device type from the driver registry; a normalizer that the application
		// registered first is kept. The rules are read when the normalizer is first resolved, so a rule that a plugin adds after this call is seen.
		services.TryAddSingleton(static provider => ConfigRuleRegistry.CreateNormalizerFor(provider));

		// The default groups of NetTiller.Core (the detector of device types, the in-process lease coordinator, the file transcript sink, the fleet runner and the built-in rules of the configuration) are applied by the first call for a collection and never again, so a group that RemoveDefaults took out stays out when another
		// call, such as the one of the step layers, follows. The groups apply through the verbs of the builders; the detector and the lease coordinator fill their place only when nothing holds it, as a TryAdd does, so a service the application registered
		// before this call keeps its place.
		DefaultSet.For(services).Apply(services, key);

		// The failure classifiers form one chain for the container, over the classifiers in the order they were registered; a connect retry policy of a package asks it about the failures that are not NetTiller failures.
		services.TryAddSingleton(static provider => new FailureClassifierChain(provider.GetServices<IFailureClassifier>()));

		// The audit events of every credential domain are numbered from one counter, because the audit sinks are shared by every domain.
		services.TryAddSingleton<AuditSequence>();

		// The pools of every credential domain register their idle connections here, because the cap of a device is one for all of them.
		services.TryAddSingleton<IdleSessionRegistry>();

		// The default domain has a session factory over its own (unkeyed) transport factories. A keyed domain gets one over its keyed transport factories, unless the factory of the default domain is not the built-in one (the
		// application registered its own, or a verb selected one), which then serves every domain that has none of its own. The built-in factory sets a flag when the container creates it, and the keyed domains read the flag.
		services.TryAddSingleton<BuiltInSessionFactoryFlag>();
		services.TryAddSingleton<IDeviceSessionFactory>(static provider =>
		{
			provider.GetRequiredService<BuiltInSessionFactoryFlag>().Set();
			return new DeviceSessionFactory(provider.GetServices<IDeviceTransportFactory>());
		});

		if (key is null)
		{
			services.TryAddSingleton<IConnectRetryPolicy>(static _ => SingleAttemptConnectRetryPolicy.Instance);
			services.TryAddSingleton<INetTillerClient>(static provider => CreateClient(provider, null));
			services.TryAddSingleton<IDeviceOperationRunner>(static provider => CreateOperationRunner(provider, null));
			services.TryAddSingleton(static provider => CreatePayloadRedactor(provider, null));
			services.TryAddSingleton<IDeviceEndpointResolver>(static provider => CreateEndpointResolver(provider, null));
			services.TryAddSingleton<IDeviceEndpointRegistry>(static provider => new DeviceEndpointRegistry(provider.GetServices<DeviceEndpointRegistry.Registration>()));
			services.TryAddSingleton(static provider => StructuredParserServices.CreateChain(provider, null));
			services.TryAddSingleton(static provider => DeviceClientOf(provider.GetRequiredService<INetTillerClient>()));
		}
		else
		{
			services.TryAddKeyedSingleton<IDeviceSessionFactory>(key, static (provider, serviceKey) =>
			{
				string name = (string)serviceKey!;
				IDeviceSessionFactory shared = provider.GetRequiredService<IDeviceSessionFactory>();
				return provider.GetRequiredService<BuiltInSessionFactoryFlag>().IsSet
					? new DeviceSessionFactory(provider.GetKeyedServices<IDeviceTransportFactory>(name))
					: shared;
			});
			services.TryAddKeyedSingleton<IConnectRetryPolicy>(key, static (_, _) => SingleAttemptConnectRetryPolicy.Instance);
			services.TryAddKeyedSingleton<INetTillerClient>(key, static (provider, serviceKey) => CreateClient(provider, (string)serviceKey!));
			services.TryAddKeyedSingleton<IDeviceOperationRunner>(key, static (provider, serviceKey) => CreateOperationRunner(provider, (string)serviceKey!));
			services.TryAddKeyedSingleton(key, static (provider, serviceKey) => CreatePayloadRedactor(provider, (string)serviceKey!));
			services.TryAddKeyedSingleton<IDeviceEndpointResolver>(key, static (provider, serviceKey) => CreateEndpointResolver(provider, (string)serviceKey!));
			services.TryAddKeyedSingleton<IDeviceEndpointRegistry>(key, static (provider, serviceKey) => new DeviceEndpointRegistry(provider.GetKeyedServices<DeviceEndpointRegistry.Registration>(serviceKey)));
			services.TryAddKeyedSingleton(key, static (provider, serviceKey) => StructuredParserServices.CreateChain(provider, (string)serviceKey!));
			services.TryAddKeyedSingleton(key, static (provider, serviceKey) => DeviceClientOf(provider.GetRequiredKeyedService<INetTillerClient>(serviceKey)));
		}
	}

	private static INetTillerDeviceClient DeviceClientOf(INetTillerClient client) =>
		client as INetTillerDeviceClient ?? throw new InvalidOperationException(NOT_A_DEVICE_CLIENT_MESSAGE);

	private static NetTillerOptions OptionsOf(IServiceProvider provider, string? key) =>
		key is null
			? provider.GetRequiredService<IOptions<NetTillerOptions>>().Value
			: provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(key);

	private static NetTillerClient CreateClient(IServiceProvider provider, string? key)
	{
		NetTillerOptions options = OptionsOf(provider, key);

		// The output parser of a keyed domain falls back to the default one; its credential provider does not.
		IDeviceCredentialProvider? credentials = CredentialProviderOf(provider, key);

		TransportDescriptor? transport = TransportOf(provider, key);

		ICliOutputParser? parser = key is null
			? provider.GetService<ICliOutputParser>()
			: provider.GetKeyedService<ICliOutputParser>(key) ?? provider.GetService<ICliOutputParser>();
		IDeviceTypeDetector detector = key is null
			? provider.GetRequiredService<IDeviceTypeDetector>()
			: provider.GetKeyedService<IDeviceTypeDetector>(key) ?? provider.GetRequiredService<IDeviceTypeDetector>();
		IDeviceSessionFactory sessions = SessionFactoryOf(provider, key);
		IConnectRetryPolicy connectRetry = ConnectRetryOf(provider, key);

		// The transcript sinks that were registered for the domain (null when there are none, and the client then writes the files of the session log directory, if any), and the filters: the audit filter (when an audit sink
		// was registered) and the approval filter (when a hook was registered), in that order, in front of the registered filters and behind the telemetry filter of the client.
		TimeProvider timeProvider = provider.GetRequiredService<TimeProvider>();
		ILogger<NetTillerClient>? logger = provider.GetService<ILogger<NetTillerClient>>();
		ISessionTranscriptSink? transcripts = TranscriptSinkServices.Resolve(provider, key, options, timeProvider, logger);
		FailureClassifierChain? failureClassifiers = provider.GetService<FailureClassifierChain>();
		IReadOnlyList<INetTillerOperationFilter> filters = GovernanceServices.ComposeFilters(provider, options, timeProvider, logger);

		return new NetTillerClient(
			options,
			key,
			provider.GetRequiredService<DeviceDriverRegistry>(),
			sessions,
			new ObservedDeviceLeaseCoordinator(provider.GetRequiredService<IDeviceLeaseCoordinator>(), provider.GetRequiredService<NetTillerTelemetry>().HealthCounters.Leases),
			provider.GetRequiredService<IdleSessionRegistry>(),
			provider.GetRequiredService<NetTillerTelemetry>(),
			timeProvider,
			detector,
			provider.GetRequiredService<ConfigNormalizer>(),
			connectRetry,
			filters,
			logger,
			parser,
			credentials,
			provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>(),
			transcriptSink: transcripts,
			capabilities: new ServiceProviderCapabilityRegistry(provider),
			redaction: provider.GetService<ConfigRuleRegistry>()?.CreateRedaction(),
			commandPolicies: provider.GetServices<ICommandPolicy>(),
			secretDecoders: SecretDecoders.Of(provider, key),
			failureClassifier: failureClassifiers,
			transport: transport,
			actorProvider: provider.GetService<IActorProvider>(),
			writeGate: GovernanceServices.ComposeWriteGate(provider),
			connectionGuards: provider.GetServices<IConnectionGuard>(),
			secretsContributors: key is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(key));
	}

	// A keyed domain has its own credential provider and never falls back to the default one, so credentials cannot leak between domains.
	private static IDeviceCredentialProvider? CredentialProviderOf(IServiceProvider provider, string? key) =>
		key is null ? provider.GetService<IDeviceCredentialProvider>() : provider.GetKeyedService<IDeviceCredentialProvider>(key);

	private static IDeviceSessionFactory SessionFactoryOf(IServiceProvider provider, string? key) =>
		key is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(key);

	private static IConnectRetryPolicy ConnectRetryOf(IServiceProvider provider, string? key) =>
		key is null ? provider.GetRequiredService<IConnectRetryPolicy>() : provider.GetRequiredKeyedService<IConnectRetryPolicy>(key);

	// The runner of typed operations of a domain, over the same shared services and domain options as its client. It owns the opener of the endpoint leases of the domain, so the container disposes the pooled connections with it. An endpoint
	// request carries its descriptor, so the runner reads no endpoint registry.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The runner owns the opener and disposes it when the container disposes the runner.")]
	private static DeviceOperationRunner CreateOperationRunner(IServiceProvider provider, string? key)
	{
		NetTillerOptions options = OptionsOf(provider, key);
		TimeProvider timeProvider = provider.GetRequiredService<TimeProvider>();
		NetTillerTelemetry telemetry = provider.GetRequiredService<NetTillerTelemetry>();
		ILogger<DeviceOperationRunner>? logger = provider.GetService<ILogger<DeviceOperationRunner>>();
		IFailureClassifier? failureClassifiers = provider.GetService<FailureClassifierChain>();
		IActorProvider? actorProvider = provider.GetService<IActorProvider>();
		EndpointLeaseOpener opener = new(
			options,
			provider.GetRequiredService<IOptionsMonitor<EndpointPoolOptions>>().Get(key ?? Options.DefaultName),
			provider.GetRequiredService<DeviceDriverRegistry>(),
			SessionFactoryOf(provider, key),
			new ObservedDeviceLeaseCoordinator(provider.GetRequiredService<IDeviceLeaseCoordinator>(), telemetry.HealthCounters.Leases),
			provider.GetRequiredService<IdleSessionRegistry>(),
			telemetry,
			timeProvider,
			ConnectRetryOf(provider, key),
			key,
			TransportOf(provider, key),
			CredentialProviderOf(provider, key),
			SecretDecoders.Of(provider, key),
			actorProvider,
			provider.GetServices<IConnectionGuard>(),
			failureClassifiers,
			new ServiceProviderCapabilityRegistry(provider),
			logger,
			secretsContributors: key is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(key));

		return new DeviceOperationRunner(
			opener,
			telemetry,
			timeProvider,
			GovernanceServices.ComposeFilters(provider, options, timeProvider, logger),
			provider.GetServices<ICommandPolicy>(),
			SessionWriteGates.Bound(GovernanceServices.ComposeWriteGate(provider), CallBound.Of(options.GovernanceCallTimeout, timeProvider, logger)),
			actorProvider,
			failureClassifiers,
			provider.GetServices<IPayloadRedactor>(),
			() => key is null ? provider.GetRequiredService<NameBasedPayloadRedactor>() : provider.GetRequiredKeyedService<NameBasedPayloadRedactor>(key),
			options.RedactCommandOutput,
			CreateOperationTranscripts(provider, key, options, timeProvider, logger),
			logger);
	}

	// The transcripts of the leases of a domain go where those of its command-line sessions go: the registered sinks, else the files of the session log directory; null when there is neither.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A file sink holds nothing to release.")]
	private static OperationTranscripts? CreateOperationTranscripts(IServiceProvider provider, string? key, NetTillerOptions options, TimeProvider timeProvider, ILogger? logger)
	{
		ISessionTranscriptSink? sink = TranscriptSinkServices.Resolve(provider, key, options, timeProvider, logger) ?? NetTillerClient.CreateTranscriptSink(options, timeProvider, logger);
		if (sink is null)
		{
			return null;
		}

		ISecretsContributor[] contributors = [.. key is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(key)];
		return new OperationTranscripts(sink, credentials => SecretMasker.ForCall(options, contributors, credentials), options.SessionCloseTimeout, timeProvider, logger ?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
	}

	// The redactor by name of a domain: its own names, and the secrets of its options and contributors.
	private static NameBasedPayloadRedactor CreatePayloadRedactor(IServiceProvider provider, string? key) =>
		new(
			provider.GetRequiredService<IOptionsMonitor<PayloadRedactionOptions>>().Get(key ?? Options.DefaultName),
			SecretMasker.ForCredentialDomain(OptionsOf(provider, key), key is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(key)),
			provider.GetService<ILogger<NameBasedPayloadRedactor>>());

	// The descriptor of the session protocol is read the same way as the credentials: a keyed domain has the descriptor of its own selection and never falls back to the default domain, which has the unkeyed one; a
	// domain that selected no protocol has none. The descriptor is created by the container once, when it is first asked for, so the default port a protocol reads from its options is read once.
	private static TransportDescriptor? TransportOf(IServiceProvider provider, string? key) =>
		key is null ? provider.GetService<TransportDescriptor>() : provider.GetKeyedService<TransportDescriptor>(key);

	// The resolver of the endpoint of a credential domain is the connection resolver over the options, the registry and the descriptor of the domain, which is all the endpoint needs. It is not taken from the client: a client
	// that the application replaced with its own has no connection resolver to share, and the layers above the client still ask where a call goes.
	private static DeviceConnectionResolver CreateEndpointResolver(IServiceProvider provider, string? key) =>
		new(
			OptionsOf(provider, key),
			provider.GetRequiredService<DeviceDriverRegistry>(),
			credentialProvider: null,
			provider.GetRequiredService<TimeProvider>(),
			logger: null,
			outputParser: null,
			provider.GetRequiredService<NetTillerTelemetry>(),
			transport: TransportOf(provider, key));

	private static DeviceDriverRegistry CreateDriverRegistry(IServiceProvider provider)
	{
		// The validation of the options tells the driver operations that were recorded from a registry that the application registered: this factory runs only when the application did not.
		provider.GetService<FeatureLog>()?.NoteDriverRegistryComposed();

		// The drivers are the model of the container, built once: the generic driver that the first AddNetTiller seeded, with what the verbs of the drivers scope changed. A container without the model has no registry to fall back to.
		return provider.GetService<DriverModel>() is { } model ? model.Build() : throw new InvalidOperationException(NO_DRIVER_MODEL_MESSAGE);
	}
}
