// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class TokenBucketVerbTests
{
	/// <summary>
	/// Verifies that removing the bucket while another package holds the key takes out nothing and registers nothing: the service collection is as it was, with the guard and the configuration of the host in it, and the call is neither a finding nor a problem.
	/// </summary>
	[Fact]
	public void RemoveTokenBucket_WhenAnotherPackageHoldsTheKey_TakesOutNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = NetTillerOver(services);
		_ = services.AddSingleton<IConnectionGuard>(new HostGuard());
		_ = services.Configure<TokenBucketOptions>(static options => options.Burst = 9);
		_ = builder.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = builder.ConfigureGovernance(static governance => governance.RemoveTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(0, CountOf<BucketRegistrations>(services));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that changing the options while another package holds the key makes no change: nothing reads them, so no configuration is registered and the service collection is as it was.
	/// </summary>
	[Fact]
	public void UpdateTokenBucket_WhenAnotherPackageHoldsTheKey_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = NetTillerOver(services);
		_ = builder.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = builder.ConfigureGovernance(static governance => governance.UpdateTokenBucket(static options => options.Burst = 3));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(0, CountOf<IConfigureOptions<TokenBucketOptions>>(services));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that changing the options after the record of the bucket was dropped on its own makes no change: the feature log says that no bucket is in force, so the call is a problem of the feature log and no configuration is registered, although the bucket is still registered.
	/// </summary>
	[Fact]
	public void UpdateTokenBucket_AfterTheRecordWasDropped_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket());
		_ = nettiller.ConfigureGovernance(static governance => _ = FeatureOperations.Remove(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.UpdateTokenBucket(static options => options.Burst = 3));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(0, CountOf<IConfigureOptions<TokenBucketOptions>>(services));
		Assert.Equal(1, CountOf<BucketRegistrations>(services));
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(catalog.OpenProblems).Severity);
	}

	/// <summary>
	/// Verifies that the removal takes out the registrations whatever the feature log holds: after the record of the bucket was dropped on its own, the removal still returns the service collection to what it was before the bucket was added, and says that there was nothing in force.
	/// </summary>
	[Fact]
	public void RemoveTokenBucket_AfterTheRecordWasDropped_StillTakesOutTheRegistrations()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 2));
		_ = nettiller.ConfigureGovernance(static governance => _ = FeatureOperations.Remove(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(KEY, finding.Key);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal takes out exactly what the addition registered, and nothing else: the service collection is the one from before the addition, a guard and a configuration of the options that the host registered stay, and the removal is recorded with no finding and no problem.
	/// </summary>
	[Fact]
	public void RemoveTokenBucket_TakesOutExactlyWhatWasAddedAndLeavesTheRestAlone()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		_ = services.AddSingleton<IConnectionGuard>(new HostGuard());
		_ = services.Configure<TokenBucketOptions>(static options => options.Burst = 9);
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.MaxKeys = 50));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated, FeatureAction.Removed], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that removing a bucket that was never added is information and not a problem, and changes no registration.
	/// </summary>
	[Fact]
	public void RemoveTokenBucket_OfAnAbsentBucket_RecordsInformationAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveTokenBucket());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a change of the options is read by the guard: with a burst of two the third attempt is refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateTokenBucket_ChangesTheOptionsTheGuardReads()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services, new ManualTimeProvider()).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 2));
		TokenBucketGuard guard = GuardOf(services);

		// Act
		int allowed = await AllowedInARowAsync(guard, Attempt());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(2, allowed);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that changes apply in the order they were made, so the last one wins, and that each is recorded as an update with no finding.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateTokenBucket_CalledTwice_AppliesTheChangesInOrderAndRecordsBoth()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services, new ManualTimeProvider()).ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 2).UpdateTokenBucket(static options => options.Burst = 4));

		// Act
		int allowed = await AllowedInARowAsync(GuardOf(services), Attempt());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(4, allowed);
		Assert.Equal(2, catalog.History.Count(static record => record.Key == KEY && record.Action == FeatureAction.Updated));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that changing the options of a bucket that was never added is a problem of the feature log and that the change is not made, because nothing would read it.
	/// </summary>
	[Fact]
	public void UpdateTokenBucket_OfAnAbsentBucket_RecordsAProblemAndMakesNoChange()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = NetTillerOver(services);
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.UpdateTokenBucket(static options => options.Burst = 2));
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Single(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a change from a keyed builder is information that it applies to every credential domain, and is made.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdateTokenBucket_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndIsMade()
	{
		// Arrange
		ServiceCollection services = new();
		_ = NetTillerOver(services, new ManualTimeProvider()).ConfigureGovernance(static governance => governance.AddTokenBucket());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.UpdateTokenBucket(static options => options.Burst = 3));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		int allowed = await AllowedInARowAsync(GuardOf(services), Attempt());

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Equal(3, allowed);
		Assert.Empty(catalog.OpenProblems);
	}
}
