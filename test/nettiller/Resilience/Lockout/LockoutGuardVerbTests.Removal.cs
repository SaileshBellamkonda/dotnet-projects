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
}
