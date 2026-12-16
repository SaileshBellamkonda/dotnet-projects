// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class FeatureCatalogTests
{
	#region Exclusive seams

	/// <summary>
	/// Verifies that selecting again on an exclusive container seam replaces what was selected, whichever builder selects, and that a replaced item is gone from the effective view.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveContainerSeam_KeepsTheLastSelection()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = Record(shared, FeatureSeams.LEASE_COORDINATOR, "in-process", FeatureAction.Selected, FeatureScope.Container);
		_ = Record(lab, FeatureSeams.LEASE_COORDINATOR, "acme", FeatureAction.Selected, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		FeatureRecord only = Assert.Single(catalog.Effective);
		Assert.Equal(("acme", "lab"), (only.Key, only.Domain));
		Assert.Equal(2, catalog.History.Count);
	}

	/// <summary>
	/// Verifies that a replacement on an exclusive seam replaces the selection like a new selection does.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveSeam_AReplacedRecordReplacesTheSelection()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.LEASE_COORDINATOR, "in-process", FeatureAction.Selected, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.LEASE_COORDINATOR, "acme", FeatureAction.Replaced, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["acme"], catalog.Effective.Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that an exclusive seam of domain scope is exclusive in each credential domain: a selection in one domain leaves the selection of another alone.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveDomainSeam_IsExclusiveInEachDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = Record(shared, FeatureSeams.CREDENTIAL_PROVIDER, "vault", FeatureAction.Selected, FeatureScope.Domain);
		_ = Record(lab, FeatureSeams.CREDENTIAL_PROVIDER, "vault", FeatureAction.Selected, FeatureScope.Domain);
		_ = Record(lab, FeatureSeams.CREDENTIAL_PROVIDER, "file", FeatureAction.Selected, FeatureScope.Domain);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[("vault", (string?)null), ("file", "lab")],
			catalog.Effective.Select(static record => (record.Key, record.Domain)));
	}

	/// <summary>
	/// Verifies the owner's scenario: selecting telnet after ssh in a domain leaves telnet only, and another domain keeps its protocol.
	/// </summary>
	[Fact]
	public void Effective_SessionProtocol_SelectingAnotherLeavesTheLastOneOfTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = shared.UseAcmeProtocol("ssh").UseAcmeProtocol("telnet");
		_ = lab.UseAcmeProtocol("ssh");
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[("telnet", (string?)null), ("ssh", "lab")],
			catalog.Effective.Select(static record => (record.Key, record.Domain)));
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh"));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "telnet"));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh", "lab"));
	}

	/// <summary>
	/// Verifies that an update of the options of the selected item, or an add, does not displace the selection of an exclusive seam.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveSeam_AnUpdateDoesNotDisplaceTheSelection()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Selected, FeatureScope.Domain);
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Updated, FeatureScope.Domain);
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureAction.Updated, FeatureScope.Domain);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		FeatureRecord only = Assert.Single(catalog.Effective);
		Assert.Equal(("ssh", FeatureAction.Selected), (only.Key, only.Action));
	}

	/// <summary>
	/// Verifies that an exclusive-per-key seam recorded at container scope is exclusive for each key, not for the seam: two keys coexist and the same key is replaced in its place.
	/// </summary>
	/// <remarks>The session protocol seam stands in for a seam keyed by an engine format, such as a template-engine seam, which is container scoped; no well-known exclusive-per-key seam is container scoped yet.</remarks>
	[Fact]
	public void Effective_ExclusivePerKeyAtContainerScope_IsExclusiveForEachKey()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "textextract", FeatureAction.Selected, FeatureScope.Container, OWNER_A);
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "other", FeatureAction.Selected, FeatureScope.Container, OWNER_A);
		_ = Record(builder, FeatureSeams.SESSION_PROTOCOL, "textextract", FeatureAction.Replaced, FeatureScope.Container, OWNER_B);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[("textextract", OWNER_B), ("other", OWNER_A)],
			catalog.Effective.Select(static record => (record.Key, record.Owner)));
	}

	/// <summary>
	/// Verifies that selecting the item that is already in force again keeps it in its place, ahead of the items of other credential domains that were put in force after it.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveSeam_SelectingTheItemInForceAgain_KeepsItsPlace()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = shared.UseAcmeProtocol("ssh");
		_ = lab.UseAcmeProtocol("telnet");
		_ = shared.UseAcmeProtocol("ssh");
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[("ssh", (string?)null), ("telnet", "lab")],
			catalog.Effective.Select(static record => (record.Key, record.Domain)));
		Assert.Equal(3, catalog.History.Count);
	}

	/// <summary>
	/// Verifies that selecting an item that is in force while other items of its partition are in force too drops those others and keeps the selected item in its place.
	/// </summary>
	[Fact]
	public void Effective_ExclusiveSeam_SelectingAnItemInForce_DropsTheRestOfItsPartition_AndKeepsItsPlace()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = Record(shared, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Added, FeatureScope.Domain);
		_ = Record(shared, FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureAction.Added, FeatureScope.Domain);
		_ = Record(lab, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Selected, FeatureScope.Domain);
		_ = Record(shared, FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureAction.Selected, FeatureScope.Domain, OWNER_B);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[("telnet", (string?)null, OWNER_B), ("ssh", "lab", OWNER_A)],
			catalog.Effective.Select(static record => (record.Key, record.Domain, record.Owner)));
	}

	#endregion
}
