// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck{T}"/> and <see cref="FeatureHealthChecks.CreateRegistrations"/>, with a real <c>HealthCheckService</c> built from a
/// <see cref="ServiceCollection"/> only: a check that a package contributes appears in the report, nothing added means no feature check, a name is added once, and the call is recorded in the feature log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureHealthCheckRegistrationTests : IDisposable
{
	private const string OTHER_OWNER = "Contoso.NetTiller.Health";

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private ServiceProvider Build(IServiceCollection services, IServiceCollection? registrationsOf = null)
	{
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddLogging();
		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in FeatureHealthChecks.CreateRegistrations(registrationsOf ?? services))
		{
			_ = checks.Add(registration);
		}

		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Task<HealthReport> ReportOf(ServiceProvider provider) => provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);

	private static FeatureRecord[] HealthRecords(IServiceCollection services) =>
		[.. AcmeFeatureVerbs.CatalogOf(services).History.Where(static record => record.Seam == FeatureSeams.HEALTH_CHECK)];

	#region A check that a package contributes

	/// <summary>
	/// Verifies the point of the verb: a check that a test package adds appears in the report, with the dependencies the container gave it, under the name prefix of the feature checks.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_FromAPackage_AppearsInTheReport()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeLeases().ConfigureObservability(static scope => scope.AddAcmeHealth());
		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		HealthReportEntry entry = Assert.Single(report.Entries).Value;
		Assert.Equal("nettiller-feature-acme", Assert.Single(report.Entries).Key);
		Assert.Equal(HealthStatus.Healthy, entry.Status);
		Assert.Equal(AcmeHealthVerbs.DESCRIPTION, entry.Description);
		Assert.Equal(2, entry.Data[AcmeHealthCheck.SEEN]);
	}

	/// <summary>
	/// Verifies that the check of the catalog is added through the same verb, and that its report lists the catalog, including the health check that was added.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_WithTheCatalogCheck_ListsTheCatalogInTheReport()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeLeases().ConfigureObservability(static scope => scope.AddFeatureHealthCheck<FeatureHealthCheck>(AcmeHealthVerbs.OWNER, "catalog"));
		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		HealthReportEntry entry = report.Entries["nettiller-feature-catalog"];
		Assert.Equal(HealthStatus.Healthy, entry.Status);
		IReadOnlyDictionary<string, string[]> features = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string[]>>(entry.Data["features"]);
		Assert.Equal(["acme-leases"], features["lease-coordinator"]);
		Assert.Equal(["catalog"], features["health-check"]);
	}

	/// <summary>
	/// Verifies that the registrations come in the order the checks were added, each named with the prefix, so the report is predictable.
	/// </summary>
	[Fact]
	public void CreateRegistrations_ReturnsTheChecksInTheOrderTheyWereAdded()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddFeatureHealthCheck<FeatureHealthCheck>(AcmeHealthVerbs.OWNER, "catalog")
			.AddAcmeHealth());

		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = FeatureHealthChecks.CreateRegistrations(services);

		// Assert
		Assert.Equal(["nettiller-feature-catalog", "nettiller-feature-acme"], [.. registrations.Select(static registration => registration.Name)]);
		Assert.All(registrations, static registration => Assert.StartsWith(FeatureHealthChecks.NAME_PREFIX, registration.Name, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that two names are two checks, each with its own entry in the report.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_WithTwoNames_ReportsBoth()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddAcmeHealth()
			.AddFeatureHealthCheck<FeatureHealthCheck>(AcmeHealthVerbs.OWNER, "catalog"));
		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		Assert.Equal(["nettiller-feature-acme", "nettiller-feature-catalog"], [.. report.Entries.Keys.Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that the name of a feature check cannot collide with the name of one of the NetTiller checks: both are in the report, which would fail to build on a duplicate name.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_WithTheNameOfANetTillerCheck_DoesNotCollideWithIt()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()).ConfigureObservability(static scope => scope.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "engine"));
		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations())
		{
			_ = checks.Add(registration);
		}

		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		Assert.Contains("nettiller-engine", report.Entries.Keys);
		Assert.Contains("nettiller-feature-engine", report.Entries.Keys);
	}

	#endregion

	#region Nothing added

	/// <summary>
	/// Verifies that nothing added means no feature check: features are recorded and the NetTiller checks are added, but no registration exists for a feature check and the report holds the existing checks only.
	/// </summary>
	[Fact]
	public async Task CreateRegistrations_WhenNoFeatureCheckWasAdded_ReturnsNone_AndTheReportHoldsTheNetTillerChecksOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()).UseAcmeLeases();
		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations())
		{
			_ = checks.Add(registration);
		}

		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		Assert.Empty(FeatureHealthChecks.CreateRegistrations(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(FeatureHealthCheck));
		Assert.DoesNotContain(report.Entries.Keys, static name => name.StartsWith("nettiller-feature-", StringComparison.Ordinal));
		Assert.Equal(5, report.Entries.Count);
	}

	/// <summary>
	/// Verifies that a collection nothing was written to has no registrations.
	/// </summary>
	[Fact]
	public void CreateRegistrations_ForAnEmptyCollection_ReturnsNone()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = FeatureHealthChecks.CreateRegistrations(new ServiceCollection());

		// Assert
		Assert.Empty(registrations);
	}

	/// <summary>
	/// Verifies that a registration that is added to a container which lacks the check reports that one entry as failed with a fixed description, and does not throw.
	/// </summary>
	[Fact]
	public async Task CreateRegistrations_ForAContainerThatLacksTheCheck_ReportsOnlyThatCheckAsMissing()
	{
		// Arrange
		ServiceCollection withCheck = new();
		_ = withCheck.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());
		using ServiceProvider provider = Build(new ServiceCollection(), withCheck);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		HealthReportEntry entry = report.Entries["nettiller-feature-acme"];
		Assert.Equal(HealthStatus.Unhealthy, entry.Status);
		Assert.Equal(FeatureMissingHealthCheck.DESCRIPTION, entry.Description);
		Assert.Null(entry.Exception);
	}

	#endregion

	#region The registration

	/// <summary>
	/// Verifies that the failure status and the tags of the call reach the registration.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithAFailureStatusAndTags_PassesThemToTheRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme", HealthStatus.Degraded, [NetTillerHealthChecks.READY_TAG, "acme"]));

		// Act
		HealthCheckRegistration registration = Assert.Single(FeatureHealthChecks.CreateRegistrations(services));

		// Assert
		Assert.Equal("nettiller-feature-acme", registration.Name);
		Assert.Equal(HealthStatus.Degraded, registration.FailureStatus);
		Assert.Equal(["acme", "nettiller-ready"], [.. registration.Tags.Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that a failure status that is not given is unhealthy and that no tags are given by default.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithoutAFailureStatusOrTags_UsesTheDefaults()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Act
		HealthCheckRegistration registration = Assert.Single(FeatureHealthChecks.CreateRegistrations(services));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, registration.FailureStatus);
		Assert.Empty(registration.Tags);
	}

	#endregion

	#region Idempotence and clashes

	/// <summary>
	/// Verifies that adding the same check twice for one owner and name registers the check once and writes one record, so the verb is idempotent by owner and name.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_CalledTwiceForOneOwnerAndName_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth().AddAcmeHealth());
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());
		using ServiceProvider provider = Build(services);
		HealthReport report = await ReportOf(provider);

		// Assert
		Assert.Single(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(AcmeHealthCheck));
		Assert.Single(FeatureHealthChecks.CreateRegistrations(services));
		Assert.Single(HealthRecords(services));
		Assert.Empty(AcmeFeatureVerbs.CatalogOf(services).Findings);
		Assert.Single(report.Entries);
	}

	/// <summary>
	/// Verifies the rule for another type under the same owner and name: the first check stays, and nothing else is written, because the item is the owner and the name.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_WithAnotherTypeForTheSameOwnerAndName_KeepsTheFirstCheck()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme")
			.AddFeatureHealthCheck<OtherAcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme"));
		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);

		// Assert
		Assert.Equal(AcmeHealthVerbs.DESCRIPTION, report.Entries["nettiller-feature-acme"].Description);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(OtherAcmeHealthCheck));
		Assert.Single(HealthRecords(services));
		Assert.Empty(AcmeFeatureVerbs.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that another owner on a name that is taken is a problem in the catalog, that the first check stays registered, and that the second claim is not recorded as a feature, so the catalog still names the owner of the check that runs.
	/// </summary>
	[Fact]
	public async Task AddFeatureHealthCheck_WithAnotherOwnerOnTheSameName_RecordsAProblemAndKeepsTheFirstCheck()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme")
			.AddFeatureHealthCheck<OtherAcmeHealthCheck>(OTHER_OWNER, "acme"));
		using ServiceProvider provider = Build(services);

		// Act
		HealthReport report = await ReportOf(provider);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(AcmeHealthVerbs.DESCRIPTION, report.Entries["nettiller-feature-acme"].Description);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeams.HEALTH_CHECK, "acme", FeatureSeverity.Problem, OTHER_OWNER), (finding.Seam, finding.Key, finding.Severity, finding.Owner));
		Assert.Equal(FeatureHealthCheckBuilderExtensions.NAME_TAKEN, finding.Text);
		FeatureRecord record = Assert.Single(catalog.Effective, static item => item.Seam == FeatureSeams.HEALTH_CHECK);
		Assert.Equal(AcmeHealthVerbs.OWNER, record.Owner);
		Assert.Single(HealthRecords(services));
	}

	/// <summary>
	/// Verifies that names are compared ignoring case for the same owner: the second call, in another case, changes nothing, so the check is registered and recorded once under the name of the first call.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithTheSameOwnerAndANameInAnotherCase_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "Acme")
			.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme"));

		// Assert
		HealthCheckRegistration registration = Assert.Single(FeatureHealthChecks.CreateRegistrations(services));
		Assert.Equal("nettiller-feature-Acme", registration.Name);
		Assert.Single(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(AcmeHealthCheck));
		Assert.Equal("Acme", Assert.Single(HealthRecords(services)).Key);
		Assert.Empty(AcmeFeatureVerbs.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that names are compared ignoring case between owners too: another owner on the name in another case is a clash, so the first check stays and the second is not registered or recorded as a feature.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithAnotherOwnerAndANameInAnotherCase_RecordsAProblemAndKeepsTheFirstCheck()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope
			.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme")
			.AddFeatureHealthCheck<OtherAcmeHealthCheck>(OTHER_OWNER, "ACME"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeverity.Problem, "ACME", OTHER_OWNER), (finding.Severity, finding.Key, finding.Owner));
		Assert.Equal("nettiller-feature-acme", Assert.Single(FeatureHealthChecks.CreateRegistrations(services)).Name);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(OtherAcmeHealthCheck));
		Assert.Equal(AcmeHealthVerbs.OWNER, Assert.Single(catalog.Effective, static item => item.Seam == FeatureSeams.HEALTH_CHECK).Owner);
	}

	#endregion

	#region The record

	/// <summary>
	/// Verifies that the verb records itself with the health-check seam, the name as the key, the container scope, the action Added and the owner it was given.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_RecordsTheHealthCheckSeamAtContainerScope()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		FeatureRecord record = Assert.Single(HealthRecords(services));
		Assert.Equal(new FeatureRecord(FeatureSeams.HEALTH_CHECK, AcmeHealthVerbs.CHECK_NAME, FeatureAction.Added, FeatureScope.Container, null, AcmeHealthVerbs.OWNER), record);
	}

	/// <summary>
	/// Verifies that a keyed builder records its credential domain, that the check is still registered once for the container, and that the call is reported as information, because a check of the container applies to every domain.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_FromAKeyedBuilder_RecordsTheDomainAndInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		Assert.Equal("lab", Assert.Single(HealthRecords(services)).Domain);
		Assert.Single(FeatureHealthChecks.CreateRegistrations(services));
		FeatureFinding finding = Assert.Single(AcmeFeatureVerbs.CatalogOf(services).Findings);
		Assert.Equal((FeatureSeams.HEALTH_CHECK, AcmeHealthVerbs.CHECK_NAME, "lab", FeatureSeverity.Information, AcmeHealthVerbs.OWNER), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
		Assert.Equal(FeatureHealthCheckBuilderExtensions.APPLIES_TO_EVERY_DOMAIN, finding.Text);
	}

	/// <summary>
	/// Verifies that the builder of the default domain records no finding: the check belongs to the container and the default domain is not one of several.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_FromTheDefaultBuilder_RecordsNoFinding()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		Assert.Empty(AcmeFeatureVerbs.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that every call from a keyed builder is reported, as the reference verbs report it, while the check is still registered and recorded once.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_CalledTwiceFromAKeyedBuilder_ReportsInformationOnEachCallAndRegistersOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddAcmeHealth().AddAcmeHealth());

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Information], catalog.Findings.Select(static finding => finding.Severity));
		Assert.Single(HealthRecords(services));
		Assert.Single(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(AcmeHealthCheck));
	}

	/// <summary>
	/// Verifies that another owner on a name that is taken, from a keyed builder, is a problem as well as information: the call applies to every domain, and it cannot take the name.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithAnotherOwnerFromAKeyedBuilder_RecordsInformationAndTheProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme"));

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddFeatureHealthCheck<OtherAcmeHealthCheck>(OTHER_OWNER, "acme"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Problem], catalog.Findings.Select(static finding => finding.Severity));
		Assert.All(catalog.Findings, static finding => Assert.Equal(("lab", OTHER_OWNER), (finding.Domain, finding.Owner)));
		Assert.Single(HealthRecords(services));
	}

	/// <summary>
	/// Verifies the verb against the scenarios of the feature-verb contract that fit it: adding the same check twice changes nothing, and adding it from a keyed builder is reported as information. The verb has no
	/// <c>Use</c>, <c>Remove</c> or <c>Update</c> form, so the other scenarios do not apply to it.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[InlineData("Add_TheSameItemTwice_ChangesNothingTheSecondTime")]
	[InlineData("ContainerVerb_FromAKeyedBuilder_RecordsInformation")]
	public async Task AddFeatureHealthCheck_OnTheFeatureVerbContract_Passes(string scenario)
	{
		// Arrange
		HealthVerbHarness harness = new();

		// Act and Assert
		await FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the verb returns the scope it was called on, so calls chain.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? opened = null;
		IObservabilityBuilder? returned = null;

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(scope =>
		{
			opened = scope;
			returned = scope.AddAcmeHealth();
		});

		// Assert
		Assert.NotNull(opened);
		Assert.Same(opened, returned);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a missing builder is refused.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithANullBuilder_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck<AcmeHealthCheck>(null!, AcmeHealthVerbs.OWNER, "acme"));
	}

	/// <summary>
	/// Verifies that an owner or a name that is not a valid name is refused before anything is written, so a refused call leaves the collection as it was.
	/// </summary>
	/// <param name="owner">The owner.</param>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("", "acme")]
	[InlineData("Contoso NetTiller", "acme")]
	[InlineData(AcmeHealthVerbs.OWNER, "")]
	[InlineData(AcmeHealthVerbs.OWNER, "not a name!")]
	[InlineData(AcmeHealthVerbs.OWNER, "also/bad")]
	public void AddFeatureHealthCheck_WithAnInvalidOwnerOrName_ThrowsAndWritesNothing(string owner, string name)
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);
		int before = services.Count;

		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(owner, name));
		Assert.Equal(before, services.Count);
	}

	/// <summary>
	/// Verifies that a tag that is null or blank is refused before anything is written, because the health check service would fail on it when it builds its registrations.
	/// </summary>
	/// <param name="tag">The tag.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void AddFeatureHealthCheck_WithABlankTag_ThrowsAndWritesNothing(string? tag)
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);
		int before = services.Count;

		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme", tags: [NetTillerHealthChecks.READY_TAG, tag!]));
		Assert.Equal(before, services.Count);
	}

	/// <summary>
	/// Verifies that a missing name or owner is refused.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithANullOwnerOrName_Throws()
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(null!, "acme"));
		_ = Assert.Throws<ArgumentNullException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, null!));
	}

	/// <summary>
	/// Verifies that a missing service collection is refused.
	/// </summary>
	[Fact]
	public void CreateRegistrations_WithANullCollection_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureHealthChecks.CreateRegistrations(null!));
	}

	#endregion

	/// <summary>
	/// The harness of the verb that adds a health check: one container seam with an <c>Add</c> verb and no other.
	/// </summary>
	private sealed class HealthVerbHarness : IFeatureVerbContractHarness
	{
		/// <inheritdoc/>
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.HEALTH_CHECK,
				Scope = FeatureScope.Container,
				Keys = ["acme", "acme-other"],
				Add = static (builder, key) => builder.ConfigureObservability(scope => scope.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, key)),
			},
		];

		/// <inheritdoc/>
		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddPlainBuilder(serviceKey: domain);

		/// <inheritdoc/>
		public FeatureCatalog ReadCatalog(IServiceCollection services) => AcmeFeatureVerbs.CatalogOf(services);
	}
}
