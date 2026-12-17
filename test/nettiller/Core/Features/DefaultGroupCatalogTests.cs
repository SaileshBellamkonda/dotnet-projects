// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the feature catalog of a collection that only <c>AddNetTiller</c> was called for: it lists every default group of NetTiller.Core, and nothing that a host has to opt into.
/// </summary>
/// <remarks>
/// <para>
/// The catalog is compared as a whole, with the seam, key, action, scope, domain and owner of each record, so a default group that stops recording itself, a group that is added without a record, and a feature that becomes a default
/// without being asked for, each fail a test here. A group that registers a service of the library and records nothing, the fleet runner, is named on its own, so that it is a choice made here and not a group that was left out.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultGroupCatalogTests
{
	private const string LAB = "lab";

	private static readonly FeatureRecord _detector = new(FeatureSeams.DEVICE_TYPE_DETECTOR, "SignatureDeviceTypeDetector", FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE);

	private static readonly FeatureRecord _lease = new(FeatureSeams.LEASE_COORDINATOR, "InProcessDeviceLeaseCoordinator", FeatureAction.Selected, FeatureScope.Container, null, FeatureOwners.CORE);

	private static readonly FeatureRecord _fileSink = new(FeatureSeams.TRANSCRIPT_SINK, "file-transcript-sink", FeatureAction.Added, FeatureScope.Domain, null, FeatureOwners.CORE);

	private static readonly FeatureRecord _volatileRules = new(FeatureSeams.CONFIG_RULE, "built-in.volatile-line", FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE);

	private static readonly FeatureRecord _redactionRules = new(FeatureSeams.CONFIG_RULE, "built-in.redaction", FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE);

	// The groups of NetTiller.Core that register a service and record nothing: the catalog lists what the verbs record, and a runner is a service of the library, not an item of a seam. A group that is added to DefaultGroups.Core has to be
	// named here or in the dictionary below.
	private static readonly string[] _unlisted = [DefaultGroups.FLEET_RUNNER];

	// The record that each default group of NetTiller.Core is listed under, by the name of the group. A group that is added to DefaultGroups.Core has to be named here, and so has to say what it is listed as, unless it is one of the groups above.
	private static readonly Dictionary<string, FeatureRecord> _listedAs = new(StringComparer.Ordinal)
	{
		[DefaultGroups.SIGNATURE_DETECTOR] = _detector,
		[DefaultGroups.IN_PROCESS_LEASES] = _lease,
		[DefaultGroups.FILE_TRANSCRIPT_SINK] = _fileSink,
		[ConfigDefaultGroups.BUILT_IN_VOLATILE_LINE_RULES] = _volatileRules,
		[ConfigDefaultGroups.BUILT_IN_REDACTION_RULES] = _redactionRules,
	};

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "ops";
		options.Password = "pw";
		options.Port = 22;
	}

	private static FeatureCatalog CatalogOf(IServiceCollection services) => services.BuildServiceProvider().GetRequiredService<FeatureCatalog>();

	/// <summary>
	/// Verifies that the catalog of a collection that only <c>AddNetTiller</c> was called for lists the five default groups that record themselves and nothing else, each under the owner of NetTiller.Core, in the order the groups are applied.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsEveryDefaultGroupAndNothingElse()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain);

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([_detector, _lease, _fileSink, _volatileRules, _redactionRules], catalog.Effective);
		Assert.Equal(catalog.Effective, catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that each default group of NetTiller.Core that records itself is listed in the catalog, by the name that the group has in the default set, so that a group that does not record itself is found by name.
	/// </summary>
	/// <param name="group">The name of a default group.</param>
	[Theory]
	[MemberData(nameof(GroupNames))]
	public void AddNetTiller_OnAnEmptyCollection_ListsEachGroupOfTheDefaultSet(string group)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain);

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(_listedAs.TryGetValue(group, out FeatureRecord expected), "A default group has to be named in this test with the record it is listed as.");
		Assert.Contains(expected, catalog.Effective);
		Assert.True(catalog.Has(expected.Seam, expected.Key, expected.Domain));
	}

	/// <summary>
	/// Verifies that the default set and this test agree on the groups: every group of the set is expected here, and every group expected here is in the set, so the catalog lists every default group and no group can be left out unseen.
	/// </summary>
	[Fact]
	public void DefaultGroups_Core_AreExactlyTheGroupsThatAreExpectedToBeListed()
	{
		// Arrange
		string[] groups = [.. DefaultGroups.Core.Select(static group => group.Name)];

		// Act
		string[] expected = [.. _listedAs.Keys, .. _unlisted];

		// Assert
		Assert.Equal(expected.Order(StringComparer.Ordinal), groups.Order(StringComparer.Ordinal));
		Assert.Equal(groups.Length, _listedAs.Values.Distinct().Count() + _unlisted.Length);
	}

	/// <summary>
	/// Verifies that the file transcript sink, the one default group of a credential domain, is listed for each service key that <c>AddNetTiller</c> is called with, and that the groups of the container are listed once.
	/// </summary>
	[Fact]
	public void AddNetTiller_ForTheDefaultDomainAndAKey_ListsTheFileTranscriptSinkOfEachDomainOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain);
		_ = services.AddNetTiller(Domain, LAB);
		_ = services.AddNetTiller(Domain);

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([_detector, _lease, _fileSink, _volatileRules, _redactionRules, _fileSink with { Domain = LAB }], catalog.Effective);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that the features a host has to ask for are not in the catalog of a plain <c>AddNetTiller</c>: the health checks, the file inventory, the governance filters, the state sources, the drivers and the template engines.
	/// </summary>
	/// <param name="seam">The id of a seam that holds opt-in features.</param>
	[Theory]
	[InlineData(FeatureSeams.HEALTH_CHECK)]
	[InlineData(FeatureSeams.INVENTORY_SOURCE)]
	[InlineData(FeatureSeams.STATE_SOURCE)]
	[InlineData(FeatureSeams.GOVERNANCE)]
	[InlineData(FeatureSeams.DRIVER)]
	[InlineData(FeatureSeams.PLATFORM_DATA)]
	[InlineData(FeatureSeams.SESSION_PROTOCOL)]
	public void AddNetTiller_OnAnEmptyCollection_ListsNothingOnASeamOfTheOptInFeatures(string seam)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain);

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.DoesNotContain(catalog.History, record => record.Seam == seam);
	}

	/// <summary>
	/// Verifies that the catalog follows <c>RemoveDefaults</c>: the groups that it removed are gone from the view and removed in the history, and the exclusive defaults and the redaction rules are still listed.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheDefaults_LeavesOnlyTheGroupsItDoesNotRemoveInTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).RemoveDefaults();

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([_detector, _lease, _redactionRules], catalog.Effective);
		Assert.Equal([_fileSink with { Action = FeatureAction.Removed }, _volatileRules with { Action = FeatureAction.Removed }], catalog.History.Where(static record => record.Action == FeatureAction.Removed));
	}

	/// <summary>
	/// Verifies that a group the host put back with its own verb is listed again, so the catalog says what is in force and not what the first call applied.
	/// </summary>
	[Fact]
	public void AddFileTranscriptSink_AfterRemoveDefaults_ListsTheGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).RemoveDefaults().ConfigureObservability(static scope => scope.AddFileTranscriptSink());

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([_detector, _lease, _redactionRules, _fileSink], catalog.Effective);
	}

	/// <summary>Gets the names of the groups of the default set that record themselves, as theory data.</summary>
	/// <returns>One row for each group.</returns>
	public static TheoryData<string> GroupNames() => [.. DefaultGroups.Core.Select(static group => group.Name).Except(_unlisted, StringComparer.Ordinal)];
}
