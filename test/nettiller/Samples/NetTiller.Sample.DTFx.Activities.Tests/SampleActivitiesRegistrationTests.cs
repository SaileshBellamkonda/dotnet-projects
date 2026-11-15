// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// Tests of the verb that registers the activity of the sample pack: that a satellite without its pack core fails the start of the host with the fixed text, that a registration is made once for a collection, and that a clash with another package is
/// refused at the call with both packages named.
/// </summary>
public sealed class SampleActivitiesRegistrationTests
{
	private const string OTHER_OWNER = "Other.Package.Activities";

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
	public void AddNetTillerSampleActivities_WithoutABuilder_Throws()
	{
		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(static () => SampleDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerSampleActivities(null!));

		// Assert
		Assert.Equal("builder", refused.ParamName);
	}

	#endregion

	#region Start-up requirement

	/// <summary>
	/// Verifies that a host that adds the satellite and not the sample transport of the pack core fails the start-up validation with the fixed text of the feature requirement, which names the seam and the key, and nothing of the host.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_WithoutThePackCore_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that the requirement is checked when the options are validated and not when the verb is called, so that the order of the calls does not matter: the host that selects the sample transport after it added the satellite passes.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_WithThePackCoreAddedAfterwards_PassesStartUp()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());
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
	public void AddNetTillerSampleActivities_ForAKeyedDomain_NeedsTheTransportOfThatDomain()
	{
		// Arrange
		ServiceCollection other = SampleHost.NewServices();
		_ = other.AddNetTillerWithDefaultDrivers().UseSampleProtocol();
		_ = other.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("lab"));
		ServiceCollection own = SampleHost.NewServices();
		_ = own.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseSampleProtocol();
		_ = own.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("lab"));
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
	/// Verifies that the activity is registered with the engine under the name and version of its contract, without a service key for the default domain, and that its implementation is registered once with the container.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_ForTheDefaultDomain_RegistersTheActivityOnce()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());

		// Assert
		Assert.Equal([("Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
		Assert.Equal(1, Count(services, typeof(ISampleActivities)));
	}

	/// <summary>
	/// Verifies that a service key prefixes the runtime name of the activity and keys the implementation, and that the verb returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_ForAServiceKey_PrefixesTheNameAndKeysTheImplementation()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		IDurableTaskWorkerBuilder? given = null;
		IDurableTaskWorkerBuilder? returned = null;

		// Act
		_ = services.AddDurableTaskWorker(builder =>
		{
			given = builder;
			returned = builder.AddNetTillerSampleActivities("lab");
		});

		// Assert
		Assert.NotNull(given);
		Assert.Same(given, returned);
		Assert.Equal([("lab/Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
		Assert.Equal(1, Count(services, typeof(ISampleActivities), "lab"));
		Assert.Equal(0, Count(services, typeof(ISampleActivities)));
	}

	/// <summary>
	/// Verifies that the second call for one credential domain registers nothing with the engine and no implementation with the container, whether it is made on the same builder or on the builder that a second <c>AddDurableTaskWorker</c> call hands out over
	/// the same collection.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_CalledTwiceForOneDomain_RegistersTheActivityOnce()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("lab"));

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("lab").AddNetTillerSampleActivities("lab"));

		// Assert
		Assert.Equal([("lab/Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
		Assert.Equal(1, Count(services, typeof(ISampleActivities), "lab"));
	}

	/// <summary>
	/// Verifies that two credential domains are two registrations, each under its own prefix although both names derive one telemetry operation, and that the worker can be built with both, and with a repeat of either.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_ForTwoDomains_RegistersEachDomainOnceAndLeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("east").AddNetTillerSampleActivities("west").AddNetTillerSampleActivities("east"));
		List<IHostedService> hosted = SampleHost.BuildWorker(services);

		// Assert
		Assert.Equal([("east/Sample/Echo", "V1"), ("west/Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies, on the real worker, that two calls of the verb leave a worker that builds: the engine keeps both of a name and version that is registered twice and refuses them when the worker is built, so a second registration would fail here.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_CalledTwiceOnTheWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());

		// Act
		List<IHostedService> hosted = SampleHost.BuildWorker(services);

		// Assert
		Assert.NotEmpty(hosted);
		Assert.Equal([("Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
	}

	#endregion

	#region Clash

	/// <summary>
	/// Verifies that another package that names an activity with the same telemetry operation is refused at the call, with the names and both owners in the message, whichever package registers first, and that the refused call registers nothing.
	/// </summary>
	/// <param name="sampleFirst">Whether the satellite of the sample registers before the other package.</param>
	/// <param name="expected">The message of the refusal.</param>
	[Theory]
	[InlineData(true, "The names 'Sample/Echo' and 'sample/Echo' map to the same telemetry operation 'sample.echo', contributed by the package 'GoldBull.NetTiller.Sample' and by the package 'Other.Package.Activities'. Rename one of them.")]
	[InlineData(false, "The names 'sample/Echo' and 'Sample/Echo' map to the same telemetry operation 'sample.echo', contributed by the package 'Other.Package.Activities' and by the package 'GoldBull.NetTiller.Sample'. Rename one of them.")]
	public void AddNetTillerSampleActivities_WithAnotherPackageThatDerivesTheSameOperation_IsRefusedNamingBothOwners(bool sampleFirst, string expected)
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		static void AddSample(IDurableTaskWorkerBuilder builder) => builder.AddNetTillerSampleActivities();
		static void AddOther(IDurableTaskWorkerBuilder builder) => builder.AddContributedActivities<ILowerCaseEchoActivities>("sample", OTHER_OWNER, null, static _ => new LowerCaseEchoActivities());
		_ = services.AddDurableTaskWorker(sampleFirst ? AddSample : AddOther);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(sampleFirst ? AddOther : AddSample));

		// Assert
		Assert.Equal(expected, refused.Message);
		Assert.Single(SampleHost.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that another package cannot take the pack of the sample: the message names both owners, and nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ForThePackOfTheSample_IsRefusedForAnotherOwner()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(static builder => builder.AddContributedActivities<ISampleEchoElsewhere>("Sample", OTHER_OWNER, null, static _ => new SampleEchoElsewhere())));

		// Assert
		Assert.Equal("The pack 'Sample' is registered by the package 'GoldBull.NetTiller.Sample' and cannot also be registered by the package 'Other.Package.Activities'.", refused.Message);
		Assert.Single(SampleHost.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that an activity that the host registered under the same name and version is refused at the call, and that the message says that the other side is another package or the host, because the engine records no owner for it.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_WithTheSameNameRegisteredByTheHost_IsRefusedAtTheCall()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddAnnotatedActivitiesFromInterface<ISampleActivities>());

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities()));

		// Assert
		Assert.Equal("The activity 'Sample/Echo' (version 'V1') is contributed twice: by the package 'GoldBull.NetTiller.Sample' and by another package or by the host. Rename one of them, or register only one.", refused.Message);
		Assert.Equal(0, Count(services, typeof(ISampleActivities)));
	}

	/// <summary>
	/// Verifies that a service key that a host cannot use for a contribution is refused before the activity is registered: a slash is refused by the Core registration, and a word that first-party work reserves is refused by the facade.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_WithAKeyThatIsRefused_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();

		// Act
		ArgumentException slash = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("a/b")));
		ArgumentException reserved = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities("NetTiller")));

		// Assert
		Assert.Equal("The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain. (Parameter 'serviceKey')", slash.Message);
		Assert.Equal("The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve. (Parameter 'credentialDomain')", reserved.Message);
		Assert.Empty(SampleHost.ActivityCreators(services));
		Assert.Equal(0, Count(services, typeof(ISampleActivities), "NetTiller"));
	}

	#endregion

	#region Pack shared with the other engine

	/// <summary>
	/// Verifies that the pack has one owner for the whole host, whichever engine registers the work: after the activity of the satellite is registered, a step of the pack that the workflow satellite of the sample registers (the same pack, the owner of the pack as a fixed
	/// literal because this project cannot reference that satellite, and another name) is accepted by the registration of the core on the same service collection, and so is the activity of the satellite when the step was registered first.
	/// </summary>
	/// <param name="satelliteFirst">Whether the activity of the satellite is registered before the step of the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerSampleActivities_WithAStepOfThePackUnderTheOwnerOfThePack_IsAcceptedInEitherOrder(bool satelliteFirst)
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		bool engineCalled = false;
		bool AddStep() => Contributions.TryRegister(services, new object(), ContributionKind.Step, "Sample", "GoldBull.NetTiller.Sample", null, typeof(IStepsOfAnotherEngine), [("Sample/Other", "V1")], () => { engineCalled = true; });

		// Act
		bool accepted;
		if (satelliteFirst)
		{
			_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());
			accepted = AddStep();
		}
		else
		{
			accepted = AddStep();
			_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());
		}

		// Assert
		Assert.True(accepted);
		Assert.True(engineCalled);
		Assert.Equal([("Sample/Echo", "V1")], SampleHost.ActivityCreators(services));
	}

	/// <summary>
	/// Verifies that the owner of the pack is the only owner that another engine can register under the pack: a step of the pack under another owner is refused with both owners named, and the engine is not called.
	/// </summary>
	[Fact]
	public void AddNetTillerSampleActivities_WithAStepOfThePackUnderAnotherOwner_IsRefusedNamingBothOwners()
	{
		// Arrange
		ServiceCollection services = SampleHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerSampleActivities());
		bool engineCalled = false;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(services, new object(), ContributionKind.Step, "Sample", OTHER_OWNER, null, typeof(IStepsOfAnotherEngine), [("Sample/Other", "V1")], () => { engineCalled = true; }));

		// Assert
		Assert.Equal("The pack 'Sample' is registered by the package 'GoldBull.NetTiller.Sample' and cannot also be registered by the package 'Other.Package.Activities'.", refused.Message);
		Assert.False(engineCalled);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies the names that the satellite registers with against fixed values: the pack is the first segment of the activity name, and the owner is the full name of the base package of the pack, the assembly of the pack core, which is neither the assembly that
	/// declares the verb nor the assembly of the contracts.
	/// </summary>
	[Fact]
	public void TheNames_AreTheFixedValuesAndTheOwnerIsTheNameOfThePackCoreAssembly()
	{
		// Arrange
		Assembly declaring = typeof(SampleDTFxActivitiesDurableTaskWorkerBuilderExtensions).Assembly;
		Assembly contracts = typeof(ISampleActivities).Assembly;
		Assembly packCore = typeof(SampleNames).Assembly;

		// Act
		string? declaringName = declaring.GetName().Name;
		string? contractsName = contracts.GetName().Name;
		string? packCoreName = packCore.GetName().Name;

		// Assert
		Assert.Equal("Sample", SampleActivitiesNames.PACK);
		Assert.Equal("GoldBull.NetTiller.Sample", SampleActivitiesNames.OWNER);
		Assert.Equal("GoldBull.NetTiller.Sample", packCoreName);
		Assert.Equal("GoldBull.NetTiller.Sample.DTFx.Activities", declaringName);
		Assert.Equal("GoldBull.NetTiller.Sample.DTFx.Abstractions", contractsName);
		Assert.Equal("GoldBull.NetTiller.Sample.DTFx", typeof(ISampleActivities).Namespace);
		Assert.Equal("GoldBull.NetTiller.Sample.DTFx.Activities", typeof(SampleDTFxActivitiesDurableTaskWorkerBuilderExtensions).Namespace);
	}

	#endregion

	// The contract of a step that the workflow satellite of the pack registers, as far as the registration of the core is concerned.
	private interface IStepsOfAnotherEngine;

	// An activity of the pack sample whose name differs from the one of the satellite only in case: another pack, the same telemetry operation.
	private interface ILowerCaseEchoActivities
	{
		[Activity(Name = "sample/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	private sealed class LowerCaseEchoActivities : ILowerCaseEchoActivities
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	// An activity that another package contributes under the pack of the sample.
	private interface ISampleEchoElsewhere
	{
		[Activity(Name = "Sample/Elsewhere", Version = "V1")]
		Task<string> ElsewhereAsync(string text);
	}

	private sealed class SampleEchoElsewhere : ISampleEchoElsewhere
	{
		public Task<string> ElsewhereAsync(string text) => Task.FromResult(text);
	}
}
