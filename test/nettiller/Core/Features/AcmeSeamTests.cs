// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the reference verbs for the rules that the contract scenarios do not run: the severity of a replacement, a selection of the container from two builders, an item that another package added, and the actor of a removal.
/// </summary>
/// <remarks>
/// The reference verbs are what a package author copies, so each rule a verb implements is pinned here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcmeSeamTests
{
	private const string OTHER_OWNER = "Contoso.NetTiller.Other";

	#region Use

	/// <summary>
	/// Verifies that the second selection of a builder is recorded as a replacement and reported as information, because the last call wins.
	/// </summary>
	[Fact]
	public void Use_ReplacingTheSelectionOfTheSameBuilder_RecordsReplacedAndInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UseAcmeSessionProtocol("acme-ssh").UseAcmeSessionProtocol("acme-telnet");

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], catalog.History.Select(static record => record.Action));
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeverity.Information, "acme-telnet"), (finding.Severity, finding.Key));
	}

	/// <summary>
	/// Verifies that selecting the first item of a seam records a selection and no finding.
	/// </summary>
	[Fact]
	public void Use_OnASeamWithoutASelection_RecordsSelectedAndNoFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UseAcmeSessionProtocol("acme-ssh");

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal(FeatureAction.Selected, Assert.Single(catalog.History).Action);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that an exclusive seam of the container selected from the builder of a domain and then from the default builder is a problem, because two builders are in dispute over it.
	/// </summary>
	[Fact]
	public void Use_OnAContainerSeamFromADifferentBuilder_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder keyed = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = keyed.UseAcmeLeaseCoordinator("acme-leases");
		_ = shared.UseAcmeLeaseCoordinator("acme-store");

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeverity.Problem, "acme-store", (string?)null), (finding.Severity, finding.Key, finding.Domain));
		Assert.Equal("acme-store", Assert.Single(catalog.Effective).Key);
	}

	/// <summary>
	/// Verifies that a second selection from the same builder on an exclusive seam of the container is information and not a problem.
	/// </summary>
	[Fact]
	public void Use_OnAContainerSeamFromTheSameBuilder_RecordsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Act
		_ = builder.UseAcmeLeaseCoordinator("acme-leases").UseAcmeLeaseCoordinator("acme-store");

		// Assert
		FeatureFinding finding = Assert.Single(AcmeFeatureVerbs.CatalogOf(services).Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	#endregion

	#region Add, Remove and Update

	/// <summary>
	/// Verifies that an item another package added is a problem for the second package, and that the first registration stays in force.
	/// </summary>
	[Fact]
	public void Add_OfAnItemAnotherPackageAdded_RecordsAProblemAndKeepsTheFirst()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		AcmeSeam.Add(builder, OTHER_OWNER, FeatureSeams.GOVERNANCE, FeatureScope.Container, "acme-policy");

		// Act
		_ = builder.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeverity.Problem, AcmeFeatureVerbs.OWNER), (finding.Severity, finding.Owner));
		Assert.Equal(OTHER_OWNER, Assert.Single(catalog.Effective).Owner);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a package removes an item that another package added, and the record names the actor.
	/// </summary>
	[Fact]
	public void Remove_OfAnItemAnotherPackageAdded_RemovesItAndNamesTheActor()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		AcmeSeam.Add(builder, OTHER_OWNER, FeatureSeams.GOVERNANCE, FeatureScope.Container, "acme-policy");

		// Act
		_ = builder.ConfigureGovernance(scope => scope.RemoveAcmePolicy("acme-policy"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Empty(catalog.Effective);
		Assert.Empty(catalog.Findings);
		FeatureRecord removal = catalog.History[^1];
		Assert.Equal((FeatureAction.Removed, AcmeFeatureVerbs.OWNER), (removal.Action, removal.Owner));
	}

	/// <summary>
	/// Verifies that an item that was removed can be added again, and is then in force once.
	/// </summary>
	[Fact]
	public void Add_AfterARemoval_PutsTheItemInForceAgain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder
			.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"))
			.ConfigureGovernance(scope => scope.RemoveAcmePolicy("acme-policy"))
			.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal("acme-policy", Assert.Single(catalog.Effective).Key);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed, FeatureAction.Added], catalog.History.Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies that an update of an item in force changes it in place: the item stays as it was put in force, the update is in the history, and nothing is reported.
	/// </summary>
	[Fact]
	public void Update_OfAnItemInForce_KeepsTheViewAndRecordsTheUpdate()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder
			.ConfigureObservability(scope => scope.AddAcmeTranscriptSink("acme-file"))
			.ConfigureObservability(scope => scope.UpdateAcmeTranscriptSink("acme-file"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.Equal(FeatureAction.Added, Assert.Single(catalog.Effective).Action);
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated], catalog.History.Select(static record => record.Action));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that an item of one credential domain is not found from another domain: removing it there is reported as information and leaves it in force.
	/// </summary>
	[Fact]
	public void Remove_OfADomainItemFromAnotherDomain_IsInformationAndKeepsTheItem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder domainA = services.AddNetTillerWithoutDefaultRecords(serviceKey: "domain-a");
		INetTillerBuilder domainB = services.AddNetTillerWithoutDefaultRecords(serviceKey: "domain-b");
		_ = domainA.ConfigureObservability(scope => scope.AddAcmeTranscriptSink("acme-file"));

		// Act
		_ = domainB.ConfigureObservability(scope => scope.RemoveAcmeTranscriptSink("acme-file"));

		// Assert
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, "acme-file", "domain-a"));
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal((FeatureSeverity.Information, "domain-b"), (finding.Severity, finding.Domain));
	}

	#endregion

	#region What an item owns

	/// <summary>
	/// Verifies that a second selection drops what the previous selection owned and registers what the new one needs, so the service collection holds one selection and not both.
	/// </summary>
	[Fact]
	public void Use_ReplacingTheSelection_DropsWhatThePreviousSelectionOwned()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UseAcmeSessionProtocol("acme-ssh").UseAcmeSessionProtocol("acme-telnet");

		// Assert
		Assert.Equal(0, AcmeSeam.CountOwned(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, "acme-ssh", null));
		Assert.Equal(1, AcmeSeam.CountOwned(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, "acme-telnet", null));
	}

	/// <summary>
	/// Verifies that a selection in one credential domain drops only what the same domain selected before.
	/// </summary>
	[Fact]
	public void Use_InOneDomain_LeavesWhatAnotherDomainOwns()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder domainA = services.AddNetTillerWithoutDefaultRecords(serviceKey: "domain-a");
		INetTillerBuilder domainB = services.AddNetTillerWithoutDefaultRecords(serviceKey: "domain-b");
		_ = domainA.UseAcmeSessionProtocol("acme-ssh");

		// Act
		_ = domainB.UseAcmeSessionProtocol("acme-ssh").UseAcmeSessionProtocol("acme-telnet");

		// Assert
		Assert.True(AcmeSeam.Owns(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, "acme-ssh", "domain-a"));
		Assert.False(AcmeSeam.Owns(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, "acme-ssh", "domain-b"));
		Assert.True(AcmeSeam.Owns(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, "acme-telnet", "domain-b"));
	}

	/// <summary>
	/// Verifies that adding the same item twice registers it once, so the service collection does not grow on the second call.
	/// </summary>
	[Fact]
	public void Add_TheSameItemTwice_RegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder
			.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"))
			.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"));

		// Assert
		Assert.Equal(1, AcmeSeam.CountOwned(services, FeatureSeams.GOVERNANCE, FeatureScope.Container, "acme-policy", null));
	}

	/// <summary>
	/// Verifies that a removal drops what the item owned, whoever added it.
	/// </summary>
	[Fact]
	public void Remove_OfAnItemInForce_DropsWhatItOwned()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = builder.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"));

		// Act
		_ = builder.ConfigureGovernance(scope => scope.RemoveAcmePolicy("acme-policy"));

		// Assert
		Assert.False(AcmeSeam.Owns(services, FeatureSeams.GOVERNANCE, FeatureScope.Container, "acme-policy", null));
	}

	/// <summary>
	/// Verifies that an update changes the item in place: it still owns exactly one registration.
	/// </summary>
	[Fact]
	public void Update_OfAnItemInForce_KeepsOneRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = builder.ConfigureGovernance(scope => scope.AddAcmePolicy("acme-policy"));

		// Act
		_ = builder.ConfigureGovernance(scope => scope.UpdateAcmePolicy("acme-policy"));

		// Assert
		Assert.Equal(1, AcmeSeam.CountOwned(services, FeatureSeams.GOVERNANCE, FeatureScope.Container, "acme-policy", null));
	}

	#endregion
}
