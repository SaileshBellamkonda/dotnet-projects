// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Registers the activity-specific services of the NetTiller activities, independent of the Core registration.
/// </summary>
/// <remarks>
/// <para>
/// Separated from the public extension method so the registrations can be verified without calling the Core
/// <c>AddNetTiller</c> registration: the caller provides <see cref="INetTillerClient"/> (keyed when a service key is used).
/// Everything is registered with <c>TryAdd*</c>, so repeated calls, and calls for several service keys, never duplicate
/// a registration; the registration with the worker is made once for each service key (see <see cref="AddWorkerActivities"/>).
/// </para>
/// <para>
/// An unkeyed registration reads <see cref="IOptions{TOptions}"/> of <see cref="NetTillerOptions"/> and
/// <see cref="NetTillerActivityOptions"/>; a keyed registration reads <see cref="IOptionsMonitor{TOptions}.Get"/> with the
/// service key as the options name. The <see cref="ISecretsContributor"/> instances of the same credential domain (unkeyed for an unkeyed registration, registered under the service key for a keyed one, never those of another domain) are asked
/// each time the activities are resolved, and only to scrub the secrets they supply (those of the SSH jump host, for example) from returned text. Logging, metering, timing, and parsing services are optional.
/// </para>
/// <para>
/// This class is the one table of the activity interfaces. <see cref="AddActivityServices"/> registers the implementation of each interface with the container and
/// <see cref="AddWorkerActivities"/> registers the annotated activities of each with the DTFx worker, one line per interface in each; an interface that is added to the table is added
/// to both, and the contract test of the registration compares the table with the interfaces and with <see cref="NetTillerOperations.Catalog"/>.
/// </para>
/// </remarks>
internal static class NetTillerActivityRegistration
{
	/// <summary>
	/// Registers the validator, telemetry, and the three activity interfaces.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> or blank for the default registration.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static void AddActivityServices(IServiceCollection services, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(services);

		AddSharedActivityServices(services);

