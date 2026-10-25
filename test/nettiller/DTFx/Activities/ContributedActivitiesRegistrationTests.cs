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
public sealed class ContributedActivitiesRegistrationTests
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

	#region Clashes

	/// <summary>
	/// Verifies that two packages that claim one runtime name and version are refused at registration with both packages named: the pack <c>lab</c> registers <c>lab/Sample/Echo</c> for the default domain, and the pack
	/// <c>Sample</c> registers <c>Sample/Echo</c> for the domain <c>lab</c>, which is the same name for the engine. The refused registration leaves nothing behind.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenAnotherPackageHoldsTheRuntimeName_ThrowsNamingBothPackagesAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(null, "lab");
		services.AddDurableTaskWorker(builder => builder.AddContributedActivities<ILabActivities>("lab", ContributedSamples.LAB_OWNER, null, static _ => new LabActivities()));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, "lab")));

		// Assert
		Assert.Equal(
			"The activity 'lab/Sample/Echo' (version 'V1') is contributed twice: by the package 'Acme.Lab.DTFx.Activities' and by the package 'Acme.Sample.DTFx.Activities'. Rename one of them, or register only one.",
			clash.Message);
		Assert.Equal([("lab/Sample/Echo", "V1")], ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ISampleActivities));
		Assert.NotEmpty(ContributedSamples.ResolveHostedServices(services));
	}

	/// <summary>
	/// Verifies that a name and version that the host registered with the engine is refused at registration, and that the message names the package and the name as the engine files it (with the prefix of the credential domain), and
	/// says that the other registrant is another package or the host, because a creator carries no owner. The refused registration leaves nothing behind.
	/// </summary>
	/// <param name="serviceKey">The service key.</param>
	/// <param name="hostName">The name the host registered.</param>
	[Theory]
	[InlineData(null, "Sample/Echo")]
	[InlineData("lab", "lab/Sample/Echo")]
	public void AddContributedActivities_WhenTheHostRegisteredTheName_ThrowsNamingThePackageAndRegistersNothing(string? serviceKey, string hostName)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		services.AddDurableTaskWorker(builder => builder.AddActivity(static _ => new HostActivity(), hostName, "V1"));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey)));

		// Assert
		Assert.Equal(
			$"The activity '{hostName}' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by another package or by the host. Rename one of them, or register only one.",
			clash.Message);
		Assert.Equal([(hostName, "V1")], ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ISampleActivities));
		Assert.NotEmpty(ContributedSamples.ResolveHostedServices(services));
	}

	/// <summary>The keys of the credential domains whose text is not safe to repeat in a message, with the text that the message shows for each.</summary>
	/// <value>A key with a letter outside the printable ASCII range and a line break, and a key longer than the 64 characters that a message shows.</value>
	public static TheoryData<string, string> OddKeys => new()
	{
		{ "l\u00e9b\n", "l?b?" },
		{ new string('k', 70), new string('k', 64) },
	};

	/// <summary>
	/// Verifies that the key of the credential domain is shown in the message of a clash as printable text of bounded length, as the messages of the core show it: the key is text that a host configured.
	/// </summary>
	/// <param name="serviceKey">The key of the credential domain.</param>
	/// <param name="shown">The key as the message is expected to show it.</param>
	[Theory]
	[MemberData(nameof(OddKeys))]
	public void AddContributedActivities_WhenTheHostRegisteredTheNameUnderAnOddKey_ShowsTheKeyAsBoundedPrintableText(string serviceKey, string shown)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices(serviceKey);
		services.AddDurableTaskWorker(builder => builder.AddActivity(static _ => new HostActivity(), serviceKey + "/Sample/Echo", "V1"));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey)));

		// Assert
		Assert.Equal(
			$"The activity '{shown}/Sample/Echo' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by another package or by the host. Rename one of them, or register only one.",
			clash.Message);
	}

	/// <summary>
	/// Verifies that every name of the interface is checked against the creators of the collection, and not only the first: a name that the host registered at the second or at the last position is refused, with that name in the message.
	/// Nothing is registered.
	/// </summary>
	/// <param name="hostName">The name that the host registered.</param>
	[Theory]
	[InlineData("Sample/Wide/Two")]
	[InlineData("Sample/Wide/Three")]
	public void AddContributedActivities_WhenTheHostRegisteredALaterName_ThrowsNamingThePackageAndRegistersNothing(string hostName)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(builder => builder.AddActivity(static _ => new HostActivity(), hostName, "V1"));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IWideSampleActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => new WideSampleActivities())));

		// Assert
		Assert.Equal(
			$"The activity '{hostName}' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by another package or by the host. Rename one of them, or register only one.",
			clash.Message);
		Assert.Equal([(hostName, "V1")], ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IWideSampleActivities));
	}

	/// <summary>
	/// Verifies that the check reads the registry of the engine as the engine does: a name that differs only in case is another registration, so both are registered and the worker can be built; and the same name with another
	/// version is another registration.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenTheHostRegisteredTheNameInAnotherCaseOrVersion_RegistersTheActivities()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(builder => builder
			.AddActivity(static _ => new HostActivity(), "sample/Echo", "V1")
			.AddActivity(static _ => new HostActivity(), "Sample/Audit/Write", "V3"));

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, null));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal(
			[("Sample/Audit/Write", "V2"), ("Sample/Audit/Write", "V3"), ("Sample/Echo", "V1"), ("sample/Echo", "V1")],
			ContributedSamples.ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that an activity does not clash with an orchestration of the same name and version: the engine keeps the two in different registries.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WhenTheHostRegisteredAnOrchestrationOfTheName_RegistersTheActivities()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		services.AddDurableTaskWorker(builder => builder.AddOrchestration(static _ => new HostOrchestration(), "Sample/Echo", "V1"));

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, null));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal(2, ContributedSamples.ActivityCreators(services).Length);
		Assert.Equal([("Sample/Echo", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that an activity whose name derives the operation of a built-in activity is refused, because it would be metered in the instruments of that activity and a failure of it would read as one; the operation is derived
	/// without regard to case, as the instruments are named. Nothing is registered.
	/// </summary>
	/// <param name="builtIn">The operation that the name derives.</param>
	/// <param name="name">The name of the activity.</param>
	[Theory]
	[InlineData("command.send", "Command/Send")]
	[InlineData("config.save", "config/SAVE")]
	public void AddContributedActivities_WhenTheNameDerivesABuiltInOperation_ThrowsAndRegistersNothing(string builtIn, string name)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder =>
		{
			if (builtIn == "command.send")
			{
				_ = builder.AddContributedActivities<ICommandSendActivities>("Command", ContributedSamples.SAMPLE_OWNER, null, static _ => new CommandSendActivities());
			}
			else
			{
				_ = builder.AddContributedActivities<IConfigSaveActivities>("config", ContributedSamples.SAMPLE_OWNER, null, static _ => new ConfigSaveActivities());
			}
		}));

		// Assert
		Assert.Equal($"The activity '{name}' is metered as the operation '{builtIn}', which the built-in activities of NetTiller use. Rename it.", refused.Message);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICommandSendActivities) || descriptor.ServiceType == typeof(IConfigSaveActivities));
	}

	/// <summary>
	/// Verifies that every name of the interface is checked against the operations of the built-in activities, and not only the first: a name at the second or at the last position that derives one is refused. Nothing is registered.
	/// </summary>
	/// <param name="position">The position of the name that derives the operation <c>command.send</c>.</param>
	[Theory]
	[InlineData("second")]
	[InlineData("last")]
	public void AddContributedActivities_WhenALaterNameDerivesABuiltInOperation_ThrowsAndRegistersNothing(string position)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder =>
		{
			if (position == "second")
			{
				_ = builder.AddContributedActivities<ICommandSecondActivities>("Command", ContributedSamples.SAMPLE_OWNER, null, static _ => new CommandSecondActivities());
			}
			else
			{
				_ = builder.AddContributedActivities<ICommandLastActivities>("Command", ContributedSamples.SAMPLE_OWNER, null, static _ => new CommandLastActivities());
			}
		}));

		// Assert
		Assert.Equal("The activity 'Command/Send' is metered as the operation 'command.send', which the built-in activities of NetTiller use. Rename it.", refused.Message);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(ICommandSecondActivities) || descriptor.ServiceType == typeof(ICommandLastActivities));
	}

	#endregion

	#region Name policy

	/// <summary>
	/// Verifies that a pack that first-party work reserves is refused, whatever its case, and that nothing is registered.
	/// </summary>
	/// <param name="pack">The pack.</param>
	[Theory]
	[InlineData("NetTiller")]
	[InlineData("ServiceNow")]
	[InlineData("ITSM")]
	[InlineData("DTFx")]
	[InlineData("itsm")]
	public void AddContributedActivities_WithAReservedPack_ThrowsAndRegistersNothing(string pack)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<ISampleActivities>(pack, ContributedSamples.SAMPLE_OWNER, null, static context => new SampleActivities(context))));

		// Assert
		Assert.Equal("pack", refused.ParamName);
		Assert.StartsWith($"The pack '{pack}' is a name that first-party steps, activities and workflows reserve.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that a name that starts with a reserved first segment under the pack of the package is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithANameThatStartsWithAReservedSegment_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IReservedNameActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => new ReservedNameActivities())));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.Contains("The name starts with 'ITSM', which first-party steps, activities and workflows reserve.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that a credential domain key that cannot prefix a contributed name is refused: a blank key, a key with a slash, and a key that first-party work reserves.
	/// </summary>
	/// <param name="serviceKey">The key.</param>
	[Theory]
	[InlineData(" ")]
	[InlineData("a/b")]
	[InlineData("NetTiller")]
	public void AddContributedActivities_WithAKeyThatCannotPrefixAName_ThrowsAndRegistersNothing(string serviceKey)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, serviceKey)));

		// Assert
		Assert.Equal("credentialDomain", refused.ParamName);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a type that is not an interface is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAClass_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities("Sample", ContributedSamples.SAMPLE_OWNER, null, static context => new SampleActivities(context))));

		// Assert
		Assert.Equal("TActivities", refused.ParamName);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that an interface that declares no activity is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_WithAnInterfaceThatDeclaresNoActivity_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedActivities<INoActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => new NoActivities())));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that an activity attribute that holds no name or no version is refused with the text of the registry, which says that the attribute is incomplete, and that nothing is registered.
	/// </summary>
	/// <param name="missing">The part that the attribute lacks.</param>
	[Theory]
	[InlineData("name")]
	[InlineData("version")]
	public void AddContributedActivities_WithAnAttributeThatLacksANameOrAVersion_ThrowsAndRegistersNothing(string missing)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder =>
		{
			if (missing == "name")
			{
				_ = builder.AddContributedActivities<IUnnamedActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => new UnnamedActivities());
			}
			else
			{
				_ = builder.AddContributedActivities<IUnversionedActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, static _ => new UnversionedActivities());
			}
		}));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.StartsWith("Every entry of the names must hold a name and a version.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that each argument is checked before anything else, whatever else is wrong with the call: a missing pack or owner is reported as missing even when the contract is not an interface.
	/// </summary>
	/// <param name="argument">What is missing.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("builder", "builder")]
	[InlineData("pack", "pack")]
	[InlineData("owner", "owner")]
	[InlineData("create", "create")]
	[InlineData("pack.class", "pack")]
	[InlineData("owner.class", "owner")]
	public void AddContributedActivities_WithANullArgument_Throws(string argument, string parameter)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices([null]);
		Func<DeviceActivityContext, ISampleActivities> create = static context => new SampleActivities(context);
		IDurableTaskWorkerBuilder? captured = null;
		services.AddDurableTaskWorker(builder => captured = builder);
		IDurableTaskWorkerBuilder worker = captured!;

		// Act
		ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => _ = argument switch
		{
			"builder" => ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedActivities(null!, "Sample", ContributedSamples.SAMPLE_OWNER, null, create),
			"pack" => worker.AddContributedActivities(null!, ContributedSamples.SAMPLE_OWNER, null, create),
			"owner" => worker.AddContributedActivities("Sample", null!, null, create),
			"pack.class" => worker.AddContributedActivities(null!, ContributedSamples.SAMPLE_OWNER, null, static context => new SampleActivities(context)),
			"owner.class" => worker.AddContributedActivities("Sample", null!, null, static context => new SampleActivities(context)),
			_ => worker.AddContributedActivities<ISampleActivities>("Sample", ContributedSamples.SAMPLE_OWNER, null, null!),
		});

		// Assert
		Assert.Equal(parameter, thrown.ParamName);
		Assert.Empty(ContributedSamples.ActivityCreators(services));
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
