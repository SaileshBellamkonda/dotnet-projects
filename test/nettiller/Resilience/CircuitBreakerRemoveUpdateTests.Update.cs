// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

public sealed partial class CircuitBreakerRemoveUpdateTests
{
	/// <summary>
	/// Verifies that an update is applied after what the host configured with the options pattern, replacing only what it sets: with a threshold of 7 configured, an update of the threshold and the cooldown gives 9 and ten seconds and leaves the bound on the devices at
	/// its default; the update is recorded under the owner of the package with no finding.
	/// </summary>
	[Fact]
	public void UpdateCircuitBreaker_AfterAdd_ChangesTheOptionsAfterTheHostsConfigurationAndIsRecorded()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.Configure<CircuitBreakerOptions>(static options => options.FailureThreshold = 7);
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options =>
		{
			options.FailureThreshold = 9;
			options.Cooldown = TimeSpan.FromSeconds(10);
		}));

		// Act
		CircuitBreakerOptions options = OptionsOf(services);
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord updated = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated);

		// Assert
		Assert.Equal(9, options.FailureThreshold);
		Assert.Equal(TimeSpan.FromSeconds(10), options.Cooldown);
		Assert.Equal(16384, options.MaxTrackedDevices);
		Assert.Equal("governance", updated.Seam);
		Assert.Equal(FeatureScope.Container, updated.Scope);
		Assert.Equal(PACKAGE, updated.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that two updates are applied in the order of the calls: the second sees what the first set.
	/// </summary>
	[Fact]
	public void UpdateCircuitBreaker_Twice_AppliesBothInTheOrderOfTheCalls()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 2).UpdateCircuitBreaker(static options => options.FailureThreshold *= 3));

		// Act
		CircuitBreakerOptions options = OptionsOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(6, options.FailureThreshold);
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated, FeatureAction.Updated], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that an update of a breaker that is not there is a problem, the only finding, and changes nothing: no service is registered, no change is made now and none is applied when the breaker is added later.
	/// </summary>
	[Fact]
	public void UpdateCircuitBreaker_OfAnAbsentBreaker_RecordsAProblemAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.UpdateCircuitBreaker(static options => options.FailureThreshold = 9));
		bool unchanged = before.SequenceEqual(services, ReferenceEqualityComparer.Instance);
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.Findings);
		FeatureFinding open = Assert.Single(catalog.OpenProblems);
		bool recorded = catalog.History.Any(static record => record.Key == KEY);
		Governance(nettiller, static governance => governance.AddCircuitBreaker());

		// Assert
		Assert.True(unchanged);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(problem, open);
		Assert.False(recorded);
		Assert.Equal(5, OptionsOf(services).FailureThreshold);
	}

	/// <summary>
	/// Verifies that an update from the builder of a credential domain is information that it applies to every domain, never a problem, and still changes the options.
	/// </summary>
	[Fact]
	public void UpdateCircuitBreaker_FromAKeyedBuilder_SaysItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCircuitBreaker());
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");

		// Act
		Governance(lab, static governance => governance.UpdateCircuitBreaker(static options => options.FailureThreshold = 9));
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(9, OptionsOf(services).FailureThreshold);
	}

	/// <summary>
	/// Verifies that the options an update sets reach the guard that the container makes: a threshold of two refuses after two failures, a cooldown of ten seconds lets the probe through after ten, and a bound of one device keeps one device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateCircuitBreaker_ReachesTheGuard()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.AddSingleton<TimeProvider>(time);
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options =>
		{
			options.FailureThreshold = 2;
			options.Cooldown = TimeSpan.FromSeconds(10);
			options.MaxTrackedDevices = 1;
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		CircuitBreakerGuard guard = Assert.IsType<CircuitBreakerGuard>(provider.GetServices<IConnectionGuard>().Single());

		// Act
		await CircuitBreakerFixtures.FailAsync(guard, "device-a:22", 2);
		ConnectionGuardDecision refused = await guard.EvaluateAsync(CircuitBreakerFixtures.Attempt("device-a:22"), Ct);
		time.Advance(TimeSpan.FromSeconds(10));
		ConnectionGuardDecision probe = await guard.EvaluateAsync(CircuitBreakerFixtures.Attempt("device-a:22"), Ct);
		await CircuitBreakerFixtures.FailAsync(guard, "device-b:22", 1);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.False(refused.Allowed);
		Assert.True(probe.Allowed);
		Assert.Equal(1, guard.TrackedDevices);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that an update while another package holds the key changes nothing: no registration is made, because there is no breaker of this package for the change to reach, and the options stay at their defaults, with no finding and no open problem.
	/// </summary>
	[Fact]
	public void UpdateCircuitBreaker_WhenAnotherPackageHoldsTheKey_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.UpdateCircuitBreaker(static options => options.FailureThreshold = 9));
		bool unchanged = before.SequenceEqual(services, ReferenceEqualityComparer.Instance);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(unchanged);
		Assert.Equal(5, OptionsOf(services).FailureThreshold);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}
}
