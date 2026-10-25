// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests the registration of the orchestration classes that a package contributes: the names the engine registers, that a repeat registers nothing, that a class the engine would not run under its name is refused, that a clash
/// is refused at registration, and that the name policy is kept.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContributedOrchestrationsRegistrationTests
{
	private static IDurableTaskWorkerBuilder AddSample(IDurableTaskWorkerBuilder builder, params IReadOnlyList<Type> types)
		=> builder.AddContributedOrchestrations("Sample", ContributedSamples.SAMPLE_OWNER, types);

	#region Registration

	/// <summary>
	/// Verifies that the classes are registered with the worker under the names and versions of their own attributes, without a prefix.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_RegistersTheClassesUnderTheirNames()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration)));

		// Assert
		Assert.Equal([("Sample/Audit/Run", "V2"), ("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a second registration of the same classes registers nothing, and that the worker can be built afterwards, which is where the engine would refuse the pile.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_CalledTwice_RegistersOnce()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration)));

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration)));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal([("Sample/Audit/Run", "V2"), ("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that a class is registered once and the classes that are new are registered by a later call: the registration is made for each class.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_CalledAgainWithAnotherClass_RegistersOnlyTheNewClass()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration)));

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration)));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal([("Sample/Audit/Run", "V2"), ("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that the method returns the builder it was called on, for the registration and for the repeat that registers nothing, so that calls chain.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_ReturnsTheBuilderForTheRegistrationAndForTheRepeat()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		IDurableTaskWorkerBuilder? builder = null;
		IDurableTaskWorkerBuilder? first = null;
		IDurableTaskWorkerBuilder? repeat = null;

		// Act
		services.AddDurableTaskWorker(worker =>
		{
			builder = worker;
			first = AddSample(worker, typeof(SampleOrchestration));
			repeat = AddSample(worker, typeof(SampleOrchestration));
		});

		// Assert
		Assert.NotNull(builder);
		Assert.Same(builder, first);
		Assert.Same(builder, repeat);
	}

	#endregion

	#region Guards

	/// <summary>
	/// Verifies that an abstract class is refused, and that no class of the call is registered, not even the valid one before it.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAnAbstractClass_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(AbstractSampleOrchestration))));

		// Assert
		Assert.Equal("The orchestration type must be a concrete class.", refused.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a class that carries no attribute of its own is refused although its base class carries one: a class is registered under the attribute that it carries itself, as the registration of the ServiceNow product reads it.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAClassThatInheritsTheAttribute_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(DerivedSampleOrchestration))));

		// Assert
		Assert.Equal(
			"The orchestration type must carry its own [Orchestration] attribute with a name and a version; an attribute that only a base class carries does not count.",
			refused.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a class that is not an orchestration is refused although it carries the attribute.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAClassThatIsNotAnOrchestration_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(NotAnOrchestration))));

		// Assert
		Assert.Equal("The type is not a durable task orchestration: it does not derive from TaskOrchestration.", refused.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that an interface is refused as an abstract class is.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAnInterface_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(ISampleActivities))));

		// Assert
		Assert.Equal("The orchestration type must be a concrete class.", refused.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that an attribute that holds no name, no version or neither is refused.
	/// </summary>
	/// <param name="type">The class whose attribute is incomplete.</param>
	[Theory]
	[InlineData(typeof(UnnamedSampleOrchestration))]
	[InlineData(typeof(NameOnlySampleOrchestration))]
	[InlineData(typeof(VersionOnlySampleOrchestration))]
	public void AddContributedOrchestrations_WithAnAttributeThatLacksANameOrAVersion_ThrowsAndRegistersNothing(Type type)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, type)));

		// Assert
		Assert.Equal("The [Orchestration] attribute of the type must hold a name and a version.", refused.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	#endregion

	#region Clashes

	/// <summary>
	/// Verifies that a name and version that the host registered with the engine is refused at registration, whatever the position of the class in the call, with the package named and the other registrant described as another package or the
	/// host, and that no class of the call is registered, not even those before the refused one.
	/// </summary>
	/// <param name="hostName">The name that the host registered.</param>
	/// <param name="hostVersion">The version that the host registered.</param>
	[Theory]
	[InlineData("Sample/Run", "V1")]
	[InlineData("Sample/Audit/Run", "V2")]
	[InlineData("Sample/Report/Run", "V1")]
	public void AddContributedOrchestrations_WhenTheHostRegisteredTheName_ThrowsNamingThePackageAndRegistersNothing(string hostName, string hostVersion)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => builder.AddOrchestration(static _ => new HostOrchestration(), hostName, hostVersion));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration), typeof(SampleReportOrchestration))));

		// Assert
		Assert.Equal(
			$"The orchestration '{hostName}' (version '{hostVersion}') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by another package or by the host. Rename one of them, or register only one.",
			clash.Message);
		Assert.Equal([(hostName, hostVersion)], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(ContributedSamples.ResolveHostedServices(services));
	}

	/// <summary>
	/// Verifies that an orchestration does not clash with an activity of the same name and version: the engine keeps the two in different registries.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WhenTheHostRegisteredAnActivityOfTheName_RegistersTheOrchestration()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => builder.AddActivity(static _ => new HostActivity(), "Sample/Run", "V1"));

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration)));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.ActivityCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that two classes of one call that claim one name and version are refused with the package named for both, and that no class of the call is registered, not even the one before the refused class.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithTwoClassesOfOneName_ThrowsNamingThePackageTwiceAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleOrchestrationTwin))));

		// Assert
		Assert.Equal(
			"The orchestration 'Sample/Run' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by the package 'Acme.Sample.DTFx.Activities'. Rename one of them, or register only one.",
			clash.Message);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a class whose name and version an earlier call registered is refused with the package named for both, and that no class of the later call is registered, not even the valid one before it.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WhenAnEarlierCallRegisteredTheName_ThrowsNamingThePackageTwiceAndRegistersNothingOfTheCall()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration)));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleAuditOrchestration), typeof(SampleOrchestrationTwin))));

		// Assert
		Assert.Equal(
			"The orchestration 'Sample/Run' (version 'V1') is contributed twice: by the package 'Acme.Sample.DTFx.Activities' and by the package 'Acme.Sample.DTFx.Activities'. Rename one of them, or register only one.",
			clash.Message);
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a class that is named twice in one call is one registration, as a repeat in a later call is, and not a clash with itself.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithTheSameClassTwiceInOneCall_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleOrchestration)));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies what a registration leaves behind when the engine fails at the second class, after the checks of the whole call passed: the exception reaches the caller as it is, the class before it stays registered, and the class that
	/// failed is not.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WhenTheEngineFailsAtASecondClass_KeepsTheClassBeforeIt()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		InvalidOperationException? failure = null;

		// Act
		services.AddDurableTaskWorker(builder => failure = Assert.Throws<InvalidOperationException>(() => AddSample(new FailingWorkerBuilder(builder, failOnOrchestration: 2), typeof(SampleOrchestration), typeof(SampleAuditOrchestration))));

		// Assert
		Assert.Equal("The engine refused the registration.", failure?.Message);
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a second owner for a pack is refused with both owners named, and that nothing is registered for it.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_ForAPackThatAnotherOwnerHolds_ThrowsNamingBothOwners()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration)));

		// Act
		InvalidOperationException clash = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedOrchestrations("Sample", ContributedSamples.LAB_OWNER, typeof(SampleAuditOrchestration))));

		// Assert
		Assert.Equal("The pack 'Sample' is registered by the package 'Acme.Sample.DTFx.Activities' and cannot also be registered by the package 'Acme.Lab.DTFx.Activities'.", clash.Message);
		Assert.Equal([("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
	}

	#endregion

	#region Name policy

	/// <summary>
	/// Verifies that a pack that first-party work reserves is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAReservedPack_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddContributedOrchestrations("ServiceNow", ContributedSamples.SAMPLE_OWNER, typeof(SampleOrchestration))));

		// Assert
		Assert.Equal("pack", refused.ParamName);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	/// <summary>
	/// Verifies that a name policy problem of a class that is not the first of the call refuses the call whole: no class is registered, not even the valid one before it, and the refusal records nothing, so that a corrected call
	/// registers the classes.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithAReservedSegmentInASecondClass_ThrowsAndRegistersNothingOfTheCall()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(ReservedNameOrchestration))));
		int afterRefusal = ContributedSamples.OrchestrationCreators(services).Length;
		services.AddDurableTaskWorker(builder => AddSample(builder, typeof(SampleOrchestration), typeof(SampleAuditOrchestration)));
		List<IHostedService> hosted = ContributedSamples.ResolveHostedServices(services);

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.Equal(0, afterRefusal);
		Assert.Equal([("Sample/Audit/Run", "V2"), ("Sample/Run", "V1")], ContributedSamples.OrchestrationCreators(services));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies that a name that starts with a reserved first segment under the pack of the package is refused, and that nothing is registered.
	/// </summary>
	[Fact]
	public void AddContributedOrchestrations_WithANameThatStartsWithAReservedSegment_ThrowsAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();

		// Act
		ArgumentException refused = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => AddSample(builder, typeof(ReservedNameOrchestration))));

		// Assert
		Assert.Equal("names", refused.ParamName);
		Assert.Contains("The name starts with 'ITSM', which first-party steps, activities and workflows reserve.", refused.Message, StringComparison.Ordinal);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that each argument is checked before anything is registered, and before anything else is judged: a missing builder, pack, owner or list, an empty list and a null entry; a missing pack or owner is reported as missing although the
	/// list is empty or holds a class that is refused.
	/// </summary>
	/// <param name="argument">What is wrong with the arguments.</param>
	/// <param name="parameter">The name of the parameter that the exception names.</param>
	[Theory]
	[InlineData("builder", "builder")]
	[InlineData("pack", "pack")]
	[InlineData("owner", "owner")]
	[InlineData("types", "orchestrationTypes")]
	[InlineData("empty", "orchestrationTypes")]
	[InlineData("entry", "orchestrationTypes")]
	[InlineData("pack.empty", "pack")]
	[InlineData("owner.empty", "owner")]
	[InlineData("pack.type", "pack")]
	[InlineData("owner.type", "owner")]
	public void AddContributedOrchestrations_WithABadArgument_Throws(string argument, string parameter)
	{
		// Arrange
		ServiceCollection services = ContributedSamples.NewServices();
		IDurableTaskWorkerBuilder? captured = null;
		services.AddDurableTaskWorker(builder => captured = builder);
		IDurableTaskWorkerBuilder worker = captured!;
		Type[] one = [typeof(SampleOrchestration)];

		// Act
		ArgumentException thrown = Assert.ThrowsAny<ArgumentException>(() => _ = argument switch
		{
			"builder" => ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedOrchestrations(null!, "Sample", ContributedSamples.SAMPLE_OWNER, one),
			"pack" => worker.AddContributedOrchestrations(null!, ContributedSamples.SAMPLE_OWNER, one),
			"owner" => worker.AddContributedOrchestrations("Sample", null!, one),
			"types" => worker.AddContributedOrchestrations("Sample", ContributedSamples.SAMPLE_OWNER, null!),
			"empty" => worker.AddContributedOrchestrations("Sample", ContributedSamples.SAMPLE_OWNER, []),
			"pack.empty" => worker.AddContributedOrchestrations(null!, ContributedSamples.SAMPLE_OWNER, []),
			"owner.empty" => worker.AddContributedOrchestrations("Sample", null!, []),
			"pack.type" => worker.AddContributedOrchestrations(null!, ContributedSamples.SAMPLE_OWNER, typeof(AbstractSampleOrchestration)),
			"owner.type" => worker.AddContributedOrchestrations("Sample", null!, typeof(AbstractSampleOrchestration)),
			_ => worker.AddContributedOrchestrations("Sample", ContributedSamples.SAMPLE_OWNER, typeof(SampleOrchestration), null!),
		});

		// Assert
		Assert.Equal(argument == "empty" ? typeof(ArgumentException) : typeof(ArgumentNullException), thrown.GetType());
		Assert.Equal(parameter, thrown.ParamName);
		Assert.Empty(ContributedSamples.OrchestrationCreators(services));
	}

	#endregion
}
