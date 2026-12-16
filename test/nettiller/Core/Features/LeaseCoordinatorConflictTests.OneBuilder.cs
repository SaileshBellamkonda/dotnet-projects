// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class LeaseCoordinatorConflictTests
{
	#region Information: one builder

	/// <summary>
	/// Verifies that a second selection from the same builder is information and not a problem: the last one wins, the options validate and the client resolves.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_TwiceFromOneBuilderWithDifferentTypes_IsInformationAndTheLastWins()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>().UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "SecondCoordinator", null, FeatureSeverity.Information, REPLACED_TEXT, FeatureOwners.CORE), finding);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<INetTillerClient>();
		_ = Assert.IsType<SecondCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the same instance selected twice from one builder is information only.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_TwiceFromOneBuilderWithTheSameInstance_IsInformationOnly()
	{
		// Arrange
		FirstCoordinator shared = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(shared).UseLeaseCoordinator(shared);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Same(shared, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that a keyed builder that is the only one to select is not a problem and is not information either: the coordinator is shared by every credential domain, and it is in force in all of them.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_OnAKeyedBuilderAlone_IsSharedByEveryDomainWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<FirstCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = CatalogOf(provider);

		// Assert
		Assert.Empty(LeaseFindings(provider));
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, "FirstCoordinator"));
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, "FirstCoordinator", "lab"));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that a selection by a verb of another package, replaced by a selection of the same builder, is information that names the replacement as made by another package.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoOwnersInOneBuilder_IsInformationNamingAnotherPackage()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();

		// Act
		_ = UseLeasesOf(builder, CONTOSO, new SecondCoordinator());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "SecondCoordinator", null, FeatureSeverity.Information, REPLACED_OTHER_OWNER_TEXT, CONTOSO), finding);
		FeatureRecord inForce = Assert.Single(LeaseRecords(CatalogOf(provider).Effective));
		Assert.Equal(CONTOSO, inForce.Owner);
	}

	/// <summary>
	/// Verifies that the verb of NetTiller.Core after the verb of another package, in the same builder, replaces it with information only, as a host that has the last word does.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ByTheHostAfterAnotherPackage_ReplacesItWithInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = UseLeasesOf(services.AddNetTillerWithDefaultDrivers(), CONTOSO, new FirstCoordinator());
		SecondCoordinator host = new();

		// Act
		_ = builder.UseLeaseCoordinator(host);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(REPLACED_OTHER_OWNER_TEXT, finding.Text);
		Assert.Equal(FeatureOwners.CORE, finding.Owner);
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that a selection between the selections of two other packages in one builder is information each time, and that the options validate.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ByTheHostBetweenTwoPackages_IsInformationOnly()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = UseLeasesOf(services.AddNetTillerWithDefaultDrivers(), CONTOSO, new FirstCoordinator());

		// Act
		_ = builder.UseLeaseCoordinator(new ThirdCoordinator());
		_ = UseLeasesOf(builder, "Fabrikam.NetTiller.Leases", new SecondCoordinator());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		List<FeatureFinding> findings = LeaseFindings(provider);
		Assert.Equal(2, findings.Count);
		Assert.All(findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = Assert.IsType<SecondCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that a later selection does not settle an earlier conflict: the problem stays in the findings and the options still fail, because the log keeps what happened and a selection from the builder of the last
	/// selection is information only.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterAConflict_ByTheBuilderOfTheLastSelection_IsInformationAndTheProblemStays()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();

		// Act
		_ = lab.UseLeaseCoordinator<ThirdCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		List<FeatureFinding> findings = LeaseFindings(provider);
		Assert.Equal([FeatureSeverity.Problem, FeatureSeverity.Information], findings.Select(static finding => finding.Severity));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([ProblemMessage("SecondCoordinator")], failure.Failures);
	}

	/// <summary>
	/// Verifies that the order does not hide the conflict: the keyed builder selects first and the default builder second, and the finding carries the default builder as its domain.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ByTheDefaultBuilderAfterAKeyedOne_StillReportsTheConflict()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller().UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Null(problem.Domain);
		Assert.Equal("SecondCoordinator", problem.Key);
	}

	/// <summary>
	/// Verifies that a host that only selects coordinators from one builder adds one validator of the features to the collection.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromOneBuilderOnly_AddsOneFeatureValidator()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseLeaseCoordinator(new FirstCoordinator()).UseLeaseCoordinator<SecondCoordinator>();

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && candidate.ImplementationType == typeof(FeatureValidator));
	}

	/// <summary>
	/// Verifies that the problems of other kinds are reported with the conflict: a lease conflict and an update of something that was never added are two failures of one validation, in the order they happened.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ConflictWithAProblemOfAnotherKind_ReportsBoth()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();

		// Act
		_ = FeatureOperations.Update(shared, CONTOSO, FeatureSeams.DRIVER, "acme-os", FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal(2, failure.Failures.Count());
		Assert.Contains(ProblemMessage("SecondCoordinator"), failure.Failures);
		Assert.Contains(failure.Failures, static message => message.StartsWith("NetTiller feature problem on the seam 'driver' (key 'acme-os')", StringComparison.Ordinal));
	}

	#endregion
}
