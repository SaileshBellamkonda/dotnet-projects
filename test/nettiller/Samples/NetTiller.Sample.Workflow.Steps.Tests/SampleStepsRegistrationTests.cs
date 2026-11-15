// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// Tests of the verb that registers the step of the sample pack: that a satellite without its pack core fails the start of the host with the fixed text, that a registration is made once, and that a clash with another package is refused at
/// the call with both packages named.
/// </summary>
public sealed class SampleStepsRegistrationTests
{
	private const string OWNER = "GoldBull.NetTiller.Sample";

	private const string OTHER_OWNER = "Other.Package.Steps";

	private const string MISSING_PROTOCOL = "The NetTiller feature 'sample' of the seam 'session-protocol' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.";

	private static string[] StartUpFailures(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
		return [.. refused.Failures];
	}

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(descriptor => descriptor.ServiceType == serviceType && (key is null ? !descriptor.IsKeyedService : descriptor.IsKeyedService && Equals(descriptor.ServiceKey, key)));

	#region Builder

	/// <summary>
	/// Verifies that the verb refuses a missing builder with the name of the parameter, before it touches anything.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_WithoutABuilder_Throws()
	{
		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(static () => SampleWorkflowStepsWorkerBuilderExtensions.AddNetTillerSampleSteps(null!));

		// Assert
		Assert.Equal("builder", refused.ParamName);
	}

	#endregion

	#region Start-up requirement

