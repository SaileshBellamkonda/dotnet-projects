// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests the registration of the activities that a package contributes: the names the engine registers, that a repeat registers nothing, that a clash is refused at registration with the packages named, that the name policy and
/// the operations of the built-in activities are kept, and what the container resolves.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ContributedActivitiesRegistrationTests
{
	private static IDurableTaskWorkerBuilder AddSample(IDurableTaskWorkerBuilder builder, string? serviceKey, Func<DeviceActivityContext, ISampleActivities>? create = null)
		=> builder.AddContributedActivities(
			"Sample",
			ContributedSamples.SAMPLE_OWNER,
			serviceKey,
			create ?? (static context => new SampleActivities(context)));

	#region Registration

	/// <summary>
	/// Verifies that the annotated methods are registered with the worker under the names and versions of their attributes, prefixed with the service key when there is one.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="prefix">The prefix that the registered names are expected to carry.</param>
	[Theory]
	[InlineData(null, "")]
	[InlineData("lab", "lab/")]
	public void AddContributedActivities_RegistersTheAnnotatedMethodsUnderTheirNames(string? serviceKey, string prefix)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey));

		// Assert
		Assert.Equal(
			[(prefix + "Sample/Audit/Write", "V2"), (prefix + "Sample/Echo", "V1")],
			ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that a second registration for one key registers nothing, and that the worker can be built afterwards, which is where the engine would refuse the pile.
	/// </summary>
	/// <param name="serviceKey">The service key of both calls.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddContributedActivities_CalledTwiceForOneKey_RegistersOnce(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey));
		int afterFirst = ContributedSamples.ActivityCreators(services).Length;

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal(2, afterFirst);
		Assert.Equal(2, ContributedSamples.ActivityCreators(services).Length);
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that two credential domains are two registrations: each registers the activities under its own prefix, and the worker can be built with both.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ForTwoKeys_RegistersTheActivitiesOfEachKey()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices("lab", "prod");

		// Act
		services.AddDurableTaskWorker(builder => AddSample(AddSample(builder, "lab"), "prod"));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal(
			[("lab/Sample/Audit/Write", "V2"), ("lab/Sample/Echo", "V1"), ("prod/Sample/Audit/Write", "V2"), ("prod/Sample/Echo", "V1")],
			ContributedSamples.ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that the registration is made once for each service collection and not for each builder: a second <c>AddDurableTaskWorker</c> call hands out another builder over the same collection.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ThroughAnotherBuilderOfTheCollection_RegistersNothingAgain()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		IDurableTaskWorkerBuilder? first = null;
		IDurableTaskWorkerBuilder? second = null;
		services.AddDurableTaskWorker(builder => first = AddSample(builder, null));

		// Act
		services.AddDurableTaskWorker(builder => second = AddSample(builder, null));

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(2, ContributedSamples.ActivityCreators(services).Length);
	}

	/// <summary>
	/// Verifies that the contract is registered with the container as a transient service, keyed by the credential domain when there is one, and that the container resolves what the delegate returns.
	/// </summary>
	[Fact]
	public void AddContributedActivities_RegistersTheContractAsATransientServiceOfTheKey()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(null, "lab");

		// Act
		services.AddDurableTaskWorker(builder => AddSample(AddSample(builder, null), "lab"));

		// Assert
		ServiceDescriptor unkeyed = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISampleActivities) && !descriptor.IsKeyedService);
		ServiceDescriptor keyed = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISampleActivities) && descriptor.IsKeyedService);
		Assert.Equal(ServiceLifetime.Transient, unkeyed.Lifetime);
		Assert.Equal(ServiceLifetime.Transient, keyed.Lifetime);
		Assert.Equal("lab", keyed.ServiceKey);
	}

	/// <summary>
	/// Verifies that the context a delegate receives carries the service key of the registration and the services of the resolution.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddContributedActivities_ResolvesTheActivitiesWithTheServiceKeyAndTheServicesOfTheResolution(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey));
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();

		// Act
		SampleActivities activities = (SampleActivities)(serviceKey is null ? scope.ServiceProvider.GetRequiredService<ISampleActivities>() : scope.ServiceProvider.GetRequiredKeyedService<ISampleActivities>(serviceKey));

		// Assert
		Assert.Equal(serviceKey, activities.Context.ServiceKey);
		Assert.Same(scope.ServiceProvider, activities.Context.Services);
		Assert.NotNull(activities.Context.Client);
	}

	/// <summary>
	/// Verifies that the runner of the context knows the names that the registration contributed and no others.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddContributedActivities_GivesTheRunnerTheContributedNamesOnly(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey));
		using ServiceProvider provider = services.BuildServiceProvider();
		SampleActivities activities = (SampleActivities)(serviceKey is null ? provider.GetRequiredService<ISampleActivities>() : provider.GetRequiredKeyedService<ISampleActivities>(serviceKey));
		DeviceActivityRunner runner = activities.Context.Runner;

		// Act
		DurableTaskFailureException echo = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);
		DurableTaskFailureException audit = runner.CreateFailure("Sample/Audit/Write", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);
		ArgumentException other = Assert.Throws<ArgumentException>(() => runner.CreateFailure("Sample/Other", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false));

		// Assert
		Assert.Equal("[NT:Unknown] x", echo.Message);
		Assert.Equal("[NT:Unknown] x", audit.Message);
		Assert.Equal("activityName", other.ParamName);
	}

	/// <summary>
	/// Verifies that each resolution creates the activities again with the delegate of the first registration, and that a second registration with another delegate does not replace it.
	/// </summary>
	[Fact]
	public void AddContributedActivities_CalledTwiceWithAnotherDelegate_KeepsTheFirstDelegate()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		int firstCalls = 0;
		int secondCalls = 0;
		services.AddDurableTaskWorker(builder => AddSample(builder, null, context =>
		{
			firstCalls++;
			return new SampleActivities(context);
		}));
		services.AddDurableTaskWorker(builder => AddSample(builder, null, context =>
		{
			secondCalls++;
			return new SampleActivities(context);
		}));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISampleActivities first = provider.GetRequiredService<ISampleActivities>();
		ISampleActivities second = provider.GetRequiredService<ISampleActivities>();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(2, firstCalls);
		Assert.Equal(0, secondCalls);
	}

	/// <summary>
	/// Verifies that a registration of the contract that the host made first is kept, as the built-in registration keeps it: the delegate of the package is not used.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddContributedActivities_WhenTheHostRegisteredTheContract_KeepsTheRegistrationOfTheHost(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		SampleActivities hosts = new(null!);
		if (serviceKey is null)
		{
			services.AddSingleton<ISampleActivities>(hosts);
		}
		else
		{
			services.AddKeyedSingleton<ISampleActivities>(serviceKey, hosts);
		}

		int calls = 0;

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey, context =>
		{
			calls++;
			return new SampleActivities(context);
		}));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(hosts, serviceKey is null ? provider.GetRequiredService<ISampleActivities>() : provider.GetRequiredKeyedService<ISampleActivities>(serviceKey));
		Assert.Equal(0, calls);
	}

	/// <summary>
	/// Verifies that the validator of the activity options is registered once for the collection, however many credential domains register activities.
	/// </summary>
	[Fact]
	public void AddContributedActivities_RegistersTheValidatorOfTheActivityOptionsOnce()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(null, "lab");

		// Act
		services.AddDurableTaskWorker(builder => AddSample(AddSample(builder, null), "lab"));

		// Assert
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerActivityOptions>)));
	}

	/// <summary>
	/// Verifies that the telemetry of the activities is registered once for the collection, however many credential domains register activities.
	/// </summary>
	[Fact]
	public void AddContributedActivities_RegistersTheTelemetryOnce()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(null, "lab");

		// Act
		services.AddDurableTaskWorker(builder => AddSample(AddSample(builder, null), "lab"));

		// Assert
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(Internal.NetTillerActivityTelemetry)));
	}

	/// <summary>
	/// Verifies that the method returns the builder it was called on, for the registration and for the repeat that registers nothing, so that calls chain.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ReturnsTheBuilderForTheRegistrationAndForTheRepeat()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		IDurableTaskWorkerBuilder? builder = null;
		IDurableTaskWorkerBuilder? first = null;
		IDurableTaskWorkerBuilder? repeat = null;

		// Act
		services.AddDurableTaskWorker(worker =>
		{
			builder = worker;
			first = AddSample(worker, null);
			repeat = AddSample(worker, null);
		});

		// Assert
		Assert.NotNull(builder);
		Assert.Same(builder, first);
		Assert.Same(builder, repeat);
	}

	/// <summary>
	/// Verifies that an interface that declares one name at two versions registers both versions with the engine, and that the runner of the context knows the name once and runs it.
	/// </summary>
	[Fact]
	public async Task AddContributedActivities_ForOneNameAtTwoVersions_RegistersBothVersionsAndLetsTheRunnerRunTheName()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IEchoVersionsActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static context => new EchoVersionsActivities(context)));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceActivityRunner runner = ((EchoVersionsActivities)provider.GetRequiredService<IEchoVersionsActivities>()).Context.Runner;

		// Act
		string result = await runner.RunAsync("Sample/Echo", new DeviceTarget(TestHarness.HOST), static _ => Task.FromResult("done"), new DeviceActivityRunOptions { ChangesDevice = false }).ConfigureAwait(true);

		// Assert
		Assert.Equal([("Sample/Echo", "V1"), ("Sample/Echo", "V2")], ContributedSamples.ActivityCreators(services));
		Assert.Equal("done", result);
	}

	/// <summary>
	/// Verifies that the activities of the interfaces that an interface extends are contributed with its own: the engine holds all of them, the runner knows an inherited name, and a later registration of the base interface is refused
	/// because its names are held.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ForAnInterfaceThatExtendsAnother_ContributesTheInheritedMethodsToo()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IDerivedSampleActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static context => new DerivedSampleActivities(context)));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceActivityRunner runner = ((DerivedSampleActivities)provider.GetRequiredService<IDerivedSampleActivities>()).Context.Runner;

		// Act
		DurableTaskFailureException inherited = runner.CreateFailure("Sample/Echo", null, DeviceErrorCodes.UNKNOWN, "x", deviceMayHaveChanged: false);
		InvalidOperationException again = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, null)));

		// Assert
		Assert.Equal("[NT:Unknown] x", inherited.Message);
		Assert.Contains("is contributed twice", again.Message, StringComparison.Ordinal);
		Assert.Equal([("Sample/Audit/Write", "V2"), ("Sample/Derived", "V1"), ("Sample/Echo", "V1")], ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that a declared and an inherited method with one name and version are refused at registration, as two declared methods are, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenAnInheritedMethodHasTheNameOfADeclaredOne_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IClashingDerivedActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => null!)));

		// Assert
		Assert.Equal(
			"The activity 'Sample/Echo' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by the package 'Acme.Sample.DTFx.Activities'. Rename one of them, or register only one.",
			clash.Message);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that the name policy applies to an inherited method: an interface that inherits an activity of another pack is refused, and nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenAnInheritedMethodBreaksTheNamePolicy_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		_ = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IForeignDerivedActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => null!)));

		// Assert
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that the engine's own registration, which has no check of its own, leaves a name that is declared and inherited to the engine, which refuses it when the worker is built.
	/// </summary>
	[Fact]
	public void AddAnnotatedActivitiesFromInterface_WhenAnInheritedMethodHasTheNameOfADeclaredOne_FailsWhenTheWorkerIsBuilt()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(static builder => builder.AddAnnotatedActivitiesFromInterface<IClashingDerivedActivities>());

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => ContributedSamples.ResolveHostedServices(services));

		// Assert
		Assert.Equal("Duplicate entry detected: Sample/Echo V1", refused.Message);
	}

	/// <summary>
	/// Verifies what a registration leaves behind when the engine fails after it registered the first activity: the exception reaches the caller as it is, the activity that was registered stays, the contract is not registered, and a later
	/// registration of the same activities is refused at once with the clash named, and does not pile a second creator for the engine to refuse when the worker is built.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenTheEngineFailsAfterTheFirstActivity_LeavesThatActivityAndNoContract()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		InvalidOperationException? failure = null;
		InvalidOperationException? retry = null;

		// Act
		services.AddDurableTaskWorker(builder => failure = Assert.Throws<InvalidOperationException>(() => AddSample(new FailingWorkerBuilder(builder, failOnActivity: 2), null)));
		services.AddDurableTaskWorker(builder => retry = Assert.Throws<InvalidOperationException>(() => AddSample(builder, null)));

		// Assert
		Assert.Equal("The engine refused the registration.", failure?.Message);
		Assert.Equal([("Sample/Echo", "V1")], ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ISampleActivities));
		Assert.Equal(
			"The activity 'Sample/Echo' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by another package or by the host. Rename one of them, or register only one.",
			retry?.Message);
	}

	#endregion

	private sealed class LabActivities : ILabActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);
	}

	private sealed class CommandSendActivities : ICommandSendActivities
	{
		public Task<string> SendAsync(string input) => Task.FromResult(input);
	}

	private sealed class ConfigSaveActivities : IConfigSaveActivities
	{
		public Task<string> SaveAsync(string input) => Task.FromResult(input);
	}

	private sealed class ReservedNameActivities : IReservedNameActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);
	}

	private sealed class UnnamedActivities : IUnnamedActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);
	}

	private sealed class UnversionedActivities : IUnversionedActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);
	}

	private sealed class CommandSecondActivities : ICommandSecondActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);

		public Task<string> SendAsync(string input) => Task.FromResult(input);

		public Task<string> OtherAsync(string input) => Task.FromResult(input);
	}

	private sealed class CommandLastActivities : ICommandLastActivities
	{
		public Task<string> EchoAsync(string input) => Task.FromResult(input);

		public Task<string> OtherAsync(string input) => Task.FromResult(input);

		public Task<string> SendAsync(string input) => Task.FromResult(input);
	}

	private sealed class NoActivities : INoActivities
	{
		public Task NothingAsync() => Task.CompletedTask;
	}
}
