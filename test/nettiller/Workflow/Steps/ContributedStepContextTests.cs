// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests what a package gets for the steps it contributes: the context that its steps are created from, the runner in it, the services that the registration adds, and the steps that are refused because they would be metered as a built-in step.
/// </summary>
/// <remarks>
/// A package whose steps go through the runner of the context gets the deadline, the failure mapping and the scrubbing of NetTiller for the credential domain that it registered the steps for. The tests build the context the way a host does:
/// from the container, with the options of the domain bound through the options API and a client registered for the domain.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContributedStepContextTests
{
	private const string OWNER = "Lab.Steps";

	private const string OTHER_OWNER = "Other.Steps";

	private const string HOST = "10.20.30.40";

	private const string SECRET = "Lab-Domain-Secret-9";

	private static ServiceCollection Host(string? serviceKey, FakeNetTillerClient client, Action<NetTillerStepOptions>? configureSteps = null)
	{
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		if (serviceKey is null)
		{
			services.AddSingleton<INetTillerClient>(client);
			services.Configure<NetTillerOptions>(options => Domain(options));
			services.Configure<NetTillerStepOptions>(options => configureSteps?.Invoke(options));
		}
		else
		{
			services.AddKeyedSingleton<INetTillerClient>(serviceKey, client);
			services.Configure<NetTillerOptions>(serviceKey, options => Domain(options));
			services.Configure<NetTillerStepOptions>(serviceKey, options => configureSteps?.Invoke(options));
		}

		return services;
	}

	private static void Domain(NetTillerOptions options)
	{
		options.Host = HOST;
		options.DeviceType = "cisco_ios";
		options.Password = SECRET;
	}

	private static int Count(IServiceCollection services, Type serviceType) => services.Count(descriptor => descriptor.ServiceType == serviceType);

	#region The context

	/// <summary>
	/// Verifies that the steps are created from a context that holds the client of the credential domain, the service key, the provider that resolved the steps and a runner, for the default domain and for a keyed one.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("east")]
	public async Task AddContributedSteps_CreatesTheStepsFromTheContextOfTheCredentialDomain(string? serviceKey)
	{
		// Arrange
		FakeNetTillerClient client = new();
		ServiceCollection services = Host(serviceKey, client);
		OwnerRecordingWorkerBuilder builder = new(services);
		DeviceStepContext? seen = null;
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, serviceKey, context =>
		{
			seen = context;
			return new LabSteps(context);
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps steps = serviceKey is null ? provider.GetRequiredService<ILabSteps>() : provider.GetRequiredKeyedService<ILabSteps>(serviceKey);

		// Assert
		Assert.NotNull(seen);
		Assert.Same(client, seen.Client);
		Assert.Equal(serviceKey, seen.ServiceKey);
		Assert.Same(provider.GetRequiredService<IServiceProvider>(), seen.Services.GetRequiredService<IServiceProvider>());
		Assert.NotNull(seen.Runner);
		Assert.Same(seen, ((LabSteps)steps).Context);
	}

	/// <summary>
	/// Verifies that each resolution gets a context and a runner of its own, which hold the options and the secrets that were read at that moment, so that a package never shares a runner between two step instances.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_CreatesAContextAndARunnerForEachResolution()
	{
		// Arrange
		ServiceCollection services = Host(null, new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, null, static context => new LabSteps(context));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		LabSteps first = (LabSteps)provider.GetRequiredService<ILabSteps>();
		LabSteps second = (LabSteps)provider.GetRequiredService<ILabSteps>();

		// Assert
		Assert.NotSame(first.Context, second.Context);
		Assert.NotSame(first.Context.Runner, second.Context.Runner);
	}

	/// <summary>
	/// Verifies that the runner of the context knows the names that the registration contributed, and no others: a step of the contract runs, and a name of another registration is refused.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_GivesTheRunnerTheContributedNamesOnly()
	{
		// Arrange
		ServiceCollection services = Host(null, new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, null, static context => new LabSteps(context));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceStepRunner runner = ((LabSteps)provider.GetRequiredService<ILabSteps>()).Context.Runner;
		DeviceTarget target = runner.ResolveTarget(null);

		// Act
		string echoed = await runner.RunAsync("Lab/Echo", target, static _ => Task.FromResult("echo"), new DeviceStepRunOptions { ChangesDevice = false }, CancellationToken.None);
		string probed = await runner.RunAsync("Lab/Probe", target, static _ => Task.FromResult("probe"), new DeviceStepRunOptions { ChangesDevice = false }, CancellationToken.None);
		ArgumentException refused = Assert.Throws<ArgumentException>(() => runner.CreateFailure("Lab/Other", target, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal(["echo", "probe"], [echoed, probed]);
		Assert.Equal("stepName", refused.ParamName);
	}

	/// <summary>
	/// Verifies that a contract that declares one step name at two versions registers both versions and gives the runner the name once, so that the context of a resolution can be created and the name runs.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_ForOneNameAtTwoVersions_RegistersBothVersionsAndLetsTheRunnerRunTheName()
	{
		// Arrange
		ServiceCollection services = Host(null, new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<IVersionedSteps>("Lab", OWNER, null, static context => new VersionedSteps(context));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceStepRunner runner = ((VersionedSteps)provider.GetRequiredService<IVersionedSteps>()).Context.Runner;
		string result = await runner.RunAsync("Lab/Versioned", runner.ResolveTarget(null), static _ => Task.FromResult("ran"), new DeviceStepRunOptions { ChangesDevice = false }, CancellationToken.None);

		// Assert
		Assert.Equal(["Lab/Versioned", "Lab/Versioned"], builder.OwnedSteps.Select(static step => step.Name));
		Assert.Equal(["V1", "V2"], builder.OwnedSteps.Select(static step => step.Version).Order(StringComparer.Ordinal));
		Assert.Equal("ran", result);
	}

	/// <summary>
	/// Verifies that a second registration of the same contract with another delegate keeps the first: the repeat registers nothing, so the delegate that the container calls is the one of the first call.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_CalledTwiceWithAnotherDelegate_KeepsTheFirstDelegate()
	{
		// Arrange
		ServiceCollection services = Host(null, new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, null, static context => new LabSteps(context));
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, null, static context => new OtherLabSteps(context));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps resolved = provider.GetRequiredService<ILabSteps>();

		// Assert
		Assert.IsType<LabSteps>(resolved);
	}

	#endregion

	#region A run through the runner of the context

	/// <summary>
	/// Verifies, from the container and for the default domain and a keyed one, that a step that runs its body through the runner of its context gets the scrubbing of the secrets of its own domain: the password that the body
	/// prints is not in the failure that reaches the history.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("east")]
	public async Task AddContributedSteps_ARunThroughTheRunnerOfTheContext_ScrubsTheSecretsOfTheDomain(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = Host(serviceKey, new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, serviceKey, static context => new LabSteps(context));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceStepRunner runner = ((LabSteps)(serviceKey is null ? provider.GetRequiredService<ILabSteps>() : provider.GetRequiredKeyedService<ILabSteps>(serviceKey))).Context.Runner;
		DeviceTarget target = runner.ResolveTarget(null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => runner.RunAsync<string>("Lab/Echo", target, static _ => throw new InvalidOperationException($"the device printed {SECRET}"), new DeviceStepRunOptions { ChangesDevice = false }, CancellationToken.None));

		// Assert
		Assert.Equal(HOST, target.Host);
		Assert.StartsWith("[NT:Unknown]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the policy on a connection override that the host bound for the credential domain through the options API reaches the runner of the context, and that the default refuses the override until the host allows it.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("east")]
	public async Task AddContributedSteps_ResolveTarget_FollowsTheOptionsThatTheHostBoundForTheDomain(string? serviceKey)
	{
		// Arrange
		ServiceCollection refusing = Host(serviceKey, new FakeNetTillerClient(), static options => options.AllowRequestConnectionOverride = false);
		ServiceCollection allowing = Host(serviceKey, new FakeNetTillerClient(), static options => options.AllowRequestConnectionOverride = true);
		_ = new OwnerRecordingWorkerBuilder(refusing).AddContributedSteps<ILabSteps>("Lab", OWNER, serviceKey, static context => new LabSteps(context));
		_ = new OwnerRecordingWorkerBuilder(allowing).AddContributedSteps<ILabSteps>("Lab", OWNER, serviceKey, static context => new LabSteps(context));
		await using ServiceProvider refusingProvider = refusing.BuildServiceProvider();
		await using ServiceProvider allowingProvider = allowing.BuildServiceProvider();
		DeviceStepRunner refusingRunner = RunnerOf(refusingProvider, serviceKey);
		DeviceStepRunner allowingRunner = RunnerOf(allowingProvider, serviceKey);
		DeviceConnectionOverrideV2 connection = new("10.9.9.9", null, null);

		// Act
		StepFailureException refused = Assert.Throws<StepFailureException>(() => refusingRunner.ResolveTarget(connection));
		DeviceTarget allowed = allowingRunner.ResolveTarget(connection);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", refused.Message, StringComparison.Ordinal);
		Assert.Equal("10.9.9.9", allowed.Host);
	}

	private static DeviceStepRunner RunnerOf(ServiceProvider provider, string? serviceKey)
		=> ((LabSteps)(serviceKey is null ? provider.GetRequiredService<ILabSteps>() : provider.GetRequiredKeyedService<ILabSteps>(serviceKey))).Context.Runner;

	#endregion

	#region Shared services

	/// <summary>
	/// Verifies that the registration adds the validator of the step options and the telemetry once, however many contracts register, and binds no options: what is left to the host is the binding of its own credential domain.
	/// </summary>
	[Fact]
	public void AddContributedSteps_RegistersTheValidatorAndTheTelemetryOnce_AndBindsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddContributedSteps<ILabSteps>("Lab", OWNER, null, static context => new LabSteps(context));
		_ = builder.AddContributedSteps<ILabExtraSteps>("Lab", OWNER, "east", static context => new LabExtraSteps(context));

		// Assert
		Assert.Equal(1, Count(services, typeof(IValidateOptions<NetTillerStepOptions>)));
		Assert.Equal(1, Count(services, typeof(NetTillerStepTelemetry)));
		Assert.Equal(0, Count(services, typeof(IConfigureOptions<NetTillerStepOptions>)));
	}

	#endregion

	#region Operations of the built-in steps

	/// <summary>
	/// Verifies that a step whose name derives the operation of a built-in step is refused with a fixed text, and that nothing is registered: the engine, the container (not even the validator and the telemetry) and the records of the core are left as they
	/// were, so that a corrected call registers, even one that another package makes for the same pack.
	/// </summary>
	/// <param name="contract">Which contract: the one whose first step derives a built-in operation, or the one whose later step does.</param>
	/// <param name="step">The step that is named in the message.</param>
	/// <param name="operation">The operation that the step derives.</param>
	[Theory]
	[InlineData("first", "Command/Send", "command.send")]
	[InlineData("later", "Config/Get", "config.get")]
	public void AddContributedSteps_WhenANameDerivesABuiltInOperation_IsRefusedAndRegistersNothing(string contract, string step, string operation)
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
		{
			if (contract == "first")
			{
				_ = builder.AddContributedSteps<ICommandSteps>("Command", OWNER, null, static context => new CommandSteps(context));
			}
			else
			{
				_ = builder.AddContributedSteps<IConfigSteps>("Config", OWNER, null, static context => new ConfigSteps(context));
			}
		});

		// Assert
		Assert.Equal($"The step '{step}' is metered as the operation '{operation}', which the built-in steps of NetTiller use. Rename it.", refused.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Equal(0, Count(services, contract == "first" ? typeof(ICommandSteps) : typeof(IConfigSteps)));
		Assert.Empty(services);

		// Act: the corrected call, made by another package for the same pack
		if (contract == "first")
		{
			_ = builder.AddContributedSteps<ICommandDumpSteps>("Command", OTHER_OWNER, null, static context => new CommandDumpSteps(context));
		}
		else
		{
			_ = builder.AddContributedSteps<IConfigDumpSteps>("Config", OTHER_OWNER, null, static context => new ConfigDumpSteps(context));
		}

		// Assert
		(string Name, string Version, string Owner) registered = Assert.Single(builder.OwnedSteps);
		Assert.Equal((contract == "first" ? "Command/Dump" : "Config/Dump", "V1", "Other.Steps"), registered);
		Assert.Equal(1, Count(services, contract == "first" ? typeof(ICommandDumpSteps) : typeof(IConfigDumpSteps)));
		Assert.Equal(1, Count(services, typeof(IValidateOptions<NetTillerStepOptions>)));
		Assert.Equal(1, Count(services, typeof(NetTillerStepTelemetry)));
	}

	#endregion

	#region Samples

	private interface ILabSteps
	{
		[Step(Name = "Lab/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);

		[Step(Name = "Lab/Probe", Version = "V1")]
		Task<string> ProbeAsync(string text);
	}

	private interface ILabExtraSteps
	{
		[Step(Name = "Lab/Extra", Version = "V1")]
		Task<string> ExtraAsync(string text);
	}

	private interface IVersionedSteps
	{
		[Step(Name = "Lab/Versioned", Version = "V1")]
		Task<string> RunV1Async(string text);

		[Step(Name = "Lab/Versioned", Version = "V2")]
		Task<string> RunV2Async(string text);
	}

	private interface ICommandSteps
	{
		[Step(Name = "Command/Send", Version = "V1")]
		Task<string> SendAsync(string text);
	}

	private interface IConfigSteps
	{
		[Step(Name = "Config/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);

		[Step(Name = "Config/Get", Version = "V1")]
		Task<string> GetAsync(string text);
	}

	private interface ICommandDumpSteps
	{
		[Step(Name = "Command/Dump", Version = "V1")]
		Task<string> DumpAsync(string text);
	}

	private interface IConfigDumpSteps
	{
		[Step(Name = "Config/Dump", Version = "V1")]
		Task<string> DumpAsync(string text);
	}

	private sealed class LabSteps(DeviceStepContext context) : ILabSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class OtherLabSteps(DeviceStepContext context) : ILabSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class LabExtraSteps(DeviceStepContext context) : ILabExtraSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> ExtraAsync(string text) => Task.FromResult(text);
	}

	private sealed class VersionedSteps(DeviceStepContext context) : IVersionedSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> RunV1Async(string text) => Task.FromResult(text);

		public Task<string> RunV2Async(string text) => Task.FromResult(text);
	}

	private sealed class CommandSteps(DeviceStepContext context) : ICommandSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> SendAsync(string text) => Task.FromResult(text);
	}

	private sealed class ConfigSteps(DeviceStepContext context) : IConfigSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> GetAsync(string text) => Task.FromResult(text);
	}

	private sealed class CommandDumpSteps(DeviceStepContext context) : ICommandDumpSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> DumpAsync(string text) => Task.FromResult(text);
	}

	private sealed class ConfigDumpSteps(DeviceStepContext context) : IConfigDumpSteps
	{
		public DeviceStepContext Context { get; } = context;

		public Task<string> DumpAsync(string text) => Task.FromResult(text);
	}

	#endregion
}