	/// <summary>
	/// Verifies that a host that adds the satellite and not the sample transport of the pack core fails the start-up validation with the fixed text of the feature requirement, which names the seam and the key, and nothing of the host.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_WithoutThePackCore_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that the requirement is checked when the options are validated and not when the verb is called, so that the order of the calls does not matter: the host that selects the sample transport after it added the satellite passes.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_WithThePackCoreAddedAfterwards_PassesStartUp()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps());
		_ = services.AddNetTillerWithDefaultDrivers().UseSampleProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? thrown = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that the requirement is stated for the credential domain of the key: the sample transport selected for another domain does not satisfy it, and the transport selected for the domain of the key does.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_ForAKeyedDomain_NeedsTheTransportOfThatDomain()
	{
		// Arrange
		ServiceCollection other = new();
		_ = other.AddNetTillerWithDefaultDrivers().UseSampleProtocol();
		_ = other.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps("lab"));
		ServiceCollection own = new();
		_ = own.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseSampleProtocol();
		_ = own.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps("lab"));
		using ServiceProvider provider = own.BuildServiceProvider();

		// Act
		string[] failures = StartUpFailures(other);
		Exception? satisfied = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
		Assert.Null(satisfied);
	}

	#endregion

	#region Once

	/// <summary>
	/// Verifies that the step is registered with the engine under the name and version of its contract, with the owner of the satellite and without a service key for the default domain, and that its implementation is registered once with the container.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_ForTheDefaultDomain_RegistersTheStepWithTheOwner()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddNetTillerSampleSteps();

		// Assert
		Assert.Equal([("Sample/Echo", "V1", OWNER)], builder.OwnedSteps);
		Assert.Empty(builder.UnownedSteps);
		Assert.Equal(1, Count(services, typeof(ISampleSteps)));
	}

	/// <summary>
	/// Verifies that a service key prefixes the runtime name of the step and keys the implementation, and that the verb returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_ForAServiceKey_PrefixesTheNameAndKeysTheImplementation()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		IWorkflowWorkerBuilder returned = builder.AddNetTillerSampleSteps("lab");

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([("lab/Sample/Echo", "V1", OWNER)], builder.OwnedSteps);
		Assert.Equal(1, Count(services, typeof(ISampleSteps), "lab"));
		Assert.Equal(0, Count(services, typeof(ISampleSteps)));
	}

	/// <summary>
	/// Verifies that the second call for one builder and one credential domain registers nothing with the engine and no implementation with the container: the only descriptors that it adds are the start-up validation settings that stating the requirement switches on, which are the
	/// same assignment each time.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_CalledTwiceForOneDomain_RegistersTheStepOnce()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerSampleSteps("lab");
		int descriptors = services.Count;

		// Act
		_ = builder.AddNetTillerSampleSteps("lab");

		// Assert
		Assert.Equal([("lab/Sample/Echo", "V1", OWNER)], builder.OwnedSteps);
		Assert.Equal(1, Count(services, typeof(ISampleSteps), "lab"));
		Assert.All(services.Skip(descriptors), static descriptor => Assert.Equal("StartupValidatorOptions", descriptor.ServiceType.GenericTypeArguments.Single().Name));
	}

	/// <summary>
	/// Verifies that two credential domains on one builder register the step once each under their own prefix, although both names derive one telemetry operation, and that a repeat of either adds nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_ForTwoDomainsOfOneBuilder_RegistersEachDomainOnce()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddNetTillerSampleSteps("east");
		_ = builder.AddNetTillerSampleSteps("west");
		_ = builder.AddNetTillerSampleSteps("east");

		// Assert
		Assert.Equal([("east/Sample/Echo", "V1", OWNER), ("west/Sample/Echo", "V1", OWNER)], builder.OwnedSteps);
	}

	/// <summary>
	/// Verifies, on the real worker, that two calls of the verb leave a worker that builds: the engine refuses a name and version that is registered twice when the worker is built, so a second registration would fail here.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_CalledTwiceOnTheWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton(StoreProxy.Create());
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps());
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerSampleSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
		Assert.Equal(1, Count(services, typeof(ISampleSteps)));
	}

	#endregion

	#region Clash

	/// <summary>
	/// Verifies that another package that names a step with the same telemetry operation is refused at the call, with the names and both owners in the message, whichever package registers first, and that the refused call registers nothing.
	/// </summary>
	/// <param name="sampleFirst">Whether the satellite of the sample registers before the other package.</param>
	/// <param name="expected">The message of the refusal.</param>
	[Theory]
	[InlineData(true, "The names 'Sample/Echo' and 'sample/Echo' map to the same telemetry operation 'sample.echo', contributed by the package 'GoldBull.NetTiller.Sample' and by the package 'Other.Package.Steps'. Rename one of them.")]
	[InlineData(false, "The names 'sample/Echo' and 'Sample/Echo' map to the same telemetry operation 'sample.echo', contributed by the package 'Other.Package.Steps' and by the package 'GoldBull.NetTiller.Sample'. Rename one of them.")]
	public void AddNetTillerSampleSteps_WithAnotherPackageThatDerivesTheSameOperation_IsRefusedNamingBothOwners(bool sampleFirst, string expected)
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		void AddSample() => builder.AddNetTillerSampleSteps();
		void AddOther() => builder.AddContributedSteps<ILowerCaseEchoSteps>("sample", OTHER_OWNER, null, static _ => new LowerCaseEchoSteps());
		Action first = sampleFirst ? AddSample : AddOther;
		Action second = sampleFirst ? AddOther : AddSample;
		first();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(second);

		// Assert
		Assert.Equal(expected, refused.Message);
		Assert.Single(builder.OwnedSteps);
	}

	/// <summary>
	/// Verifies that another package cannot take the pack of the sample, and that the satellite cannot take a pack another package holds: the message names both owners, and nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ForThePackOfTheSample_IsRefusedForAnotherOwner()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerSampleSteps();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps<ISampleEchoElsewhere>("Sample", OTHER_OWNER, null, static _ => new SampleEchoElsewhere()));

		// Assert
		Assert.Equal("The pack 'Sample' is registered by the package 'GoldBull.NetTiller.Sample' and cannot also be registered by the package 'Other.Package.Steps'.", refused.Message);
		Assert.Single(builder.OwnedSteps);
	}

	/// <summary>
	/// Verifies that a service key that a host cannot use for a contribution is refused before the step is registered: a slash is refused by the Core registration, and a word that first-party work reserves is refused by the facade.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_WithAKeyThatIsRefused_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException slash = Assert.Throws<ArgumentException>(() => builder.AddNetTillerSampleSteps("a/b"));
		ArgumentException reserved = Assert.Throws<ArgumentException>(() => builder.AddNetTillerSampleSteps("NetTiller"));

		// Assert
		Assert.Equal("The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain. (Parameter 'serviceKey')", slash.Message);
		Assert.Equal("The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve. (Parameter 'credentialDomain')", reserved.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Equal(0, Count(services, typeof(ISampleSteps), "NetTiller"));
	}

	#endregion

	#region Pack shared with the other engine

	/// <summary>
	/// Verifies that the pack has one owner for the whole host, whichever engine registers the work: after the step of the satellite is registered, an activity of the pack that the Durable Task satellite of the sample registers (the same pack, the owner of the pack as a fixed
	/// literal because this project cannot reference that satellite, and another name) is accepted by the registration of the core on the same service collection, and so is the step of the satellite when the activity was registered first.
	/// </summary>
	/// <param name="satelliteFirst">Whether the step of the satellite is registered before the activity of the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerSampleSteps_WithAnActivityOfThePackUnderTheOwnerOfThePack_IsAcceptedInEitherOrder(bool satelliteFirst)
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		bool engineCalled = false;
		bool AddActivity() => Contributions.TryRegister(services, services, ContributionKind.Activity, "Sample", "GoldBull.NetTiller.Sample", null, typeof(IActivitiesOfAnotherEngine), [("Sample/Other", "V1")], () => { engineCalled = true; });

		// Act
		bool accepted;
		if (satelliteFirst)
		{
			_ = builder.AddNetTillerSampleSteps();
			accepted = AddActivity();
		}
		else
		{
			accepted = AddActivity();
			_ = builder.AddNetTillerSampleSteps();
		}

		// Assert
		Assert.True(accepted);
		Assert.True(engineCalled);
		Assert.Equal([("Sample/Echo", "V1", OWNER)], builder.OwnedSteps);
	}

	/// <summary>
	/// Verifies that the owner of the pack is the only owner that another engine can register under the pack: an activity of the pack under another owner is refused with both owners named, and the engine is not called.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleSteps_WithAnActivityOfThePackUnderAnotherOwner_IsRefusedNamingBothOwners()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerSampleSteps();
		bool engineCalled = false;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(services, services, ContributionKind.Activity, "Sample", OTHER_OWNER, null, typeof(IActivitiesOfAnotherEngine), [("Sample/Other", "V1")], () => { engineCalled = true; }));

		// Assert
		Assert.Equal("The pack 'Sample' is registered by the package 'GoldBull.NetTiller.Sample' and cannot also be registered by the package 'Other.Package.Steps'.", refused.Message);
		Assert.False(engineCalled);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies the names that the satellite registers with against fixed values: the pack is the first segment of the step name, and the owner is the full name of the base package of the pack, the assembly of the pack core, which is neither the assembly that
	/// declares the verb nor the assembly of the contracts.
	/// </summary>
	[Fact]
	public void TheNames_AreTheFixedValuesAndTheOwnerIsTheNameOfThePackCoreAssembly()
	{
		// Arrange
		Assembly declaring = typeof(SampleWorkflowStepsWorkerBuilderExtensions).Assembly;
		Assembly contracts = typeof(ISampleSteps).Assembly;
		Assembly packCore = typeof(SampleNames).Assembly;

		// Act
		string? declaringName = declaring.GetName().Name;
		string? contractsName = contracts.GetName().Name;
		string? packCoreName = packCore.GetName().Name;

		// Assert
		Assert.Equal("Sample", SampleStepsNames.PACK);
		Assert.Equal("GoldBull.NetTiller.Sample", SampleStepsNames.OWNER);
		Assert.Equal("GoldBull.NetTiller.Sample", packCoreName);
		Assert.Equal("GoldBull.NetTiller.Sample.Workflow.Steps", declaringName);
		Assert.Equal("GoldBull.NetTiller.Sample.Workflow.Abstractions", contractsName);
		Assert.Equal("GoldBull.NetTiller.Sample.Workflow", typeof(ISampleSteps).Namespace);
		Assert.Equal("GoldBull.NetTiller.Sample.Workflow.Steps", typeof(SampleWorkflowStepsWorkerBuilderExtensions).Namespace);
	}

	#endregion

	// The contract of an activity that the Durable Task satellite of the pack registers, as far as the registration of the core is concerned.
	private interface IActivitiesOfAnotherEngine;

	// A step of the pack sample whose name differs from the one of the satellite only in case: another pack, the same telemetry operation.
	private interface ILowerCaseEchoSteps
	{
		[Step(Name = "sample/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class LowerCaseEchoSteps : ILowerCaseEchoSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// A step that another package contributes under the pack of the sample.
	private interface ISampleEchoElsewhere
	{
		[Step(Name = "Sample/Elsewhere", Version = "V1")]
		Task<string> ElsewhereAsync(string text);
	}

	private sealed class SampleEchoElsewhere : ISampleEchoElsewhere
	{
		public Task<string> ElsewhereAsync(string text) => Task.FromResult(text);
	}

	// A store that is never called: the worker is only built, never started.
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class StoreProxy : DispatchProxy
	{
		public static IWorkflowStore Create() => DispatchProxy.Create<IWorkflowStore, StoreProxy>();

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException("The store is never called: the worker is only built.");
	}
}
