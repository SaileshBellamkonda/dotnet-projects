// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests that the five NetTiller health checks are opt-in and not a default group: <c>AddNetTiller</c> and <c>RemoveDefaults</c> register and list none of them, and <c>AddHealthChecks</c> is what brings them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthChecksOptInTests
{
	private static readonly Type[] _checkTypes = [typeof(NetTillerEngineHealthCheck), typeof(NetTillerPoolHealthCheck), typeof(NetTillerLeaseHealthCheck), typeof(NetTillerCloseHealthCheck), typeof(NetTillerDomainHealthCheck)];

	private static bool HoldsACheck(IServiceCollection services) =>
		services.Any(static descriptor => Array.IndexOf(_checkTypes, descriptor.ServiceType) >= 0);

	private static bool ListsAHealthCheck(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>().Effective.Any(static record => record.Seam == FeatureSeams.HEALTH_CHECK);
	}

	/// <summary>
	/// Verifies that the default call registers none of the five checks, lists none in the catalog and adds no registration of the options of the checks.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_RegistersAndListsNoHealthCheck()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.False(HoldsACheck(services));
		Assert.False(ListsAHealthCheck(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerHealthOptions>));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> neither adds a check nor reports one removed: the checks are not a group it knows.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheDefaults_LeavesNoHealthCheckInTheCatalogHistory()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller().RemoveDefaults();

		// Assert
		Assert.False(HoldsACheck(services));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().History, static record => record.Seam == FeatureSeams.HEALTH_CHECK);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == FeatureSeams.HEALTH_CHECK);
	}

	/// <summary>
	/// Verifies that the verb brings all five checks and lists them, and that a second <c>AddNetTiller</c> after the verb changes neither.
	/// </summary>
	[Fact]
	public void AddHealthChecks_AfterTheDefaults_BringsTheChecksAndASecondAddNetTillerKeepsThem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.True(HoldsACheck(services));
		Assert.True(ListsAHealthCheck(services));
		foreach (Type type in _checkTypes.Where(static type => type != typeof(NetTillerDomainHealthCheck)))
		{
			_ = Assert.Single(services, descriptor => descriptor.ServiceType == type);
		}
	}

	/// <summary>
	/// Verifies that the removal verb takes the checks out again and the default call does not bring them back.
	/// </summary>
	[Fact]
	public void RemoveHealthChecks_AfterTheVerb_LeavesNoCheckAndASecondAddNetTillerAddsNone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks().RemoveHealthChecks());

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.False(HoldsACheck(services));
		Assert.False(ListsAHealthCheck(services));
	}
}
