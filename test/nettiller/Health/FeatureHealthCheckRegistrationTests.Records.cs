// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

public sealed partial class FeatureHealthCheckRegistrationTests
{
	#region The record

	/// <summary>
	/// Verifies that the verb records itself with the health-check seam, the name as the key, the container scope, the action Added and the owner it was given.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_RecordsTheHealthCheckSeamAtContainerScope()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		FeatureRecord record = Assert.Single(HealthRecords(services));
		Assert.Equal(new FeatureRecord(FeatureSeams.HEALTH_CHECK, AcmeHealthVerbs.CHECK_NAME, FeatureAction.Added, FeatureScope.Container, null, AcmeHealthVerbs.OWNER), record);
	}

	/// <summary>
	/// Verifies that a keyed builder records its credential domain, that the check is still registered once for the container, and that the call is reported as information, because a check of the container applies to every domain.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_FromAKeyedBuilder_RecordsTheDomainAndInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		Assert.Equal("lab", Assert.Single(HealthRecords(services)).Domain);
		Assert.Single(FeatureHealthChecks.CreateRegistrations(services));
		FeatureFinding finding = Assert.Single(AcmeFeatureVerbs.CatalogOf(services).Findings);
		Assert.Equal((FeatureSeams.HEALTH_CHECK, AcmeHealthVerbs.CHECK_NAME, "lab", FeatureSeverity.Information, AcmeHealthVerbs.OWNER), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
		Assert.Equal(FeatureHealthCheckBuilderExtensions.APPLIES_TO_EVERY_DOMAIN, finding.Text);
	}

	/// <summary>
	/// Verifies that the builder of the default domain records no finding: the check belongs to the container and the default domain is not one of several.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_FromTheDefaultBuilder_RecordsNoFinding()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddAcmeHealth());

		// Assert
		Assert.Empty(AcmeFeatureVerbs.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that every call from a keyed builder is reported, as the reference verbs report it, while the check is still registered and recorded once.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_CalledTwiceFromAKeyedBuilder_ReportsInformationOnEachCallAndRegistersOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddAcmeHealth().AddAcmeHealth());

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Information], catalog.Findings.Select(static finding => finding.Severity));
		Assert.Single(HealthRecords(services));
		Assert.Single(services, static descriptor => descriptor.IsKeyedService && descriptor.ServiceType == typeof(AcmeHealthCheck));
	}

	/// <summary>
	/// Verifies that another owner on a name that is taken, from a keyed builder, is a problem as well as information: the call applies to every domain, and it cannot take the name.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithAnotherOwnerFromAKeyedBuilder_RecordsInformationAndTheProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddPlainBuilder().ConfigureObservability(static scope => scope.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme"));

		// Act
		_ = services.AddPlainBuilder(serviceKey: "lab").ConfigureObservability(static scope => scope.AddFeatureHealthCheck<OtherAcmeHealthCheck>(OTHER_OWNER, "acme"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal([FeatureSeverity.Information, FeatureSeverity.Problem], catalog.Findings.Select(static finding => finding.Severity));
		Assert.All(catalog.Findings, static finding => Assert.Equal(("lab", OTHER_OWNER), (finding.Domain, finding.Owner)));
		Assert.Single(HealthRecords(services));
	}

	/// <summary>
	/// Verifies the verb against the scenarios of the feature-verb contract that fit it: adding the same check twice changes nothing, and adding it from a keyed builder is reported as information. The verb has no
	/// <c>Use</c>, <c>Remove</c> or <c>Update</c> form, so the other scenarios do not apply to it.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[InlineData("Add_TheSameItemTwice_ChangesNothingTheSecondTime")]
	[InlineData("ContainerVerb_FromAKeyedBuilder_RecordsInformation")]
	public async Task AddFeatureHealthCheck_OnTheFeatureVerbContract_Passes(string scenario)
	{
		// Arrange
		HealthVerbHarness harness = new();

		// Act and Assert
		await FeatureVerbContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the verb returns the scope it was called on, so calls chain.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? opened = null;
		IObservabilityBuilder? returned = null;

		// Act
		_ = services.AddPlainBuilder().ConfigureObservability(scope =>
		{
			opened = scope;
			returned = scope.AddAcmeHealth();
		});

		// Assert
		Assert.NotNull(opened);
		Assert.Same(opened, returned);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a missing builder is refused.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithANullBuilder_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck<AcmeHealthCheck>(null!, AcmeHealthVerbs.OWNER, "acme"));
	}

	/// <summary>
	/// Verifies that an owner or a name that is not a valid name is refused before anything is written, so a refused call leaves the collection as it was.
	/// </summary>
	/// <param name="owner">The owner.</param>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("", "acme")]
	[InlineData("Contoso NetTiller", "acme")]
	[InlineData(AcmeHealthVerbs.OWNER, "")]
	[InlineData(AcmeHealthVerbs.OWNER, "not a name!")]
	[InlineData(AcmeHealthVerbs.OWNER, "also/bad")]
	public void AddFeatureHealthCheck_WithAnInvalidOwnerOrName_ThrowsAndWritesNothing(string owner, string name)
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);
		int before = services.Count;

		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(owner, name));
		Assert.Equal(before, services.Count);
	}

	/// <summary>
	/// Verifies that a tag that is null or blank is refused before anything is written, because the health check service would fail on it when it builds its registrations.
	/// </summary>
	/// <param name="tag">The tag.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void AddFeatureHealthCheck_WithABlankTag_ThrowsAndWritesNothing(string? tag)
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);
		int before = services.Count;

		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, "acme", tags: [NetTillerHealthChecks.READY_TAG, tag!]));
		Assert.Equal(before, services.Count);
	}

	/// <summary>
	/// Verifies that a missing name or owner is refused.
	/// </summary>
	[Fact]
	public void AddFeatureHealthCheck_WithANullOwnerOrName_Throws()
	{
		// Arrange
		ServiceCollection services = new();
		IObservabilityBuilder? scope = null;
		_ = services.AddPlainBuilder().ConfigureObservability(opened => scope = opened);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(null!, "acme"));
		_ = Assert.Throws<ArgumentNullException>(() => scope!.AddFeatureHealthCheck<AcmeHealthCheck>(AcmeHealthVerbs.OWNER, null!));
	}

	/// <summary>
	/// Verifies that a missing service collection is refused.
	/// </summary>
	[Fact]
	public void CreateRegistrations_WithANullCollection_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureHealthChecks.CreateRegistrations(null!));
	}

	#endregion
}
