// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Builds the step classes and their collaborators with predictable test settings.
/// </summary>
internal static class TestHarness
{
	/// <summary>The password configured by <see cref="CoreOptions"/>; tests assert it never appears in a result or failure.</summary>
	public const string PASSWORD = "Sup3r-Secret-Passw0rd";

	/// <summary>The enable secret configured by <see cref="CoreOptions"/>.</summary>
	public const string ENABLE_SECRET = "Enable-Secret-Value-1";

	/// <summary>The configured host.</summary>
	public const string HOST = "10.0.0.1";

	/// <summary>
	/// Creates Core options with a host, a device type, and secrets.
	/// </summary>
	/// <param name="configure">Optional changes.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions CoreOptions(Action<NetTillerOptions>? configure = null)
	{
		NetTillerOptions options = new()
		{
			Host = HOST,
			DeviceType = "cisco_ios",
			Username = "automation",
			Password = PASSWORD,
			PrivilegedModeSecret = ENABLE_SECRET,
		};
		configure?.Invoke(options);
		return options;
	}

	/// <summary>
	/// Creates step options with the defaults, except that per-request connection overrides are allowed (the production default refuses them).
	/// </summary>
	/// <param name="configure">Optional changes.</param>
	/// <returns>The options.</returns>
	public static NetTillerStepOptions StepOptions(Action<NetTillerStepOptions>? configure = null)
	{
		NetTillerStepOptions options = new() { AllowRequestConnectionOverride = true };
		configure?.Invoke(options);
		return options;
	}

	/// <summary>
	/// Creates an executor.
	/// </summary>
	/// <param name="stepOptions">The step options, or <see langword="null"/> for the defaults.</param>
	/// <param name="coreOptions">The Core options, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <param name="timeProvider">The time provider, or <see langword="null"/> for the system clock.</param>
	/// <param name="telemetry">The telemetry, or <see langword="null"/> for the shared default.</param>
	/// <param name="secretsContributors">The secrets contributors of the credential domain, or <see langword="null"/> for none.</param>
	/// <param name="registry">The driver registry, or <see langword="null"/> for the registry of every driver (<see cref="AllDrivers.Registry"/>).</param>
	/// <param name="transport">The descriptor of the session protocol of the credential domain, whose default port the executor uses, or <see langword="null"/> for the SSH-like protocol of an ordinary domain.</param>
	/// <param name="endpoints">The endpoint resolver of the credential domain, or <see langword="null"/> for the real one over <paramref name="coreOptions"/> and <paramref name="transport"/>; <see cref="EndpointsWithoutProtocol"/> gives the one of a domain that selected no protocol.</param>
	/// <param name="logger">The logger of the executor, or <see langword="null"/> for none.</param>
	/// <returns>The executor.</returns>
	public static NetTillerStepExecutor Executor(
		NetTillerStepOptions? stepOptions = null,
		NetTillerOptions? coreOptions = null,
		TimeProvider? timeProvider = null,
		NetTillerStepTelemetry? telemetry = null,
		IEnumerable<ISecretsContributor>? secretsContributors = null,
		DeviceDriverRegistry? registry = null,
		TransportDescriptor? transport = null,
		IDeviceEndpointResolver? endpoints = null,
		ILogger? logger = null)
	{
		NetTillerOptions core = coreOptions ?? CoreOptions();
		return new(stepOptions ?? StepOptions(), core, telemetry, timeProvider, logger, registry ?? AllDrivers.Registry, secretsContributors, endpoints: endpoints ?? Endpoints(core, transport));
	}

	/// <summary>
	/// Creates the real endpoint resolver of a credential domain, over the given options and the session protocol the domain selected.
	/// </summary>
	/// <param name="coreOptions">The Core options of the domain, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <param name="transport">The descriptor of the session protocol the domain selected, or <see langword="null"/> for the SSH-like protocol of an ordinary domain.</param>
	/// <returns>The resolver.</returns>
	public static IDeviceEndpointResolver Endpoints(NetTillerOptions? coreOptions = null, TransportDescriptor? transport = null)
		=> TestEndpoints.Resolver(coreOptions ?? CoreOptions(), transport ?? TransportDescriptor.ForSshLike());

