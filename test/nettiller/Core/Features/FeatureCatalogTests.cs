// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureCatalog"/>: the effective view that the history of records adds up to, the history itself, the findings, the lookup, and how a host gets the catalog.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FeatureCatalogTests
{
	private const string OWNER_A = "Contoso.NetTiller.A";

	private const string OWNER_B = "Contoso.NetTiller.B";

	private static INetTillerBuilder Keyed(ServiceCollection services, string key) => services.AddNetTillerWithoutDefaultRecords(serviceKey: key);

	private static INetTillerBuilder Record(INetTillerBuilder builder, string seam, string key, FeatureAction action, FeatureScope scope, string owner = OWNER_A) =>
		builder.RecordFeature(seam, key, action, scope, owner);

	#region How a host gets the catalog

	/// <summary>
	/// Verifies that the catalog resolves from the container as one singleton, and that it is registered once however many domains and records there are.
	/// </summary>
	[Fact]
	public void Catalog_ResolvesAsOneSingleton_RegisteredOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		_ = Keyed(services, "lab").UseAcmeLeases();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog first = provider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog second = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Same(first, second);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(FeatureCatalog));
	}

	/// <summary>
	/// Verifies that the catalog is a live read-only view of the log: a record made after the container was built is seen at the next read.
	/// </summary>
	[Fact]
	public void Catalog_SeesTheRecordsMadeAfterTheContainerWasBuilt()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IReadOnlyList<FeatureRecord> before = catalog.History;

		// Act
		_ = builder.UseAcmeProtocol("ssh");

		// Assert
		Assert.Single(before);
		Assert.Equal(2, catalog.History.Count);
		Assert.Equal(2, catalog.Effective.Count);
	}

	/// <summary>
	/// Verifies that a log nobody wrote to gives an empty catalog.
	/// </summary>
	[Fact]
	public void Catalog_OverAnEmptyLog_IsEmpty()
	{
		// Arrange
		FeatureCatalog catalog = new(FeatureLog.For(new ServiceCollection()));

		// Assert
		Assert.Empty(catalog.Effective);
		Assert.Empty(catalog.History);
		Assert.Empty(catalog.Findings);
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh"));
	}

	/// <summary>
	/// Verifies that a host resolves the catalog although no verb recorded anything, and that the catalog is empty, for the default domain and for a keyed one. Nothing was written, so the collection
	/// holds no log and none of what comes with one: no validator, no check on start and no hook. The first <c>AddNetTiller</c> records its default groups, so a plain host has a log; this host adds NetTiller with defaults that record nothing.
	/// </summary>
	[Fact]
	public void Catalog_OfAHostWhoseDefaultsRecordNothing_ResolvesAnEmptyCatalog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = Keyed(services, "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(catalog.Effective);
		Assert.Empty(catalog.History);
		Assert.Empty(catalog.Findings);
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh"));
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh", "lab"));
		Assert.Same(catalog, provider.GetRequiredService<FeatureCatalog>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(FeatureCatalog));
		Assert.Null(FeatureLog.Find(services));
		Assert.DoesNotContain(services, static descriptor => descriptor.ImplementationType == typeof(FeatureValidator));
	}

	#endregion

	#region Effective view and history

	/// <summary>
	/// Verifies that an added item is effective with every field the verb recorded, and is in the history too.
	/// </summary>
	[Fact]
	public void Effective_AfterAnAdd_HoldsTheItemWithItsSeamKeyScopeDomainOwnerAndAction()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = Record(Keyed(services, "lab"), FeatureSeams.DRIVER, "cisco_ios", FeatureAction.Added, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		FeatureRecord expected = new(FeatureSeams.DRIVER, "cisco_ios", FeatureAction.Added, FeatureScope.Container, "lab", OWNER_A);
		Assert.Equal([expected], catalog.Effective);
		Assert.Equal([expected], catalog.History);
	}

	/// <summary>
	/// Verifies that adding the same item again is one effective item, in the place of the first, with the data of the later record, while the history keeps both.
	/// </summary>
	[Fact]
	public void Effective_AddingTheSameItemAgain_KeepsOneItemInItsPlaceWithTheLaterRecord()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.DRIVER, "first", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container, OWNER_A);
		_ = Record(builder, FeatureSeams.DRIVER, "last", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "LINUX", FeatureAction.Added, FeatureScope.Container, OWNER_B);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["first", "LINUX", "last"], catalog.Effective.Select(static record => record.Key));
		Assert.Equal(OWNER_B, catalog.Effective[1].Owner);
		Assert.Equal(4, catalog.History.Count);
	}

	/// <summary>
	/// Verifies that a removed item leaves the effective view and stays in the history, and that removing an item nobody added changes nothing.
	/// </summary>
	[Fact]
	public void Effective_AfterARemove_DropsTheItem_AndRemovingAnAbsentItemChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "frr", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Removed, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "never-added", FeatureAction.Removed, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["frr"], catalog.Effective.Select(static record => record.Key));
		Assert.Equal(4, catalog.History.Count);
	}

	/// <summary>
	/// Verifies that an update leaves the item in force as the record that put it there described it, with that record's action and owner, that the update is in the history, and that an update of an item nobody added does not make it effective.
	/// </summary>
	[Fact]
	public void Effective_AfterAnUpdate_KeepsTheActionAndOwnerOfTheRecordThatPutTheItemInForce_AndAnAbsentTargetStaysAbsent()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.GOVERNANCE, "first", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.GOVERNANCE, "second", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.GOVERNANCE, "first", FeatureAction.Updated, FeatureScope.Container, OWNER_B);
		_ = Record(builder, FeatureSeams.GOVERNANCE, "absent", FeatureAction.Updated, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["first", "second"], catalog.Effective.Select(static record => record.Key));
		Assert.Equal((FeatureAction.Added, OWNER_A), (catalog.Effective[0].Action, catalog.Effective[0].Owner));
		Assert.Equal((FeatureAction.Updated, OWNER_B), (catalog.History[2].Action, catalog.History[2].Owner));
		Assert.Equal(4, catalog.History.Count);
	}

	/// <summary>
	/// Verifies that an item added after it was removed is effective again, at the end.
	/// </summary>
	[Fact]
	public void Effective_AddAfterRemove_BringsTheItemBack()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "frr", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Removed, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["frr", "linux"], catalog.Effective.Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that a container-scope item is one item whichever builder recorded it, and that a domain-scope item of the same key in two domains is two items.
	/// </summary>
	[Fact]
	public void Effective_IdentityIgnoresTheDomainForContainerScope_AndKeepsItForDomainScope()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = Record(shared, FeatureSeams.GOVERNANCE, "audit", FeatureAction.Added, FeatureScope.Container);
		_ = Record(lab, FeatureSeams.GOVERNANCE, "audit", FeatureAction.Added, FeatureScope.Container);
		_ = Record(shared, FeatureSeams.TRANSCRIPT_SINK, "file", FeatureAction.Added, FeatureScope.Domain);
		_ = Record(lab, FeatureSeams.TRANSCRIPT_SINK, "file", FeatureAction.Added, FeatureScope.Domain);
		_ = Record(lab, FeatureSeams.TRANSCRIPT_SINK, "file", FeatureAction.Removed, FeatureScope.Domain);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[(FeatureSeams.GOVERNANCE, (string?)"lab"), (FeatureSeams.TRANSCRIPT_SINK, null)],
			catalog.Effective.Select(static record => (record.Seam, record.Domain)));
	}

	/// <summary>
	/// Verifies that a container-scope item and a domain-scope item of the same seam and key are two items.
	/// </summary>
	[Fact]
	public void Effective_TheScopeIsPartOfTheIdentity()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, FeatureSeams.HEALTH_CHECK, "feature", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.HEALTH_CHECK, "feature", FeatureAction.Added, FeatureScope.Domain);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal([FeatureScope.Container, FeatureScope.Domain], catalog.Effective.Select(static record => record.Scope));
	}

	/// <summary>
	/// Verifies that a seam nobody knows has no kind, and that its items are additive and identified by seam and key.
	/// </summary>
	[Fact]
	public void Effective_ForASeamNobodyKnows_IsAdditive()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Record(builder, "contoso-widgets", "one", FeatureAction.Selected, FeatureScope.Container);
		_ = Record(builder, "contoso-widgets", "two", FeatureAction.Selected, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(["one", "two"], catalog.Effective.Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that the catalog answers the kind of a well-known seam, ignoring the case of the id, nothing for a seam that is not well known, and refuses a blank or missing id.
	/// </summary>
	[Fact]
	public void KindOf_AnswersTheWellKnownSeamsOnly_AndRefusesABlankId()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Act and Assert
		Assert.Equal(SeamKind.ExclusivePerKey, catalog.KindOf(FeatureSeams.SESSION_PROTOCOL));
		Assert.Equal(SeamKind.Multi, catalog.KindOf("GOVERNANCE"));
		Assert.Null(catalog.KindOf("contoso-widgets"));
		Assert.Equal("seam", Assert.Throws<ArgumentNullException>(() => catalog.KindOf(null!)).ParamName);
		Assert.Equal("seam", Assert.Throws<ArgumentException>(() => catalog.KindOf(" ")).ParamName);
	}

	#endregion

	#region Lookup

	/// <summary>
	/// Verifies that a container-scope item is found for every domain, while a domain-scope item is found for its own domain only, and that the default domain is the one with no key.
	/// </summary>
	[Fact]
	public void Has_ContainerScopeMatchesEveryDomain_DomainScopeOnlyItsOwn()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");
		_ = shared.UseAcmeLeases();
		_ = lab.UseAcmeProtocol("ssh");
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, AcmeFeatureVerbs.LEASES_KEY));
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, AcmeFeatureVerbs.LEASES_KEY, "lab"));
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, AcmeFeatureVerbs.LEASES_KEY, "never-registered"));
		Assert.True(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh", "lab"));
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh"));
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "ssh", "other"));
		Assert.False(catalog.Has(FeatureSeams.SESSION_PROTOCOL, "telnet", "lab"));
	}

	/// <summary>
	/// Verifies that the seam and the key are compared ignoring case, and the domain is compared exactly, as service keys are.
	/// </summary>
	[Fact]
	public void Has_ComparesSeamAndKeyIgnoringCase_AndTheDomainExactly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Keyed(services, "Lab").UseAcmeProtocol("SSH");
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.True(catalog.Has("SESSION-PROTOCOL", "ssh", "Lab"));
		Assert.False(catalog.Has("session-protocol", "ssh", "lab"));
	}

	/// <summary>
	/// Verifies that an item that was removed is no longer found.
	/// </summary>
	[Fact]
	public void Has_AfterARemove_ReturnsFalse()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container);
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Removed, FeatureScope.Container);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.False(catalog.Has(FeatureSeams.DRIVER, "linux"));
	}

	/// <summary>
	/// Verifies the arguments of the lookup.
	/// </summary>
	[Fact]
	public void Has_WithABlankSeamOrKey_Throws()
	{
		// Arrange
		FeatureCatalog catalog = new(FeatureLog.For(new ServiceCollection()));

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => catalog.Has(null!, "key"));
		_ = Assert.Throws<ArgumentException>(() => catalog.Has(" ", "key"));
		_ = Assert.Throws<ArgumentNullException>(() => catalog.Has("seam", null!));
		_ = Assert.Throws<ArgumentException>(() => catalog.Has("seam", " "));
	}

	#endregion

	#region Findings and snapshots

	/// <summary>
	/// Verifies that the findings are listed in the order they were recorded, with severity, text, owner and domain, and do not change the effective view or the history.
	/// </summary>
	[Fact]
	public void Findings_ListEveryFindingInOrder_WithoutTouchingTheEffectiveView()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = Keyed(services, "lab");

		// Act
		_ = shared.RecordFinding(FeatureSeams.DRIVER, "linux", FeatureSeverity.Information, "First text.", OWNER_A);
		_ = lab.RecordFinding(FeatureSeams.DRIVER, "frr", FeatureSeverity.Problem, "Second text.", OWNER_B);
		FeatureCatalog catalog = AcmeFeatureVerbs.CatalogOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, "linux", null, FeatureSeverity.Information, "First text.", OWNER_A),
				new FeatureFinding(FeatureSeams.DRIVER, "frr", "lab", FeatureSeverity.Problem, "Second text.", OWNER_B),
			],
			catalog.Findings);
		Assert.Empty(catalog.Effective);
		Assert.Empty(catalog.History);
	}

	/// <summary>
	/// Verifies that the effective view is a snapshot: a list read earlier does not change when the log grows.
	/// </summary>
	[Fact]
	public void Effective_IsASnapshot_ThatLaterRecordsDoNotChange()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IReadOnlyList<FeatureRecord> before = catalog.Effective;

		// Act
		_ = Record(builder, FeatureSeams.DRIVER, "linux", FeatureAction.Removed, FeatureScope.Container);

		// Assert
		Assert.Single(before);
		Assert.Empty(catalog.Effective);
	}

	#endregion
}
