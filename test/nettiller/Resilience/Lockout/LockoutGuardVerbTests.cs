// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Tests of the verbs that add the lockout guard to the connection guards of a container, remove it and change its options: what each records in the feature log and under which owner, what it registers and what it leaves alone, that a removal
/// undoes exactly what the verbs registered, and what an invalid option does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LockoutGuardVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Resilience";

	private const string KEY = "lockout-guard";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static LockoutGuardOptions OptionsOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<LockoutGuardOptions>>().Value;
	}

	private static ServiceCollection Fresh(out INetTillerBuilder nettiller)
	{
		ServiceCollection services = new();
		nettiller = services.AddNetTiller();
		return services;
	}

	private static void Governance(INetTillerBuilder nettiller, Action<IGovernanceBuilder> verbs) => _ = nettiller.ConfigureGovernance(verbs);

	// The findings of a container that only opened the governance scope: what every test below must find again, unchanged, besides what it asks for.
	private static FeatureFinding[] BaselineFindings()
	{
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		return [.. CatalogOf(services).Findings];
	}

	// The history of a container that only opened the governance scope: the selections of the defaults of the library.
	private static FeatureRecord[] BaselineHistory()
	{
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		return [.. CatalogOf(services).History];
	}

	private static int Count<T>(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(T));

	/// <summary>
	/// Verifies that the verbs refuse a missing scope and a missing change.
	/// </summary>
	[Fact]
	public void Verbs_WithoutTheirArguments_Throw()
	{
		// Arrange
		IGovernanceBuilder? builder = null;
		_ = Fresh(out INetTillerBuilder nettiller);
		IGovernanceBuilder? scope = null;
		Governance(nettiller, governance => scope = governance);

		// Act and Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.AddLockoutGuard()).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.RemoveLockoutGuard()).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.UpdateLockoutGuard(static _ => { })).ParamName);
		Assert.Equal("configure", Assert.Throws<ArgumentNullException>(() => scope!.UpdateLockoutGuard(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that the verbs are defined in the assembly of the package, whose name is the owner that they record.
	/// </summary>
	[Fact]
	public void LockoutGuardBuilderExtensions_IsDefinedInTheAssemblyOfThePackage()
	{
		// Act
		string? assembly = typeof(LockoutGuardBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(PACKAGE, assembly);
	}

	/// <summary>
	/// Verifies that adding the guard records one addition on the governance seam for the whole container under the owner of the package, that it is in force, and that the feature log holds nothing else: no finding and no problem.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_RecordsTheGuardOnTheGovernanceSeam_WithoutAFinding()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord added = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal(FeatureAction.Added, added.Action);
		Assert.Equal("governance", added.Seam);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Equal(PACKAGE, added.Owner);
		Assert.True(catalog.Has("governance", KEY));
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies what the verb registers: one guard that the client asks as the connection guard of the container, the control surface that is the same instance, and the validator of the options, each once.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_RegistersOneGuard_AsTheConnectionGuardAndTheControlSurface()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Act
		IConnectionGuard[] guards = [.. provider.GetServices<IConnectionGuard>()];
		ILockoutGuard control = provider.GetRequiredService<ILockoutGuard>();

		// Assert
		IConnectionGuard guard = Assert.Single(guards);
		_ = Assert.IsType<DeviceLockoutGuard>(guard);
		Assert.Same(guard, control);
		Assert.Equal(1, Count<IConnectionGuard>(services));
		Assert.Equal(1, Count<ILockoutGuard>(services));
		Assert.Equal(1, Count<IValidateOptions<LockoutGuardOptions>>(services));
	}

	/// <summary>
	/// Verifies that adding the guard a second time changes nothing: the same registrations, one record, no finding and no problem.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_Twice_ChangesNothingTheSecondTime()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		ServiceDescriptor[] once = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(once.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		_ = Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the guard the call is a problem of the feature log that names this package, and that it registers nothing.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_WhenAnotherPackageHoldsTheKey_IsAProblem_AndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => _ = FeatureOperations.Add(governance, "Other.Package", FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(problem, Assert.Single(catalog.Findings, static finding => finding.Key == KEY));
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal("Other.Package", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
	}

	/// <summary>
	/// Verifies that adding the guard from a keyed builder is information that it applies to every credential domain, not a problem, and that the guard is registered for the container.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_FromAKeyedBuilder_SaysItAppliesToEveryDomain_AndRegistersTheGuard()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder _);
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddLockoutGuard());

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding information = Assert.Single(catalog.Findings.Except(baseline));
		Assert.Equal(KEY, information.Key);
		Assert.Equal(FeatureSeverity.Information, information.Severity);
		Assert.Equal(PACKAGE, information.Owner);
		Assert.Contains("applies to every credential domain", information.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(1, Count<IConnectionGuard>(services));
	}

	/// <summary>
	/// Verifies that a guard that was removed can be added again, once: the second addition registers one set of services, not two, and the history holds both.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_AfterARemoval_RegistersOneSetOfServices()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		int once = services.Count;
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(once, services.Count);
		Assert.Equal(1, Count<IConnectionGuard>(services));
		Assert.Equal(1, Count<ILockoutGuard>(services));
		Assert.Equal(1, Count<IValidateOptions<LockoutGuardOptions>>(services));
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed, FeatureAction.Added], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies what an update does to a guard that another package recorded: the update is recorded with this package as the actor, it is neither a problem nor information, the options are changed as for any guard, and no guard is registered.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_OfAGuardThatAnotherPackageRecorded_RecordsTheUpdate_AndRegistersNoGuard()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => _ = FeatureOperations.Add(governance, "Other.Package", FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		Governance(nettiller, static governance => governance.UpdateLockoutGuard(static options => options.MaxRefusals = 7));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([(FeatureAction.Added, "Other.Package"), (FeatureAction.Updated, PACKAGE)], catalog.History.Where(static record => record.Key == KEY).Select(static record => (record.Action, record.Owner)));
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(0, Count<IConnectionGuard>(services));
		Assert.Equal(0, Count<ILockoutGuard>(services));
		Assert.Equal(7, OptionsOf(services).MaxRefusals);
	}

	/// <summary>
	/// Verifies that a validator that the host registered itself is not doubled by the verb and is not taken out by the removal: the verb registers its validator only when no validator of the same type is there, and the removal takes out only what the
	/// verb registered.
	/// </summary>
	[Fact]
	public void AddLockoutGuard_WhenTheHostRegisteredTheValidator_KeepsOneValidator_AndTheRemovalLeavesIt()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.AddSingleton<IValidateOptions<LockoutGuardOptions>, LockoutGuardOptionsValidator>();

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		int whileAdded = Count<IValidateOptions<LockoutGuardOptions>>(services);
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());

		// Assert
		Assert.Equal(1, whileAdded);
		Assert.Equal(1, Count<IValidateOptions<LockoutGuardOptions>>(services));
	}

	/// <summary>
	/// Verifies that the guard the container builds takes its limits from the options and its time from the <see cref="TimeProvider"/> of the container: two refusals lock it after an update to a limit of two, and a cooldown of one minute ends when the
	/// clock of the container passes one minute.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Guard_TakesItsLimitsFromTheOptions_AndItsTimeFromTheContainer()
	{
		// Arrange
		ManualTimeProvider clock = new();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.AddSingleton<TimeProvider>(clock);
		Governance(nettiller, static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options =>
		{
			options.MaxRefusals = 2;
			options.Cooldown = TimeSpan.FromMinutes(1);
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		IConnectionGuard guard = provider.GetRequiredService<IConnectionGuard>();

		// Act
		await guard.ObserveAsync(Attempt(), Refused());
		bool belowTheLimit = (await guard.EvaluateAsync(Attempt(), Ct)).Allowed;
		await guard.ObserveAsync(Attempt(), Refused());
		bool atTheLimit = (await guard.EvaluateAsync(Attempt(), Ct)).Allowed;
		clock.Advance(TimeSpan.FromMinutes(1));
		bool afterTheCooldown = (await guard.EvaluateAsync(Attempt(), Ct)).Allowed;

		// Assert
		Assert.True(belowTheLimit);
		Assert.False(atTheLimit);
		Assert.True(afterTheCooldown);
	}

	/// <summary>
	/// Verifies that registering the guard twice on one service collection registers it once: the second call finds the record of the first and changes nothing.
	/// </summary>
	[Fact]
	public void RegisterGuard_Twice_RegistersTheGuardOnce()
	{
		// Arrange
		ServiceCollection services = new();
		LockoutGuardBuilderExtensions.RegisterGuard(services);
		ServiceDescriptor[] once = [.. services];

		// Act
		LockoutGuardBuilderExtensions.RegisterGuard(services);

		// Assert
		Assert.True(once.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(1, Count<IConnectionGuard>(services));
	}

	/// <summary>
	/// Verifies that a container that holds no <see cref="TimeProvider"/> still gives the guard a clock, the system clock: three refusals lock the guard, and the cooldown of fifteen minutes has not passed a moment later.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Guard_WithoutATimeProviderInTheContainer_UsesTheSystemClock()
	{
		// Arrange
		ServiceCollection services = new();
		LockoutGuardBuilderExtensions.RegisterGuard(services);
		using ServiceProvider provider = services.BuildServiceProvider();
		IConnectionGuard guard = provider.GetRequiredService<IConnectionGuard>();

		// Act
		for (int refusal = 0; refusal < 3; refusal++)
		{
			await guard.ObserveAsync(Attempt(), Refused());
		}

		// Assert
		Assert.False((await guard.EvaluateAsync(Attempt(), Ct)).Allowed);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it: it is registered by type.")]
	private sealed class OtherGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it: it is registered by type.")]
	private sealed class SecondOtherGuard : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}
}
