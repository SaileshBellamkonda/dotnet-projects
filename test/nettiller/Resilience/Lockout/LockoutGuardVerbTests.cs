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
public sealed class LockoutGuardVerbTests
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
	/// Verifies that removing the guard right after adding it leaves the service collection exactly as it was before the guard was added: the same descriptors, the same objects, in the same order.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_AfterAdd_LeavesTheServicesAsTheyWereBefore()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		int whileAdded = services.Count;
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());

		// Assert
		Assert.True(whileAdded > before.Length);
		Assert.Equal(before.Length, services.Count);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that removing the guard also drops what an update configured, and that the services of other packages that sit between and after the registrations of the guard stay, in order: a connection guard of another package and the change that
	/// the host made to the same options.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_DropsWhatUpdateConfigured_AndLeavesTheServicesOfOtherPackages()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = services.Configure<LockoutGuardOptions>(static options => options.MaxRefusals = 9);
		Governance(nettiller, static governance => governance.AddConnectionGuard<OtherGuard>());
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 7).AddConnectionGuard<SecondOtherGuard>());
		ServiceDescriptor second = Assert.Single(services, static descriptor => descriptor.ImplementationType == typeof(SecondOtherGuard));
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());

		// Assert
		Assert.True(before.Append(second).SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(9, OptionsOf(services).MaxRefusals);
	}

	/// <summary>
	/// Verifies that on a collection that holds nothing else the removal takes out the services of the guard and of its options and leaves the registrations that every package of the container shares (the open generic services of the options and
	/// the startup validator), which another package may rely on.
	/// </summary>
	[Fact]
	public void UnregisterGuard_OnABareCollection_LeavesTheRegistrationsThatEveryPackageShares()
	{
		// Arrange
		ServiceCollection services = new();
		LockoutGuardBuilderExtensions.RegisterGuard(services);
		int withTheGuard = services.Count;

		// Act
		LockoutGuardBuilderExtensions.UnregisterGuard(services);
		Type[] left = [.. services.Select(static descriptor => descriptor.ServiceType)];

		// Assert
		Assert.True(withTheGuard > left.Length);
		Assert.Contains(typeof(IOptions<>), left);
		Assert.Contains(typeof(IOptionsMonitor<>), left);
		Assert.Contains(typeof(IStartupValidator), left);
		Assert.DoesNotContain(typeof(IConnectionGuard), left);
		Assert.DoesNotContain(typeof(ILockoutGuard), left);
		Assert.DoesNotContain(typeof(DeviceLockoutGuard), left);
		Assert.DoesNotContain(typeof(LockoutRegistrations), left);
		Assert.DoesNotContain(typeof(IValidateOptions<LockoutGuardOptions>), left);
	}

	/// <summary>
	/// Verifies that the removal is recorded on the governance seam for the whole container under the owner of the package, that the guard is no longer in force, and that the feature log holds no finding and no problem besides those of a fresh container.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_RecordsTheRemoval_WithoutAFinding()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard().RemoveLockoutGuard());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord removed = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed);

		// Assert
		Assert.Equal("governance", removed.Seam);
		Assert.Equal(FeatureScope.Container, removed.Scope);
		Assert.Equal(PACKAGE, removed.Owner);
		Assert.False(catalog.Has("governance", KEY));
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that removing a guard that was never added is information that says there was nothing to remove, not a problem, that it adds no record and registers nothing.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_OfAnAbsentGuard_RecordsInformation_AndChangesNothing()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		FeatureRecord[] baselineHistory = BaselineHistory();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings.Except(baseline));
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(baselineHistory, catalog.History);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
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
	/// Verifies that a second cycle of addition and removal leaves the service collection exactly as it was before the guard was added, so that nothing of the first cycle stays behind: the same descriptors, the same objects, in the same order.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_AfterAnAddRemoveAddCycle_LeavesTheServicesAsTheyWereBefore()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());
		Governance(nettiller, static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 4));

		// Act
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed, FeatureAction.Added, FeatureAction.Updated, FeatureAction.Removed], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies what the removal does to a guard that another package recorded: it is removed from the feature log, as any package may remove an item of the governance seam, and the removal is recorded with this package as the actor; it is neither a
	/// problem nor information that there was nothing to remove, and it registers and removes no service, because there was no guard of this package to take out.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_OfAGuardThatAnotherPackageRecorded_RemovesItAndNamesThisPackageAsTheActor()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => _ = FeatureOperations.Add(governance, "Other.Package", FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.RemoveLockoutGuard());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([(FeatureAction.Added, "Other.Package"), (FeatureAction.Removed, PACKAGE)], catalog.History.Where(static record => record.Key == KEY).Select(static record => (record.Action, record.Owner)));
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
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
	/// Verifies that a removal from a keyed builder is information that it applies to every credential domain, and that it removes the services of the whole container.
	/// </summary>
	[Fact]
	public void RemoveLockoutGuard_FromAKeyedBuilder_SaysItAppliesToEveryDomain_AndRemovesTheServices()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.RemoveLockoutGuard());

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding information = Assert.Single(catalog.Findings.Except(baseline));
		Assert.Equal(KEY, information.Key);
		Assert.Equal(FeatureSeverity.Information, information.Severity);
		Assert.Contains("applies to every credential domain", information.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(0, Count<IConnectionGuard>(services));
	}

	/// <summary>
	/// Verifies that an update changes the options, is recorded as an update of the guard on the governance seam for the whole container under the owner of the package, with no finding, and that the registrations of the guard are not doubled.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_ChangesTheOptions_AndIsRecorded()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options =>
		{
			options.MaxRefusals = 7;
			options.Cooldown = TimeSpan.FromMinutes(3);
			options.MaxTrackedEntries = 11;
		}));

		// Act
		LockoutGuardOptions options = OptionsOf(services);
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord updated = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated);

		// Assert
		Assert.Equal(7, options.MaxRefusals);
		Assert.Equal(TimeSpan.FromMinutes(3), options.Cooldown);
		Assert.Equal(11, options.MaxTrackedEntries);
		Assert.Equal("governance", updated.Seam);
		Assert.Equal(FeatureScope.Container, updated.Scope);
		Assert.Equal(PACKAGE, updated.Owner);
		Assert.Equal(baseline, catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(1, Count<IConnectionGuard>(services));
	}

	/// <summary>
	/// Verifies that several updates are all applied, in the order they were made, after the change that the host made to the same options before the guard was added, so that a value from an update wins and a value that no update touched stays.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateLockoutGuard_IsAppliedInOrder_AfterTheConfigurationOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.Configure<LockoutGuardOptions>(static options =>
				{
					options.MaxRefusals = 5;
					options.Cooldown = TimeSpan.FromMinutes(2);
				});
				_ = services.AddNetTiller().ConfigureGovernance(static governance => governance
					.AddLockoutGuard()
					.UpdateLockoutGuard(static options => options.MaxRefusals = 7)
					.UpdateLockoutGuard(static options => options.MaxRefusals += 1));
			})
			.Build();

		// Act
		await host.StartAsync(Ct);
		LockoutGuardOptions options = host.Services.GetRequiredService<IOptions<LockoutGuardOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(8, options.MaxRefusals);
		Assert.Equal(TimeSpan.FromMinutes(2), options.Cooldown);
	}

	/// <summary>
	/// Verifies that an update that makes the options invalid fails the start of the host with the message of the validator.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateLockoutGuard_WithAnInvalidValue_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 0)))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("MaxRefusals must be from 1 to 100.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the options are validated when the host starts even when no update touched them: a value that the host configured itself is refused at start.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_WithInvalidOptionsFromTheHost_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) =>
			{
				_ = services.Configure<LockoutGuardOptions>(static options => options.Cooldown = TimeSpan.Zero);
				_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard());
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("Cooldown must be from one second to 24 hours.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the default options are valid when the host starts.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_WithTheDefaultOptions_StartsTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard()))
			.Build();

		// Act
		await host.StartAsync(Ct);
		ILockoutGuard control = host.Services.GetRequiredService<ILockoutGuard>();
		await host.StopAsync(Ct);

		// Assert
		_ = Assert.IsType<DeviceLockoutGuard>(control);
	}

	/// <summary>
	/// Verifies that updating a guard that was never added is a problem of the feature log that names the package, that the change is not made, that nothing is registered and that no record is added.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_OfAnAbsentGuard_IsAProblem_AndChangesNothing()
	{
		// Arrange
		FeatureRecord[] baselineHistory = BaselineHistory();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];
		bool called = false;

		// Act
		Governance(nettiller, governance => governance.UpdateLockoutGuard(options =>
		{
			called = true;
			options.MaxRefusals = 9;
		}));
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.False(called);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(baselineHistory, catalog.History);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(3, OptionsOf(services).MaxRefusals);
	}

	/// <summary>
	/// Verifies that updating a guard that was removed is a problem too: the removal ends the guard, and the change is not made.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_AfterARemoval_IsAProblem_AndChangesNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard().RemoveLockoutGuard());
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.UpdateLockoutGuard(static options => options.MaxRefusals = 9));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that an update from a keyed builder is information that it applies to every credential domain, and still changes the options.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_FromAKeyedBuilder_SaysItAppliesToEveryDomain_AndChangesTheOptions()
	{
		// Arrange
		FeatureFinding[] baseline = BaselineFindings();
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddLockoutGuard());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.UpdateLockoutGuard(static options => options.MaxRefusals = 7));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding information = Assert.Single(catalog.Findings.Except(baseline));
		Assert.Equal(KEY, information.Key);
		Assert.Equal(FeatureSeverity.Information, information.Severity);
		Assert.Contains("applies to every credential domain", information.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(7, OptionsOf(services).MaxRefusals);
	}

	/// <summary>
	/// Verifies that an update of a guard that the feature log holds but that has no registrations of this package (another route put the record there) still changes the options and does not fail.
	/// </summary>
	[Fact]
	public void UpdateLockoutGuard_WhenTheLogHoldsTheGuardWithoutItsRegistrations_StillChangesTheOptions()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => _ = FeatureOperations.Add(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		Governance(nettiller, static governance => governance.UpdateLockoutGuard(static options => options.MaxRefusals = 7));

		// Assert
		Assert.Equal(7, OptionsOf(services).MaxRefusals);
		Assert.Empty(CatalogOf(services).OpenProblems);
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
