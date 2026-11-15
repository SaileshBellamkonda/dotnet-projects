// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the verbs that remove the circuit breaker and change its options: that a removal undoes exactly what the breaker added and what an update configured, and nothing else; that an update is applied after the configuration and is recorded and reaches the guard;
/// what each does when the breaker is absent; and the owner and the scope that each records. Every test reads the unfiltered findings and open problems of the container, so a finding that leaks under another key shows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerRemoveUpdateTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private const string KEY = "circuit-breaker";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static CircuitBreakerOptions OptionsOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<CircuitBreakerOptions>>().Value;
	}

	// No configuration is registered: the breaker binds no section, so the container needs none.
	private static ServiceCollection Fresh(out INetTillerBuilder nettiller)
	{
		ServiceCollection services = new();
		nettiller = services.AddNetTiller();
		return services;
	}

	private static void Governance(INetTillerBuilder nettiller, Action<IGovernanceBuilder> verbs) => _ = nettiller.ConfigureGovernance(verbs);

	private static FeatureAction[] HistoryOf(FeatureCatalog catalog) => [.. catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action)];

	/// <summary>
	/// Verifies that the verbs refuse a missing scope and a missing change.
	/// </summary>
	[Fact]
	public void RemoveAndUpdate_WithoutTheirArguments_Throw()
	{
		// Arrange
		IGovernanceBuilder? builder = null;
		_ = Fresh(out INetTillerBuilder nettiller);
		IGovernanceBuilder? scope = null;
		Governance(nettiller, governance => scope = governance);

		// Act and Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.RemoveCircuitBreaker()).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.UpdateCircuitBreaker(static _ => { })).ParamName);
		Assert.Equal("configure", Assert.Throws<ArgumentNullException>(() => scope!.UpdateCircuitBreaker(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that removing the breaker right after adding it leaves the service collection exactly as it was before the breaker was added: the same descriptors, the same objects, in the same order.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_AfterAdd_LeavesTheServicesAsTheyWereBefore()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddCircuitBreaker());
		int whileAdded = services.Count;
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(whileAdded > before.Length);
		Assert.Equal(before.Length, services.Count);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that removing the breaker also drops what an update configured, and that the guards of other packages that sit before and after the breaker's own stay, in order.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_DropsWhatUpdateConfigured_AndLeavesTheGuardsOfOtherPackages()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddConnectionGuard<EarlierGuard>());
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 9).AddConnectionGuard<LaterGuard>());
		ServiceDescriptor later = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard) && descriptor.ImplementationType == typeof(LaterGuard));
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.True(before.Append(later).SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(["EarlierGuard", "LaterGuard"], provider.GetServices<IConnectionGuard>().Select(static guard => guard.GetType().Name));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies what the removal leaves to everyone: on a collection where nothing registered the options before, the removal takes out the services of the breaker and of its options and leaves the registrations that every package of the container shares (the open
	/// generic services of the options and the startup validator), which another package may rely on.
	/// </summary>
	[Fact]
	public void UnregisterBreaker_OnABareCollection_LeavesTheRegistrationsThatEveryPackageShares()
	{
		// Arrange
		ServiceCollection services = new();
		CircuitBreakerBuilderExtensions.RegisterBreaker(services);
		int withTheBreaker = services.Count;

		// Act
		CircuitBreakerBuilderExtensions.UnregisterBreaker(services);
		Type[] left = [.. services.Select(static descriptor => descriptor.ServiceType)];

		// Assert
		Assert.True(withTheBreaker > left.Length);
		Assert.Contains(typeof(IOptions<>), left);
		Assert.Contains(typeof(IOptionsMonitor<>), left);
		Assert.Contains(typeof(IStartupValidator), left);
		Assert.DoesNotContain(typeof(IConnectionGuard), left);
		Assert.DoesNotContain(typeof(CircuitBreakerRegistrations), left);
		Assert.DoesNotContain(typeof(IValidateOptions<CircuitBreakerOptions>), left);
		Assert.DoesNotContain(typeof(IConfigureOptions<CircuitBreakerOptions>), left);
	}

	/// <summary>
	/// Verifies that the removal is recorded on the governance seam for the whole container under the owner of the package, that nothing else is recorded, and that the breaker is no longer in force: the container resolves no guard.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_RecordsTheRemovalWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCircuitBreaker().RemoveCircuitBreaker());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord removed = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("governance", removed.Seam);
		Assert.Equal(FeatureScope.Container, removed.Scope);
		Assert.Equal(PACKAGE, removed.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Empty(provider.GetServices<IConnectionGuard>());
	}

	/// <summary>
	/// Verifies that removing a breaker that was never added is information that says there was nothing to remove, not a problem, that it adds no record and registers nothing, and that no other finding is made.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_OfAnAbsentBreaker_RecordsInformationAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(catalog.History, static record => record.Key == KEY);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that a breaker that was removed can be added again, once: the second addition registers one set of services, not two. While it is removed the change that an update made is not in force (the options are the defaults), and the second addition does not
	/// bring it back.
	/// </summary>
	[Fact]
	public void AddCircuitBreaker_AfterARemoval_RegistersOneSetOfServicesWithTheDefaultOptions()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options =>
		{
			options.FailureThreshold = 9;
			options.Cooldown = TimeSpan.FromMinutes(5);
			options.MaxTrackedDevices = 3;
		}).RemoveCircuitBreaker());
		CircuitBreakerOptions afterTheRemoval = OptionsOf(services);

		// Act
		Governance(nettiller, static governance => governance.AddCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);
		CircuitBreakerOptions again = OptionsOf(services);

		// Assert
		Assert.Equal(5, afterTheRemoval.FailureThreshold);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<CircuitBreakerOptions>)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IConnectionGuard)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(CircuitBreakerRegistrations)));
		Assert.Equal(5, again.FailureThreshold);
		Assert.Equal(TimeSpan.FromSeconds(30), again.Cooldown);
		Assert.Equal(16384, again.MaxTrackedDevices);
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated, FeatureAction.Removed, FeatureAction.Added], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that removing the breaker from the builder of a credential domain is information that it applies to every domain, never a problem, and that it takes out the breaker all the same.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_FromAKeyedBuilder_SaysItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCircuitBreaker());
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: "lab");

		// Act
		Governance(lab, static governance => governance.RemoveCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Contains(FeatureAction.Removed, HistoryOf(catalog));
		Assert.Empty(provider.GetServices<IConnectionGuard>());
	}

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
	/// Verifies that a removal while another package holds the key takes nothing out of the services, because the breaker of this package was never added: the services are as they were, the removal is recorded by this package as the actor (any package may remove an
	/// item), and there is no finding and no open problem of any key.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_WhenAnotherPackageHoldsTheKey_TakesNothingOutOfTheServices()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], HistoryOf(catalog));
		Assert.Equal(["Contoso.Other", PACKAGE], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Owner));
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

	/// <summary>
	/// Verifies that the removal takes the registrations out whatever the feature log holds: when another package recorded the removal of the breaker in the log without the verb, the call still takes out the guard, the validator and the record, and says by information
	/// that there was nothing to remove.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_WhenTheLogSaysItIsGone_StillTakesTheRegistrationsOut()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];
		Governance(nettiller, static governance => governance.AddCircuitBreaker());
		Governance(nettiller, static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Removed, FeatureScope.Container, "Contoso.Other"));

		// Act
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(KEY, finding.Key);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal leaves what the host configured itself with the options pattern: the descriptor of the host stays in the collection, the same object, and the options read what it sets, while what an update set is gone.
	/// </summary>
	[Fact]
	public void RemoveCircuitBreaker_LeavesWhatTheHostConfiguredItself()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.Configure<CircuitBreakerOptions>(static options => options.FailureThreshold = 7);
		ServiceDescriptor host = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<CircuitBreakerOptions>));
		Governance(nettiller, static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.Cooldown = TimeSpan.FromMinutes(5)));

		// Act
		Governance(nettiller, static governance => governance.RemoveCircuitBreaker());
		CircuitBreakerOptions options = OptionsOf(services);

		// Assert
		Assert.Same(host, Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<CircuitBreakerOptions>)));
		Assert.Equal(7, options.FailureThreshold);
		Assert.Equal(TimeSpan.FromSeconds(30), options.Cooldown);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class EarlierGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class LaterGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}
}
