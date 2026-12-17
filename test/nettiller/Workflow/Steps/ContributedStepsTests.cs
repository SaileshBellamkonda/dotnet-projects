// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of <see cref="ContributedStepsWorkerBuilderExtensions.AddContributedSteps{TSteps}"/>: a package registers its steps once for a builder and a credential domain, a clash with another package is refused at the call with both
/// packages named, and a refused call registers nothing.
/// </summary>
/// <remarks>
/// The packages are the pack <c>Lab</c> (owner <c>Lab.Steps</c>) and the pack <c>Probe</c> (owner <c>Probe.Steps</c>). The recording builder tells a registration made with an owner from one made without, and a real worker builder
/// shows what the engine itself refuses.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ContributedStepsTests
{
	private const string LAB = "Lab";

	private const string LAB_OWNER = "Lab.Steps";

	private const string PROBE = "Probe";

	private const string PROBE_OWNER = "Probe.Steps";

	private const string UNNAMED = "a registration that named no package";

	private const string LAB_PACKAGE = "the package 'Lab.Steps'";

	private static readonly Func<IServiceProvider, StepDefinition> _unused = static _ => throw new NotSupportedException("The factory is never called: nothing here dispatches.");

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	// The message of the engine for a name and version that two registrations hold; the names are the inputs, the wording is the engine's.
	private static string Twice(string name, string first, string second)
		=> $"The step '{name}' (version 'V1') is registered twice: by {first} and by {second}. Rename one of them, or register only one.";

	// The names of the steps of a contract in the order the engine registers them: it reads the methods of the interface in the order reflection lists them, which is not documented, so the tests do not assume it.
	private static string[] StepNamesInEngineOrder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TSteps>()
		=> [.. typeof(TSteps).GetMethods().Select(static method => method.GetCustomAttribute<StepAttribute>()).OfType<StepAttribute>().Select(static step => step.Name)];

	// The host holds the step the engine registers last, so exactly one step of the contract is registered before the engine refuses; the expected messages follow the names that the engine walks, whichever order that is.
	private static void AssertTheEarlierStepsStayAndNothingIsRecorded<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TSteps>(Func<DeviceStepContext, TSteps> create)
		where TSteps : class
	{
		// Arrange
		string[] walked = StepNamesInEngineOrder<TSteps>();
		string first = walked[0];
		string last = walked[^1];
		ServiceCollection services = new();
		WorkflowWorkerBuilder builder = new(services);
		_ = builder.AddStep(_unused, last, "V1");

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps(LAB, LAB_OWNER, null, create));
		InvalidOperationException firstStepKept = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, first, "V1"));
		InvalidOperationException retried = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps(LAB, LAB_OWNER, null, create));

		// Assert
		Assert.Equal(Twice(last, UNNAMED, LAB_PACKAGE), refused.Message);
		Assert.Equal(Twice(first, LAB_PACKAGE, UNNAMED), firstStepKept.Message);
		Assert.Equal(Twice(first, LAB_PACKAGE, LAB_PACKAGE), retried.Message);
		Assert.Equal(0, Count(services, typeof(TSteps)));
	}

	private static string[] OwnedNames(OwnerRecordingWorkerBuilder builder) => [.. builder.OwnedSteps.Select(static step => step.Name).Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that each step of the contract is registered with the engine under the name its attribute gives, with its version, and with the owner of the package, and that none is registered without an owner.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ForAContract_RegistersEachStepWithTheOwnerUnderItsAttributeName()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Equal(["Lab/Echo", "Lab/Probe"], OwnedNames(builder));
		Assert.All(builder.OwnedSteps, static step =>
		{
			Assert.Equal("V1", step.Version);
			Assert.Equal("Lab.Steps", step.Owner);
		});
		Assert.Empty(builder.UnownedSteps);
	}

	/// <summary>
	/// Verifies that a service key prefixes the runtime name of each step, and that the implementation is registered under the key.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WithAServiceKey_PrefixesTheNamesAndKeysTheImplementation()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new LabSteps());

		// Assert
		Assert.Equal(["east/Lab/Echo", "east/Lab/Probe"], OwnedNames(builder));
		Assert.Equal(1, Count(services, typeof(ILabSteps), "east"));
		Assert.Equal(0, Count(services, typeof(ILabSteps)));
	}

	/// <summary>
	/// Verifies that the builder is returned for chaining.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ReturnsTheBuilder()
	{
		// Arrange
		OwnerRecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		IWorkflowWorkerBuilder returned = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>
	/// Verifies that the second call for one builder, pack, key and contract registers nothing with the engine and nothing with the container, and returns the builder as the first did.
	/// </summary>
	[Fact]
	public void AddContributedSteps_CalledTwiceForOneKey_RegistersNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());
		int descriptors = services.Count;

		// Act
		IWorkflowWorkerBuilder returned = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(["Lab/Echo", "Lab/Probe"], OwnedNames(builder));
		Assert.Equal(descriptors, services.Count);
	}

	/// <summary>
	/// Verifies that the marker is per service key: a second key registers its own names, and a repeat of either key adds nothing.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ForTwoKeys_RegistersEachKeyOnceAndRepeatsAddNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new LabSteps());
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "west", static _ => new LabSteps());
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new LabSteps());

		// Assert
		Assert.Equal(["east/Lab/Echo", "east/Lab/Probe", "west/Lab/Echo", "west/Lab/Probe"], OwnedNames(builder));
		Assert.Equal(1, Count(services, typeof(ILabSteps), "east"));
		Assert.Equal(1, Count(services, typeof(ILabSteps), "west"));
	}

	/// <summary>
	/// Verifies that the marker is per worker builder: two builders over one collection each take the registration, because the engine keeps its catalog in the builder.
	/// </summary>
	[Fact]
	public void AddContributedSteps_OnTwoBuildersOfOneCollection_RegistersWithEachBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder first = new(services);
		OwnerRecordingWorkerBuilder second = new(services);

		// Act
		_ = first.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());
		_ = second.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Equal(["Lab/Echo", "Lab/Probe"], OwnedNames(first));
		Assert.Equal(["Lab/Echo", "Lab/Probe"], OwnedNames(second));
		Assert.Equal(1, Count(services, typeof(ILabSteps)));
	}

	/// <summary>
	/// Verifies that the marker is per contract: two interfaces of one pack for one service key both register, with the engine and with the container, and a repeat of either adds nothing.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ForTwoContractsOfOnePackAndKey_RegistersBothAndRepeatsAddNothing()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new LabSteps());
		_ = builder.AddContributedSteps<ILabExtraSteps>(LAB, LAB_OWNER, "east", static _ => new LabExtraSteps());
		int descriptors = services.Count;
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new LabSteps());
		_ = builder.AddContributedSteps<ILabExtraSteps>(LAB, LAB_OWNER, "east", static _ => new LabExtraSteps());

		// Assert
		Assert.Equal(["east/Lab/Echo", "east/Lab/Extra", "east/Lab/Probe"], OwnedNames(builder));
		Assert.Equal(1, Count(services, typeof(ILabSteps), "east"));
		Assert.Equal(1, Count(services, typeof(ILabExtraSteps), "east"));
		Assert.Equal(descriptors, services.Count);
	}

	/// <summary>
	/// Verifies, on a real worker builder, that a step the host registered itself under the same name and version is refused at the call, naming the package and saying that the host's call named none, and that the container is left alone.
	/// </summary>
	[Fact]
	public void AddContributedSteps_AfterTheHostRegisteredTheSameStep_FailsAtTheCallAndLeavesTheContainerAlone()
	{
		// Arrange
		ServiceCollection services = new();
		WorkflowWorkerBuilder builder = new(services);
		_ = builder.AddStep(_unused, "Lab/Echo", "V1");

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps()));

		// Assert
		Assert.Equal("The step 'Lab/Echo' (version 'V1') is registered twice: by a registration that named no package and by the package 'Lab.Steps'. Rename one of them, or register only one.", clash.Message);
		Assert.Equal(0, Count(services, typeof(ILabSteps)));
	}

	/// <summary>
	/// Verifies the reverse order on a real worker builder: the host's own registration of a step that a package contributed is refused at the host's call, naming the package.
	/// </summary>
	[Fact]
	public void AddStep_AfterAPackageContributedTheSameStep_FailsAtTheCallNamingThePackage()
	{
		// Arrange
		ServiceCollection services = new();
		WorkflowWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => builder.AddStep(_unused, "Lab/Echo", "V1"));

		// Assert
		Assert.Equal("The step 'Lab/Echo' (version 'V1') is registered twice: by the package 'Lab.Steps' and by a registration that named no package. Rename one of them, or register only one.", clash.Message);
	}

	/// <summary>
	/// Pins the limit of a refusal by the engine part way through a contract, on a builder that accepts the first step it is given and refuses the second, whichever step of the contract that is: the call fails with the engine's error as it is,
	/// the accepted step stays registered, the container gets nothing, and the call records nothing, so the same call made again registers every step again, with the engine and then with the container.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WhenTheEngineRefusesAfterSomeSteps_RegistersEverythingAgainOnARetry()
	{
		// Arrange
		ServiceCollection services = new();
		OwnerRecordingWorkerBuilder builder = new(services) { FailAfterOwnedSteps = 1 };

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps()));
		int keptAfterTheRefusal = builder.OwnedSteps.Count;
		int descriptorsAfterTheRefusal = Count(services, typeof(ILabSteps));
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());

		// Assert
		Assert.Equal("The engine refuses the registration.", refused.Message);
		Assert.Equal(1, keptAfterTheRefusal);
		Assert.Equal(0, descriptorsAfterTheRefusal);
		Assert.Equal(3, builder.OwnedSteps.Count);
		Assert.Equal(["Lab/Echo", "Lab/Probe"], [.. OwnedNames(builder).Distinct(StringComparer.Ordinal)]);
		Assert.Equal(1, Count(services, typeof(ILabSteps)));
	}

	/// <summary>
	/// Pins the limit of a refusal by the real engine part way through a contract. The host took the step that the engine registers last, so the engine refuses it after it accepted the first: the call fails at that step, the first step
	/// stays in the builder, the container gets nothing, and the call records nothing, so the same call made again meets its own first step and fails there, with the package named as both parties.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WhenTheEngineRefusesALaterStep_KeepsTheEarlierStepsAndRecordsNothing()
		=> AssertTheEarlierStepsStayAndNothingIsRecorded<ILabSteps>(static _ => new LabSteps());

	/// <summary>
	/// Verifies the same limit for a contract that declares its two steps in the other order, so that the step the engine registers first is the other one: the assertions are the same for either order of the methods.
	/// </summary>
	[Fact]
	public void AddContributedSteps_WhenTheEngineRefusesALaterStepOfTheOtherOrder_KeepsTheEarlierStepsAndRecordsNothing()
		=> AssertTheEarlierStepsStayAndNothingIsRecorded<ILabReversedSteps>(static _ => new LabReversedSteps());

	/// <summary>
	/// Verifies that the implementation for the default domain is registered as a transient service made by the given factory.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_RegistersTheImplementationMadeByTheFactory_AsATransientService()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps first = provider.GetRequiredService<ILabSteps>();
		ILabSteps second = provider.GetRequiredService<ILabSteps>();

		// Assert
		Assert.IsType<LabSteps>(first);
		Assert.NotSame(first, second);
	}

	/// <summary>
	/// Verifies that the implementation for a keyed domain is registered under the key, as a transient service made by the given factory.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_RegistersTheImplementationMadeByTheFactory_AsATransientServiceUnderTheKey()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddKeyedSingleton<INetTillerClient>("east", new FakeNetTillerClient());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new KeyedLabSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps first = provider.GetRequiredKeyedService<ILabSteps>("east");
		ILabSteps second = provider.GetRequiredKeyedService<ILabSteps>("east");

		// Assert
		Assert.IsType<KeyedLabSteps>(first);
		Assert.NotSame(first, second);
	}

	/// <summary>
	/// Verifies that a registration of the same service by the host wins over the factory of the package for the default domain, as it does for the built-in steps.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_WhenTheHostRegisteredTheImplementation_KeepsTheHostsRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddTransient<ILabSteps>(static _ => new HostLabSteps());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, null, static _ => new LabSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps resolved = provider.GetRequiredService<ILabSteps>();

		// Assert
		Assert.IsType<HostLabSteps>(resolved);
	}

	/// <summary>
	/// Verifies that a registration of the same service by the host wins over the factory of the package for a keyed domain.
	/// </summary>
	[Fact]
	public async Task AddContributedSteps_WhenTheHostRegisteredTheKeyedImplementation_KeepsTheHostsRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddKeyedTransient<ILabSteps>("east", static (_, _) => new HostLabSteps());
		OwnerRecordingWorkerBuilder builder = new(services);
		_ = builder.AddContributedSteps<ILabSteps>(LAB, LAB_OWNER, "east", static _ => new KeyedLabSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ILabSteps resolved = provider.GetRequiredKeyedService<ILabSteps>("east");

		// Assert
		Assert.IsType<HostLabSteps>(resolved);
	}
}
