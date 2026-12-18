// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // One test covers the experimental endpoint protocol verbs.

using System.Text.Json;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="FeatureHealthCheck"/>: the report lists the features that are in force by seam and key, counts the findings, and grades the problems as degraded, never as unhealthy.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureHealthCheckTests
{
	private static FeatureHealthCheck CheckOf(IServiceCollection services) => new(AcmeFeatureVerbs.CatalogOf(services));

	private static IReadOnlyDictionary<string, string[]> FeaturesOf(HealthCheckResult result) =>
		Assert.IsAssignableFrom<IReadOnlyDictionary<string, string[]>>(result.Data["features"]);

	#region The list

	/// <summary>
	/// Verifies that the report lists the features that are in force by seam and key, in the order they were put in force, and counts them.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithFeaturesInForce_ListsThemBySeamAndKey()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder()
			.UseAcmeLeases()
			.UseAcmeProtocol("ssh")
			.ConfigureGovernance(static scope => scope.AddAcmeGovernance())
			.ConfigureConfigRules(static scope => scope.AddAcmeRule());

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		IReadOnlyDictionary<string, string[]> features = FeaturesOf(result);
		Assert.Equal(["lease-coordinator", "session-protocol", "governance", "config-rule"], features.Keys);
		Assert.Equal(["acme-leases"], features["lease-coordinator"]);
		Assert.Equal(["ssh"], features["session-protocol"]);
		Assert.Equal(["acme-item"], features["governance"]);
		Assert.Equal(["acme-item"], features["config-rule"]);
		Assert.Equal(4, result.Data["featureCount"]);
		Assert.Equal(4, result.Data["seamCount"]);
	}

	/// <summary>
	/// Verifies that a feature that was removed is not listed, because the report is the view of what is in force and not the history.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AfterARemoval_DoesNotListTheRemovedFeature()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddPlainBuilder().UseAcmeLeases();
		_ = builder.UseAcmeProtocol("ssh").RecordFeature(FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Removed, FeatureScope.Domain, AcmeFeatureVerbs.OWNER);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		IReadOnlyDictionary<string, string[]> features = FeaturesOf(result);
		Assert.Equal(["lease-coordinator"], features.Keys);
		Assert.Equal(1, result.Data["featureCount"]);
	}

	/// <summary>
	/// Verifies that one item that is in force in two credential domains is listed once, and that the report never names a credential domain.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ForAFeatureOfTwoDomains_ListsTheKeyOnceAndNamesNoDomain()
	{
		// Arrange
		const string DOMAIN = "lab-domain-xyz";
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeProtocol("ssh");
		_ = services.AddPlainBuilder(serviceKey: DOMAIN).UseAcmeProtocol("ssh");

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		Assert.Equal(["ssh"], FeaturesOf(result)["session-protocol"]);
		Assert.Equal(1, result.Data["featureCount"]);
		Assert.DoesNotContain(DOMAIN, JsonSerializer.Serialize(result.Data), StringComparison.Ordinal);
		Assert.DoesNotContain(DOMAIN, result.Description, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that seams and keys are compared ignoring case: one item that two credential domains put in force under names that differ only in case is listed once, under the spelling that was put in force first.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ForSeamsAndKeysThatDifferOnlyInCase_ListsThemOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeProtocol("SSH");
		_ = services.AddPlainBuilder(serviceKey: "lab").RecordFeature("Session-Protocol", "ssh", FeatureAction.Selected, FeatureScope.Domain, AcmeFeatureVerbs.OWNER);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		IReadOnlyDictionary<string, string[]> features = FeaturesOf(result);
		Assert.Equal(["session-protocol"], features.Keys);
		Assert.Equal(["SSH"], features["session-protocol"]);
		Assert.Equal(1, result.Data["featureCount"]);
		Assert.Equal(1, result.Data["seamCount"]);
	}

	/// <summary>
	/// Verifies that an endpoint protocol of a credential domain is listed like every feature in force.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ListsAnAddedEndpointProtocol()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().AddEndpointProtocol(AcmeFeatureVerbs.OWNER, new() { Key = "echo", DefaultPort = 7 });

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(["echo"], FeaturesOf(result)[FeatureSeams.MANAGEMENT_CAPABILITY]);
	}

	/// <summary>
	/// Verifies that a catalog in which nothing is in force (a requirement only) gives a healthy report with an empty list.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithNothingInForce_IsHealthyWithAnEmptyList()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Empty(FeaturesOf(result));
		Assert.Equal(0, result.Data["featureCount"]);
		Assert.Equal(0, result.Data["seamCount"]);
	}

	#endregion

	#region The grade

	/// <summary>
	/// Verifies that features without problems are healthy, with the fixed description, and that information does not change the grade.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInformationOnly_IsHealthy()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeLeases().RecordFinding(FeatureSeams.LEASE_COORDINATOR, "acme-leases", FeatureSeverity.Information, "A selection replaced an earlier one.", AcmeFeatureVerbs.OWNER);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(FeatureHealthCheck.HEALTHY, result.Description);
		Assert.Equal(1, result.Data["informationCount"]);
		Assert.Equal(0, result.Data["problemCount"]);
	}

	/// <summary>
	/// Verifies that a problem finding makes the report degraded, with the fixed description, and that the report counts it without repeating its text.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithAProblem_IsDegraded()
	{
		// Arrange
		const string TEXT = "Two owners claim one key.";
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeLeases().RecordFinding(FeatureSeams.DRIVER, "linux", FeatureSeverity.Problem, TEXT, AcmeFeatureVerbs.OWNER);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services));

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(FeatureHealthCheck.DEGRADED, result.Description);
		Assert.Equal(1, result.Data["problemCount"]);
		Assert.Equal(0, result.Data["informationCount"]);
		Assert.DoesNotContain(TEXT, JsonSerializer.Serialize(result.Data), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check is never unhealthy: a registration whose failure status is unhealthy still reports degraded for a problem, because the catalog is configuration and not a runtime fault.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithAProblemAndAnUnhealthyFailureStatus_StaysDegraded()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().RecordFinding(FeatureSeams.DRIVER, "linux", FeatureSeverity.Problem, "Two owners claim one key.", AcmeFeatureVerbs.OWNER);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(CheckOf(services), HealthStatus.Unhealthy);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a missing catalog is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithANullCatalog_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new FeatureHealthCheck(null!));
	}

	/// <summary>
	/// Verifies that a missing context is refused.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithANullContext_Throws()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().UseAcmeLeases();
		FeatureHealthCheck check = CheckOf(services);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await check.CheckHealthAsync(null!, TestContext.Current.CancellationToken));
	}

	#endregion
}
