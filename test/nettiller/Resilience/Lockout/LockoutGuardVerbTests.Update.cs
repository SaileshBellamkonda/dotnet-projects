// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

public sealed partial class LockoutGuardVerbTests
{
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
}