	/// <summary>
	/// Creates the real endpoint resolver of a credential domain that selected no session protocol.
	/// </summary>
	/// <param name="coreOptions">The Core options of the domain, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <returns>The resolver; it has no default port.</returns>
	public static IDeviceEndpointResolver EndpointsWithoutProtocol(NetTillerOptions? coreOptions = null)
		=> TestEndpoints.Resolver(coreOptions ?? CoreOptions(), transport: null);

	/// <summary>
	/// Creates the command steps over a fake client.
	/// </summary>
	/// <param name="client">The fake client.</param>
	/// <param name="parser">The optional parser.</param>
	/// <param name="stepOptions">The step options, or <see langword="null"/> for the defaults.</param>
	/// <param name="coreOptions">The Core options, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <param name="registry">The driver registry that names the parser platform, or <see langword="null"/> for the registry of every driver (<see cref="AllDrivers.Registry"/>).</param>
	/// <param name="timeProvider">The time provider that drives the step timeout, or <see langword="null"/> for the system clock.</param>
	/// <param name="transport">The descriptor of the session protocol of the credential domain, or <see langword="null"/> for the SSH-like protocol of an ordinary domain.</param>
	/// <param name="endpoints">The endpoint resolver of the credential domain, or <see langword="null"/> for the real one over <paramref name="coreOptions"/> and <paramref name="transport"/>.</param>
	/// <returns>The steps.</returns>
	public static NetTillerCommandSteps Commands(
		FakeNetTillerClient client,
		ICliOutputParser? parser = null,
		NetTillerStepOptions? stepOptions = null,
		NetTillerOptions? coreOptions = null,
		DeviceDriverRegistry? registry = null,
		TimeProvider? timeProvider = null,
		TransportDescriptor? transport = null,
		IDeviceEndpointResolver? endpoints = null)
		=> new(client, new ClientDeviceRunner(client), Executor(stepOptions, coreOptions, timeProvider, registry: registry, transport: transport, endpoints: endpoints), parser);

	/// <summary>
	/// Creates the configuration steps over a fake client.
	/// </summary>
	/// <param name="client">The fake client.</param>
	/// <param name="stepOptions">The step options, or <see langword="null"/> for the defaults.</param>
	/// <param name="coreOptions">The Core options, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <param name="timeProvider">The time provider that drives the step timeout, or <see langword="null"/> for the system clock.</param>
	/// <param name="registry">The driver registry, or <see langword="null"/> for the registry of every driver (<see cref="AllDrivers.Registry"/>).</param>
	/// <returns>The steps.</returns>
	public static NetTillerConfigSteps Configs(
		FakeNetTillerClient client,
		NetTillerStepOptions? stepOptions = null,
		NetTillerOptions? coreOptions = null,
		TimeProvider? timeProvider = null,
		DeviceDriverRegistry? registry = null)
	{
		NetTillerOptions core = coreOptions ?? CoreOptions();

		// The fake client redacts a snapshot with the settings of the credential domain, as a real client does.
		client.SnapshotOptions ??= core;
		return new(client, new ClientDeviceRunner(client), Executor(stepOptions, core, timeProvider, registry: registry));
	}

	/// <summary>
	/// Creates the file steps over a fake client.
	/// </summary>
	/// <param name="client">The fake client.</param>
	/// <param name="stepOptions">The step options, or <see langword="null"/> for the defaults.</param>
	/// <param name="coreOptions">The Core options, or <see langword="null"/> for <see cref="CoreOptions"/>.</param>
	/// <param name="timeProvider">The time provider that drives the step timeout, or <see langword="null"/> for the system clock.</param>
	/// <returns>The steps.</returns>
	public static NetTillerFileSteps Files(
		FakeNetTillerClient client,
		NetTillerStepOptions? stepOptions = null,
		NetTillerOptions? coreOptions = null,
		TimeProvider? timeProvider = null)
		=> new(client, Executor(stepOptions, coreOptions, timeProvider));
}
