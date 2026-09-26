// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Registers the step-specific services of the NetTiller steps, independent of the Core registration.
/// </summary>
/// <remarks>
/// <para>
/// Separated from the public extension method so the registrations can be verified without calling the Core
/// <c>AddNetTiller</c> registration: the caller provides <see cref="INetTillerClient"/> (keyed when a service key is used).
/// Everything is registered with <c>TryAdd*</c>, so repeated calls, and calls for several service keys, never duplicate
/// a registration.
/// </para>
/// <para>
/// An unkeyed registration reads <see cref="IOptions{TOptions}"/> of <see cref="NetTillerOptions"/> and
/// <see cref="NetTillerStepOptions"/>; a keyed registration reads <see cref="IOptionsMonitor{TOptions}.Get"/> with the
/// service key as the options name. The <see cref="ISecretsContributor"/> instances of the same credential domain (unkeyed for an unkeyed registration, registered under the service key for a keyed one, never those of another domain) are asked
/// each time the steps are resolved, and only to scrub the secrets they supply (those of the SSH jump host, for example) from returned text. Logging, metering, timing, and parsing services are optional.
/// </para>
/// <para>
/// This class is the one table of the step interfaces. <see cref="AddStepServices"/> registers the implementation of each interface with the container and
/// <see cref="AddWorkerSteps"/> registers the annotated steps of each with the Workflow worker, one line per interface in each; an interface that is added to the table is added
/// to both, and its operations are listed in <see cref="NetTillerOperations.Catalog"/>.
/// </para>
/// </remarks>
internal static class NetTillerStepRegistration
{
	/// <summary>
	/// Registers the validator, telemetry, and the three step interfaces.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> or blank for the default registration.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static void AddStepServices(IServiceCollection services, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(services);

		AddSharedStepServices(services);

		AddStep<INetTillerCommandSteps>(services, serviceKey, static context => context.CreateCommandSteps());
		AddStep<INetTillerConfigSteps>(services, serviceKey, static context => context.CreateConfigSteps());
		AddStep<INetTillerFileSteps>(services, serviceKey, static context => context.CreateFileSteps());
	}

	/// <summary>
	/// Registers what every step of a credential domain shares: the options, the validator of the step options and the telemetry.
	/// </summary>
	/// <param name="services">The service collection.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The steps that a package contributes need this and nothing else of the table: they bring their own contract and create it from a <see cref="DeviceStepContext"/>. Everything is registered with <c>TryAdd*</c>,
	/// and nothing is bound: the host binds the options of the domain.
	/// </remarks>
	public static void AddSharedStepServices(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddOptions();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerStepOptions>, NetTillerStepOptionsValidator>());
		services.TryAddSingleton(static provider => new NetTillerStepTelemetry(provider.GetService<IMeterFactory>()));
	}

	/// <summary>
	/// Creates what a contributed step is made with, for one resolution of it.
	/// </summary>
	/// <param name="provider">The provider that resolves the step.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="stepNames">The names of the steps that the registration contributed, as their attributes declare them.</param>
	/// <returns>The context: the client of the domain, a runner over the options, secrets and telemetry of the domain read now, and the provider.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> or <paramref name="stepNames"/> is <see langword="null"/>.</exception>
	public static DeviceStepContext CreateDeviceContext(IServiceProvider provider, string? serviceKey, IEnumerable<string> stepNames)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(stepNames);

		StepContext context = CreateContext(provider, serviceKey);
		return new(context.Client, new DeviceStepRunner(context.Executor, stepNames), provider, serviceKey);
	}

	/// <summary>
	/// Registers the annotated steps of the three step interfaces with the Workflow worker.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> or blank for the default registration; it prefixes the runtime step names.</param>
	/// <returns>The <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <c>AddAnnotatedStepsFromInterface</c> is per interface, so every interface of the table is registered with its own line. The name each step gets is the name of its
	/// <c>[Step]</c> attribute (the <c>STEP_*</c> constants of the contract), prefixed with <c>&lt;serviceKey&gt;/</c> when a key is given, and the version is the attribute's.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddWorkerSteps(IWorkflowWorkerBuilder builder, string? serviceKey)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		_ = builder.AddAnnotatedStepsFromInterface<INetTillerCommandSteps>(key);
		_ = builder.AddAnnotatedStepsFromInterface<INetTillerConfigSteps>(key);
		return builder.AddAnnotatedStepsFromInterface<INetTillerFileSteps>(key);
	}

	private static void AddStep<TSteps>(IServiceCollection services, string? serviceKey, Func<StepContext, TSteps> create)
		where TSteps : class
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

	private static StepContext CreateContext(IServiceProvider provider, string? serviceKey)
	{
		NetTillerStepOptions options;
		NetTillerOptions coreOptions;
		IEnumerable<ISecretsContributor> secretsContributors;
		IDeviceEndpointResolver? endpoints;
		INetTillerClient client;
		ICliOutputParser? parser;

		if (serviceKey is null)
		{
			options = provider.GetRequiredService<IOptions<NetTillerStepOptions>>().Value;
			coreOptions = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			secretsContributors = provider.GetServices<ISecretsContributor>();
			endpoints = provider.GetService<IDeviceEndpointResolver>();
			client = provider.GetRequiredService<INetTillerClient>();
			parser = provider.GetService<ICliOutputParser>();
		}
		else
		{
			options = provider.GetRequiredService<IOptionsMonitor<NetTillerStepOptions>>().Get(serviceKey);
			coreOptions = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(serviceKey);
			secretsContributors = provider.GetKeyedServices<ISecretsContributor>(serviceKey);
			endpoints = provider.GetKeyedService<IDeviceEndpointResolver>(serviceKey);
			client = provider.GetRequiredKeyedService<INetTillerClient>(serviceKey);
			parser = provider.GetKeyedService<ICliOutputParser>(serviceKey) ?? provider.GetService<ICliOutputParser>();
		}

		DeviceDriverRegistry? registry = provider.GetService<DeviceDriverRegistry>();
		NetTillerStepExecutor executor = new(
			options,
			coreOptions,
			provider.GetService<NetTillerStepTelemetry>(),
			provider.GetService<TimeProvider>(),
			provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.NetTiller.Workflow.Steps"),
			registry,
			secretsContributors,
			provider.GetService<FailureClassifierChain>(),
			endpoints);

		// One session per multi-step flow (guard, push, and rollback; command sequences), opened through the Core client.
		IDeviceRunner runner = new SessionDeviceRunner(client);

		// The executor carries the registry the Core client resolves drivers with (registered by AddNetTiller, including the ConfigureDrivers customizations);
		// the config steps use it to tell a device type's commit model before opening a session, the command steps to name the parser platform of a
		// device type; the executor also carries the endpoint resolver of the domain, which tells it the port of a call and which the request policy compares a request with.
		return new(client, runner, executor, parser);
	}

	private sealed record StepContext(
		INetTillerClient Client,
		IDeviceRunner Runner,
		NetTillerStepExecutor Executor,
		ICliOutputParser? Parser)
	{
		public NetTillerCommandSteps CreateCommandSteps() => new(Client, Runner, Executor, Parser);

		public NetTillerConfigSteps CreateConfigSteps() => new(Client, Runner, Executor);

		public NetTillerFileSteps CreateFileSteps() => new(Client, Executor);
	}
}