		AddActivity<INetTillerCommandActivities>(services, serviceKey, static context => context.CreateCommandActivities());
		AddActivity<INetTillerConfigActivities>(services, serviceKey, static context => context.CreateConfigActivities());
		AddActivity<INetTillerFileActivities>(services, serviceKey, static context => context.CreateFileActivities());
	}

	/// <summary>
	/// Registers what every activity of a credential domain shares: the options, the validator of the activity options and the telemetry.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The activities that a package contributes need this and nothing else of the table: they bring their own contract and create it from a <see cref="DeviceActivityContext"/>. Everything is registered with <c>TryAdd*</c>,
	/// and nothing is bound: the host binds the options of the domain.
	/// </remarks>
	public static void AddSharedActivityServices(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddOptions();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerActivityOptions>, NetTillerActivityOptionsValidator>());
		services.TryAddSingleton(static provider => new NetTillerActivityTelemetry(provider.GetService<IMeterFactory>()));
	}

	/// <summary>
	/// Creates what a contributed activity is made with, for one resolution of it.
	/// </summary>
	/// <param name="provider">The provider that resolves the activity.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="activityNames">The names of the activities that the registration contributed, as their attributes declare them.</param>
	/// <returns>The context: the client of the domain, a runner over the options, secrets and telemetry of the domain read now, and the provider.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> or <paramref name="activityNames"/> is <see langword="null"/>.</exception>
	public static DeviceActivityContext CreateDeviceContext(IServiceProvider provider, string? serviceKey, IEnumerable<string> activityNames)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(activityNames);

		ActivityContext context = CreateContext(provider, serviceKey);
		return new(context.Client, new DeviceActivityRunner(context.Executor, activityNames), provider, serviceKey);
	}

	/// <summary>
	/// Registers the annotated activities of the three activity interfaces with the DTFx worker.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> or blank for the default registration; it prefixes the runtime activity names.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <c>AddAnnotatedActivitiesFromInterface</c> is per interface, so every interface of the table is registered with its own line. The name each activity gets is the name of its
	/// <c>[Activity]</c> attribute (the <c>ACT_*</c> constants of the contract), prefixed with <c>&lt;serviceKey&gt;/</c> when a key is given, and the version is the attribute's.
	/// </para>
	/// <para>
	/// The activities of one key are registered once for each service collection. The engine does not refuse a name and version that is registered twice when it is registered: it keeps both, and refuses them when
	/// the worker is built, which is the start of the host. A repeat of the call for one key (a blank key counts as none) therefore adds nothing, and the key is claimed only after the engine accepted the registration, so
	/// a call that failed before it registered anything leaves the key free.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddWorkerActivities(IDurableTaskWorkerBuilder builder, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		if (IsClaimed(builder.Services, key))
		{
			return builder;
		}

		_ = builder.AddAnnotatedActivitiesFromInterface<INetTillerCommandActivities>(key);
		_ = builder.AddAnnotatedActivitiesFromInterface<INetTillerConfigActivities>(key);
		_ = builder.AddAnnotatedActivitiesFromInterface<INetTillerFileActivities>(key);
		builder.Services.AddSingleton(new WorkerActivitiesClaim(key));
		return builder;
	}

	private static bool IsClaimed(IServiceCollection services, string? key)
	{
		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(WorkerActivitiesClaim) && descriptor.ImplementationInstance is WorkerActivitiesClaim claim && string.Equals(claim.ServiceKey, key, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}

	private static void AddActivity<TActivities>(IServiceCollection services, string? serviceKey, Func<ActivityContext, TActivities> create)
		where TActivities : class
	{
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			services.TryAddTransient(provider => create(CreateContext(provider, null)));
		}
		else
		{
			services.TryAddKeyedTransient(serviceKey, (provider, key) => create(CreateContext(provider, (string)key!)));
		}
	}

	private static ActivityContext CreateContext(IServiceProvider provider, string? serviceKey)
	{
		NetTillerActivityOptions options;
		NetTillerOptions coreOptions;
		IEnumerable<ISecretsContributor> secretsContributors;
		IDeviceEndpointResolver? endpoints;
		INetTillerClient client;
		ICliOutputParser? parser;

		if (serviceKey is null)
		{
			options = provider.GetRequiredService<IOptions<NetTillerActivityOptions>>().Value;
			coreOptions = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			secretsContributors = provider.GetServices<ISecretsContributor>();
			endpoints = provider.GetService<IDeviceEndpointResolver>();
			client = provider.GetRequiredService<INetTillerClient>();
			parser = provider.GetService<ICliOutputParser>();
		}
		else
		{
			options = provider.GetRequiredService<IOptionsMonitor<NetTillerActivityOptions>>().Get(serviceKey);
			coreOptions = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(serviceKey);
			secretsContributors = provider.GetKeyedServices<ISecretsContributor>(serviceKey);
			endpoints = provider.GetKeyedService<IDeviceEndpointResolver>(serviceKey);
			client = provider.GetRequiredKeyedService<INetTillerClient>(serviceKey);
			parser = provider.GetKeyedService<ICliOutputParser>(serviceKey) ?? provider.GetService<ICliOutputParser>();
		}

		DeviceDriverRegistry? registry = provider.GetService<DeviceDriverRegistry>();
		NetTillerActivityExecutor executor = new(
			options,
			coreOptions,
			provider.GetService<NetTillerActivityTelemetry>(),
			provider.GetService<TimeProvider>(),
			provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.NetTiller.DTFx.Activities"),
			registry,
			secretsContributors,
			provider.GetService<FailureClassifierChain>(),
			endpoints);

		// One session per multi-step flow (guard, push, and rollback; command sequences), opened through the Core client.
		IDeviceRunner runner = new SessionDeviceRunner(client);

		// The executor carries the registry the Core client resolves drivers with (registered by AddNetTiller, including the ConfigureDrivers customizations);
		// the config activities use it to tell a device type's commit model before opening a session, the command activities to name the parser platform of a
		// device type; the executor also carries the endpoint resolver of the domain, which tells it the port of a call and which the request policy compares a request with.
		return new(client, runner, executor, parser);
	}

	// The claim of the built-in activities of one service key in a service collection: the engine keeps every registration of a name and version, so the registration is made once.
	private sealed record WorkerActivitiesClaim(string? ServiceKey);

	private sealed record ActivityContext(
		INetTillerClient Client,
		IDeviceRunner Runner,
		NetTillerActivityExecutor Executor,
		ICliOutputParser? Parser)
	{
		public NetTillerCommandActivities CreateCommandActivities() => new(Client, Runner, Executor, Parser);

		public NetTillerConfigActivities CreateConfigActivities() => new(Client, Runner, Executor);

		public NetTillerFileActivities CreateFileActivities() => new(Client, Executor);
	}
}
