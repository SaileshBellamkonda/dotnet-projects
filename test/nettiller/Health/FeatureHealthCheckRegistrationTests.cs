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
public sealed partial class FeatureHealthCheckRegistrationTests : IDisposable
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
