// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what the feature log does with the lease coordinators that the verbs select: the container has one coordinator, so a selection from a builder other than the one that made the earlier selection is a reported
/// problem, whereas a selection from the same builder, whoever the owner is, is information.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseCoordinatorConflictTests
{
	private const string CONTOSO = "Contoso.NetTiller.Leases";

	// The key of the in-process coordinator, which every AddNetTiller lists as the default choice of the library before any selection of the host.
	private const string DEFAULT_KEY = "InProcessDeviceLeaseCoordinator";

	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private const string REPLACED_TEXT = "The selection replaced an earlier selection of the same builder.";

	private const string REPLACED_OTHER_OWNER_TEXT = "The selection replaced an earlier selection of the same builder that another package made.";

	private static string ProblemMessage(string key) => $"NetTiller feature problem on the seam 'lease-coordinator' (key '{key}'): {TWO_BUILDERS_TEXT}";

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	// The default groups of NetTiller.Core are in the catalog of every AddNetTiller (the in-process coordinator, the detector and the file sink among them), so what these tests judge is the part of the history and of the view that is on the lease seam.
	private static List<FeatureRecord> LeaseRecords(IEnumerable<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.LEASE_COORDINATOR)];

	private static List<FeatureFinding> LeaseFindings(ServiceProvider provider) => [.. CatalogOf(provider).Findings.Where(static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR)];

	// A verb of another package: it registers the coordinator as UseLeaseCoordinator does and records it under its own owner.
	private static INetTillerBuilder UseLeasesOf(INetTillerBuilder builder, string owner, IDeviceLeaseCoordinator coordinator)
	{
		builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		builder.Services.AddSingleton(coordinator);
		FeatureOperations.Select(builder, owner, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(coordinator.GetType()), FeatureScope.Container);
		return builder;
	}

	#region The problem: two builders

	/// <summary>
	/// Verifies that a selection from a second builder, of a coordinator of another type, is a problem with fixed text that names the seam and the key of the later selection, and that the finding carries the builder that made it.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithDifferentTypes_ReportsAProblemWithFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "SecondCoordinator", "lab", FeatureSeverity.Problem, TWO_BUILDERS_TEXT, FeatureOwners.CORE), problem);
		Assert.Equal([ProblemMessage("SecondCoordinator")], failure.Failures);
		Assert.Equal(
			"NetTiller feature problem on the seam 'lease-coordinator' (key 'SecondCoordinator'): The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.",
			Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies what the host gets from a conflict: the first use of a client fails with an <see cref="OptionsValidationException"/> that carries the fixed text, while the container still resolves the coordinator that
	/// was selected last.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithDifferentTypes_FailsTheFirstUseOfTheClient_AndKeepsTheLastRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Contains(ProblemMessage("SecondCoordinator"), failure.Failures);
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<SecondCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that two different instances of one type, selected from two builders, are a problem, because the rule is about the builders and not about what they select.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithTwoInstances_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(new FirstCoordinator());
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator(new FirstCoordinator());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("FirstCoordinator", problem.Key);
		Assert.Equal("lab", problem.Domain);
	}

	/// <summary>
	/// Verifies that an instance and the type of that instance, selected from two builders, are a problem.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithAnInstanceAndItsType_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(new FirstCoordinator());
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<FirstCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(TWO_BUILDERS_TEXT, problem.Text);
	}

	/// <summary>
	/// Verifies that the problem belongs to the container, not to a credential domain: the options of the default domain and of the keyed domain both fail with it.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ConflictInAKeyedDomain_FailsTheOptionsOfEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException unnamed = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		OptionsValidationException named = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));

		// Assert
		Assert.Contains(ProblemMessage("SecondCoordinator"), unnamed.Failures);
		Assert.Contains(ProblemMessage("SecondCoordinator"), named.Failures);
	}

	/// <summary>
	/// Verifies that the same instance selected from two builders is a problem too: the builder decides, not the coordinator, so a package that wants the coordinator in every domain selects it from one builder.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithTheSameInstance_ReportsAProblemToo()
	{
		// Arrange
		FirstCoordinator shared = new();
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(shared);
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator(shared);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Same(shared, provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the same type selected from two builders is a problem too.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersWithTheSameType_ReportsAProblemToo()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<FirstCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		_ = Assert.IsType<FirstCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the finding is made by the owner of the later selection: a verb of another package that selects from the keyed builder is the one named.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersAndTwoOwners_NamesTheOwnerOfTheLaterSelection()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = UseLeasesOf(services.AddNetTiller(serviceKey: "lab"), CONTOSO, new SecondCoordinator());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(CONTOSO, problem.Owner);
	}

	#endregion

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

	#region Which owner is selecting

	/// <summary>
	/// Verifies that the owner is the package that defines the verb, not the caller: a verb of another package that calls the verb of NetTiller.Core and then records itself leaves two records, each under the owner of its verb, and
	/// the one in force is the later.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ByAVerbThatWrapsIt_IsRecordedUnderTheOwnerOfEachVerb()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();

		// Act
		FeatureOperations.Select(builder, CONTOSO, FeatureSeams.LEASE_COORDINATOR, "contoso-leases", FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = CatalogOf(provider);
		Assert.Equal([DEFAULT_KEY, "FirstCoordinator", "contoso-leases"], LeaseRecords(catalog.History).Select(static record => record.Key));
		Assert.Equal([FeatureOwners.CORE, FeatureOwners.CORE, CONTOSO], LeaseRecords(catalog.History).Select(static record => record.Owner));
		FeatureRecord inForce = Assert.Single(LeaseRecords(catalog.Effective));
		Assert.Equal(CONTOSO, inForce.Owner);
		Assert.Equal("contoso-leases", inForce.Key);
	}

	/// <summary>
	/// Verifies that the verb of NetTiller.Core is recorded under its own owner again once a verb of another package has returned: the history alternates and the last owner is NetTiller.Core.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterAnotherPackagesVerbReturned_IsRecordedUnderItsOwnOwnerAgain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = UseLeasesOf(services.AddNetTillerWithDefaultDrivers(), CONTOSO, new FirstCoordinator());

		// Act
		_ = builder.UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = CatalogOf(provider);
		Assert.Equal([FeatureOwners.CORE, CONTOSO, FeatureOwners.CORE], LeaseRecords(catalog.History).Select(static record => record.Owner));
		Assert.Equal(FeatureOwners.CORE, Assert.Single(LeaseRecords(catalog.Effective)).Owner);
		Assert.Equal(FeatureAction.Replaced, LeaseRecords(catalog.History)[2].Action);
	}

	/// <summary>
	/// Verifies that a callback that threw after a selection keeps the record of the selection, because callbacks are not rolled back, and that the next selection is judged against it.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_InACallbackThatThrew_KeepsItsRecord_AndTheNextSelectionReplacesIt()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = Assert.Throws<InvalidOperationException>(() => builder.ConfigureGovernance(scope =>
		{
			_ = builder.UseLeaseCoordinator<FirstCoordinator>();
			throw new InvalidOperationException("The callback cannot be completed.");
		}));
		_ = builder.UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = CatalogOf(provider);
		Assert.Equal([DEFAULT_KEY, "FirstCoordinator", "SecondCoordinator"], LeaseRecords(catalog.History).Select(static record => record.Key));
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that the same conflict, made again, is listed for each selection but reported once by the validation: the messages are fixed text and the same text is not repeated.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ConflictRepeated_IsListedEachTimeAndReportedOnceByTheValidation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();

		// Act
		_ = shared.UseLeaseCoordinator<FirstCoordinator>();
		_ = lab.UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(3, LeaseFindings(provider).Count(static finding => finding.Severity == FeatureSeverity.Problem));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([ProblemMessage("SecondCoordinator"), ProblemMessage("FirstCoordinator")], failure.Failures);
	}

	/// <summary>
	/// Verifies that three builders with three coordinators are two problems, each change of builder once, in the order the selections were made.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ThreeBuildersWithThreeCoordinators_ReportEachChangeOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		_ = services.AddNetTiller(serviceKey: "prod").UseLeaseCoordinator<ThirdCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		List<FeatureFinding> findings = LeaseFindings(provider);
		Assert.Equal(["lab", "prod"], findings.Select(static finding => finding.Domain));
		Assert.Equal(["SecondCoordinator", "ThirdCoordinator"], findings.Select(static finding => finding.Key));
		Assert.All(findings, static finding => Assert.Equal(FeatureSeverity.Problem, finding.Severity));
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class FirstCoordinator : TrivialCoordinator;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class SecondCoordinator : TrivialCoordinator;

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class ThirdCoordinator : TrivialCoordinator;

	/// <summary>A coordinator that grants every request at once.</summary>
	private abstract class TrivialCoordinator : IDeviceLeaseCoordinator
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new DeviceLease(request.Key, 1, 1, static () => ValueTask.CompletedTask));
	}
}
