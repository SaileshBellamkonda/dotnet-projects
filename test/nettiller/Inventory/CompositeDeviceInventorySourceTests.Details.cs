// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The tests of the rules that show in a detailed listing: which entries stay apart, what is reported as a conflict, as skipped or as failed, and what a composite carries over from the listings of its sources.
/// </summary>
public sealed partial class CompositeDeviceInventorySourceTests
{
	private static readonly InventoryServerIdentity _serverA = new("netbox", new Uri("https://a.example/"));

	private static readonly InventoryServerIdentity _serverB = new("netbox", new Uri("https://b.example/"));

	private static StubDetailedInventorySource Server(string name, InventoryServerIdentity identity, params IReadOnlyList<DeviceInventoryEntry> entries) => new(name, entries) { ServerIdentity = identity };

	private static StubDetailedInventorySource Skipping(string name, params IReadOnlyList<SkippedDevice> skipped) => new(name) { Listing = new() { Entries = [], SkippedDevices = skipped } };

	private static SkippedDevice Skip(string source, string? name, string? key = null, SkippedDeviceReason reason = SkippedDeviceReason.MissingAddress) => new() { Source = source, Name = name, DeviceKey = key, Reason = reason };

	private static Task<InventoryListing> ListAsync(params IReadOnlyList<IDeviceInventorySource> sources) => Composite(InventorySourceFailureMode.Fail, sources).ListDetailedAsync(Ct);

	#region Construction

	/// <summary>
	/// Verifies that two sources with one name are refused, in a message that does not quote it.
	/// </summary>
	[Fact]
	public void Constructor_WithTwoSourcesOfOneName_Throws()
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>("sources", () => Composite(InventorySourceFailureMode.Fail, new StubInventorySource("cmdb"), new StubInventorySource("CMDB")));

		// Assert
		Assert.DoesNotContain("cmdb", failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that a composite of nothing, or of a missing source, is refused: it would answer an empty list that stands for no fleet at all.
	/// </summary>
	[Fact]
	public void Constructor_WithoutASource_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentException>("sources", () => Composite(InventorySourceFailureMode.Fail));
		_ = Assert.Throws<ArgumentException>("sources", () => Composite(InventorySourceFailureMode.Fail, new StubInventorySource("one"), null!));
	}

	/// <summary>
	/// Verifies that a composite reports no server of its own.
	/// </summary>
	[Fact]
	public void ServerIdentity_OfAComposite_IsNull() => Assert.Null(Composite(InventorySourceFailureMode.Fail, Server("one", _serverA)).ServerIdentity);

	#endregion

	#region Matching

	/// <summary>
	/// Verifies that two sources of one server that list one name each under two ids list two devices, of which the second cannot keep the name and is reported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfOneNameUnderTwoIdsOfOneServer_DoesNotMergeAndReportsTheSecond()
	{
		// Act
		InventoryListing listing = await ListAsync(
			Server("one", _serverA, Entry("sw-a", "192.0.2.1", "netbox:one:12")),
			Server("two", _serverA, Entry("sw-a", "192.0.2.2", "netbox:two:13")));

		// Assert
		Assert.Equal("192.0.2.1", Assert.Single(listing.Entries).Host);
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal(("two", "sw-a", "netbox:two:13", SkippedDeviceReason.DuplicateName), (skipped.Source, skipped.Name, skipped.DeviceKey, skipped.Reason));
		Assert.Empty(listing.MergeConflicts);
	}

	/// <summary>
	/// Verifies that one name in two servers of one kind is one device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfOneNameInTwoServers_Merges()
	{
		// Act
		InventoryListing listing = await ListAsync(
			Server("one", _serverA, Entry("sw-a", "192.0.2.1", "netbox:one:12")),
			Server("two", _serverB, Entry("SW-A", "192.0.2.1", "netbox:two:12")));

		// Assert
		Assert.Equal("netbox:one:12", Assert.Single(listing.Entries).DeviceKey);
		Assert.Empty(listing.SkippedDevices);
		Assert.Empty(listing.MergeConflicts);
	}

	/// <summary>
	/// Verifies that two entries of one source with one name stay two devices, so the second is reported: the source says they are two.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfOneNameTwiceInOneSource_KeepsTheFirstAndReportsTheOther()
	{
		// Act
		InventoryListing listing = await ListAsync(new StubInventorySource("file", Entry("sw-a", "192.0.2.1"), Entry("Sw-A", "192.0.2.2")));

		// Assert
		Assert.Equal("192.0.2.1", Assert.Single(listing.Entries).Host);
		Assert.Equal(SkippedDeviceReason.DuplicateName, Assert.Single(listing.SkippedDevices).Reason);
		Assert.Empty(listing.MergeConflicts);
	}

	/// <summary>
	/// Verifies that a source that repeats one name very often costs no more than its length: one entry is listed and every other one is reported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAVeryOftenRepeatedName_ListsOneAndReportsTheRest()
	{
		// Arrange
		StubInventorySource file = new("file", [.. Enumerable.Range(0, 50_000).Select(static number => Entry("sw-a", "192.0.2.1", $"cmdb:{number}"))]);

		// Act
		InventoryListing listing = await ListAsync(file);

		// Assert
		_ = Assert.Single(listing.Entries);
		Assert.Equal(49_999, listing.SkippedDevices.Count);
	}

	/// <summary>
	/// Verifies the case of a merge by key that takes a name a further entry of the same source holds: the merged device keeps the name, the further entry is reported, and the order inside the source changes nothing.
	/// </summary>
	/// <param name="keyedFirst">Whether the source lists the entry that matches by key before the one that holds the name.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ListDetailedAsync_WhenAMergeByKeyTakesTheNameOfAnotherEntry_ReportsThatEntry(bool keyedFirst)
	{
		// Arrange
		DeviceInventoryEntry renamed = Entry("edge-old", "192.0.2.1", "cmdb:1");
		DeviceInventoryEntry namesake = Entry("edge", "192.0.2.9", "cmdb:2");
		StubInventorySource second = keyedFirst ? new("second", renamed, namesake) : new("second", namesake, renamed);

		// Act
		InventoryListing listing = await ListAsync(new StubInventorySource("first", Entry("edge", "192.0.2.1", "cmdb:1")), second);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal(("edge", "cmdb:1", "192.0.2.1"), (entry.Name, entry.DeviceKey, entry.Host));
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal(("second", "cmdb:2", SkippedDeviceReason.DuplicateName), (skipped.Source, skipped.DeviceKey, skipped.Reason));
	}

	/// <summary>
	/// Verifies that a chain of a key and a name joins three entries into one device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfEntriesJoinedByAKeyAndAName_GivesOneDevice()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("a", "192.0.2.1")),
			new StubInventorySource("second", Entry("b", "192.0.2.1", "cmdb:1")),
			new StubInventorySource("third", Entry("a", "192.0.2.1", "cmdb:1")));

		// Assert
		Assert.Equal(("a", "cmdb:1"), (Assert.Single(listing.Entries).Name, listing.Entries[0].DeviceKey));
		Assert.Empty(listing.SkippedDevices);
	}

	/// <summary>
	/// Verifies that the name an entry had before it was merged by key still matches it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAnEntryWithTheOtherNameOfAMergedDevice_MergesIt()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("a", "192.0.2.1", "cmdb:1")),
			new StubInventorySource("second", Entry("b", "192.0.2.1", "cmdb:1")),
			new StubInventorySource("third", Entry("b", "192.0.2.1") with { DeviceType = "cisco_ios" }));

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal(("a", "cisco_ios"), (entry.Name, entry.DeviceType));
	}

	/// <summary>
	/// Verifies that a device whose first entry has no name is still found by the name a later entry of the same key gives it, so that the name cannot stand twice.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAKeyWhoseFirstEntryHasNoName_MatchesTheNameOfTheNext()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("", "192.0.2.1", "cmdb:1")),
			new StubInventorySource("second", Entry("sw-a", "192.0.2.1", "cmdb:1")),
			new StubInventorySource("third", Entry("sw-a", "192.0.2.1")));

		// Assert
		Assert.Equal("sw-a", Assert.Single(listing.Entries).Name);
	}

	/// <summary>
	/// Verifies that when two devices carry one further name, an entry of that name is merged into whichever of them can take it, not only into the first that carried it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAFurtherNameThatTwoDevicesCarry_MergesIntoTheOneThatCanTakeIt()
	{
		// Act: the device N and the device Q both carry the name N, and the first of them already holds an entry of the second source.
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("N", "192.0.2.1", "a"), Entry("Q", "192.0.2.1", "b")),
			new StubInventorySource("second", Entry("P", "192.0.2.1", "a"), Entry("N", "192.0.2.1", "c")),
			new StubInventorySource("third", Entry("N", "192.0.2.1", "b")));

		// Assert
		Assert.Equal(["N", "Q"], listing.Entries.Select(static entry => entry.Name));
		Assert.Empty(listing.SkippedDevices);
	}

	/// <summary>
	/// Verifies that a further name that very many devices carry costs no more than their number: without that, this listing needs thousands of millions of comparisons.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAFurtherNameThatVeryManyDevicesCarry_DoesNotCompareThemAllEachTime()
	{
		// Arrange
		const int count = 50_000;
		IEnumerable<int> numbers = Enumerable.Range(0, count);
		StubInventorySource first = new("first", [.. numbers.Select(static number => Entry($"sw-{number}", "192.0.2.1", $"cmdb:{number}"))]);
		StubInventorySource second = new("second", [.. numbers.Select(static number => Entry("shared", "192.0.2.1", $"cmdb:{number}")), .. numbers.Select(static number => Entry("shared", "192.0.2.1", $"other:{number}"))]);

		// Act: the bound is far above what the listing takes and far below what comparing every device with every entry takes.
		InventoryListing listing = await Task.Run(() => ListAsync(first, second), Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);

		// Assert
		Assert.Equal(count + 1, listing.Entries.Count);
		Assert.Equal(count - 1, listing.SkippedDevices.Count);
	}

	/// <summary>
	/// Verifies that a source that skipped a widely carried name very often costs no more than the two numbers together, not their product.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAWidelyCarriedNameThatIsSkippedVeryOften_LooksItUpOnce()
	{
		// Arrange: every device of the source carries the name "shared", and the source skipped as many devices of that name.
		const int count = 50_000;
		IEnumerable<int> numbers = Enumerable.Range(0, count);
		StubDetailedInventorySource one = new("one")
		{
			Listing = new()
			{
				Entries = [.. numbers.SelectMany(static number => new[] { Entry($"sw-{number}", "192.0.2.1", $"cmdb:{number}"), Entry("shared", "192.0.2.1", $"cmdb:{number}") })],
				SkippedDevices = [.. numbers.Select(static _ => Skip("one", "shared"))],
			},
		};

		// Act
		InventoryListing listing = await Task.Run(() => ListAsync(one), Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct);

		// Assert: a source does not take back its own report.
		Assert.Equal(count, listing.Entries.Count);
		Assert.Equal(count, listing.SkippedDevices.Count);
	}

	/// <summary>
	/// Verifies that a merge that gives a device the name of an earlier source does not leave two devices with that name: a listing has unique names.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenAMergeGivesADeviceAnEarlierName_ListsThatNameOnce()
	{
		// Act: the device of key K has no name in the first source. It is called A until the entries of key J join it, whose name B comes from an earlier source.
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("", "192.0.2.1", "K")),
			new StubInventorySource("second", Entry("B", "192.0.2.1", "J")),
			new StubInventorySource("third", Entry("A", "192.0.2.1", "K"), Entry("B", "192.0.2.1", "M")),
			new StubInventorySource("fourth", Entry("A", "192.0.2.1", "J")));

		// Assert
		Assert.Equal("B", Assert.Single(listing.Entries).Name);
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal(("third", "M", SkippedDeviceReason.DuplicateName), (skipped.Source, skipped.DeviceKey, skipped.Reason));
	}

	/// <summary>
	/// Verifies that the name a device had before such a merge is free again for another device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenAMergeGivesADeviceAnEarlierName_FreesTheNameItHad()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("", "192.0.2.1", "K")),
			new StubInventorySource("second", Entry("B", "192.0.2.1", "J")),
			new StubInventorySource("third", Entry("A", "192.0.2.1", "K"), Entry("A", "192.0.2.1", "M")),
			new StubInventorySource("fourth", Entry("A", "192.0.2.1", "J")));

		// Assert
		Assert.Equal(["B", "A"], listing.Entries.Select(static entry => entry.Name));
		Assert.Empty(listing.SkippedDevices);
	}

	/// <summary>
	/// Verifies that a merge that gives a device a name another device already has leaves one of them, the one of the earlier source, and reports the other.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenAMergeGivesADeviceATakenName_ReportsTheLaterDevice()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("", "192.0.2.1", "K")),
			new StubInventorySource("second", Entry("B", "192.0.2.1", "m"), Entry("B", "192.0.2.1", "J")),
			new StubInventorySource("third", Entry("A", "192.0.2.1", "J")),
			new StubInventorySource("fourth", Entry("A", "192.0.2.1", "K")));

		// Assert
		Assert.Equal(("B", "K"), (Assert.Single(listing.Entries).Name, listing.Entries[0].DeviceKey));
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal(("second", "m", SkippedDeviceReason.DuplicateName), (skipped.Source, skipped.DeviceKey, skipped.Reason));
	}

	/// <summary>
	/// Verifies that entries without a name are never taken for one another.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfEntriesWithoutAName_KeepsThemApart()
	{
		// Act
		InventoryListing listing = await ListAsync(new StubInventorySource("first", Entry("", "192.0.2.1")), new StubInventorySource("second", Entry("", "192.0.2.2")));

		// Assert
		Assert.Equal(2, listing.Entries.Count);
		Assert.Empty(listing.SkippedDevices);
	}

	#endregion

	#region Fields

	/// <summary>
	/// Verifies that every field of an entry can be filled by a later source. A new field of <see cref="DeviceInventoryEntry"/> shows up here, so that the merge is taught about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAnEntryThatOnlyNamesTheDevice_TakesEveryFieldFromALaterSource()
	{
		// Arrange
		DeviceInventoryEntry full = new() { Name = "sw-a", Host = "192.0.2.1", Port = 2222, DeviceType = "cisco_ios", CredentialDomain = "core", DeviceKey = "cmdb:1", EnterSequence = "cr", Attributes = new Dictionary<string, string> { ["site"] = "a" } };

		// Act
		InventoryListing listing = await ListAsync(new StubInventorySource("first", Entry("sw-a", "")), new StubInventorySource("second", full));

		// Assert
		Assert.Equal(full, Assert.Single(listing.Entries));
		Assert.Equal(
			["Attributes", "CredentialDomain", "DeviceKey", "DeviceType", "EnterSequence", "Host", "Name", "Port"],
			typeof(DeviceInventoryEntry).GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal));
		Assert.Empty(listing.MergeConflicts);
	}

	/// <summary>
	/// Verifies that an empty attribute value does not stand in the way of a later value.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAnEmptyAttributeValue_TakesTheValueOfALaterSource()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("sw-a", "192.0.2.1") with { Attributes = new Dictionary<string, string> { ["site"] = "", ["role"] = "" } }),
			new StubInventorySource("second", Entry("sw-a", "192.0.2.1") with { Attributes = new Dictionary<string, string> { ["site"] = "a" } }));

		// Assert
		IReadOnlyDictionary<string, string> attributes = Assert.Single(listing.Entries).Attributes;
		Assert.Equal("a", attributes["site"]);
		Assert.Equal("", attributes["role"]);
	}

	/// <summary>
	/// Verifies that a merged device stays within the attribute cap, and that the custom fields are dropped before the attributes that a report reads.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfMoreAttributesThanTheCap_DropsCustomFieldsFirst()
	{
		// Arrange
		static Dictionary<string, string> Custom(string prefix) => Enumerable.Range(0, 64).ToDictionary(number => $"custom.{prefix}{number:D2}", static _ => "x");

		Dictionary<string, string> second = Custom("b");
		second[DeviceInventoryAttributes.MODEL] = "C-48";

		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("sw-a", "192.0.2.1") with { Attributes = Custom("a") }),
			new StubInventorySource("second", Entry("sw-a", "192.0.2.1") with { Attributes = second }));

		// Assert
		IReadOnlyDictionary<string, string> attributes = Assert.Single(listing.Entries).Attributes;
		Assert.Equal(64, attributes.Count);
		Assert.Equal("C-48", attributes[DeviceInventoryAttributes.MODEL]);
		Assert.Equal(63, attributes.Keys.Count(static name => name.StartsWith("custom.a", StringComparison.Ordinal)));
		Assert.False(attributes.ContainsKey("custom.a63"));
	}

	/// <summary>
	/// Verifies that an entry that was merged with no other is passed on as its source gave it, also above the cap: the seam of a source states no limit, and the file source of NetTiller.Core has none.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAnUnmergedEntryAboveTheCap_KeepsEveryAttribute()
	{
		// Arrange
		DeviceInventoryEntry entry = Entry("sw-a", "192.0.2.1") with { Attributes = Enumerable.Range(0, 70).ToDictionary(static number => $"custom.{number}", static _ => "x") };

		// Act
		InventoryListing listing = await ListAsync(new StubInventorySource("first", entry), new StubInventorySource("second", Entry("sw-b", "192.0.2.2")));

		// Assert
		Assert.Equal(70, listing.Entries[0].Attributes.Count);
	}

	/// <summary>
	/// Verifies that a merge of two hosts is recorded, and that another spelling of one host is not a conflict.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAMergeOfTwoHosts_RecordsAConflict()
	{
		// Act
		InventoryListing listing = await ListAsync(
			new StubInventorySource("first", Entry("sw-a", "sw-a.example"), Entry("sw-b", "192.0.2.2")),
			new StubInventorySource("second", Entry("sw-a", "SW-A.example"), Entry("sw-b", "192.0.2.9")));

		// Assert
		Assert.Equal(new InventoryMergeConflict("sw-b", "first", "192.0.2.2", "second", "192.0.2.9"), Assert.Single(listing.MergeConflicts));
	}

	#endregion

	#region Skipped devices

	/// <summary>
	/// Verifies that a device one source skipped and another lists, under the same name or the same key, is not reported as skipped, and that the others are.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfADeviceSkippedByOneSourceAndListedByAnother_DoesNotReportIt()
	{
		// Act
		InventoryListing listing = await ListAsync(
			Skipping("first", Skip("first", "SW-A"), Skip("first", "renamed", "cmdb:2"), Skip("first", "sw-c"), Skip("first", null, reason: SkippedDeviceReason.Unreadable)),
			new StubInventorySource("second", Entry("sw-a", "192.0.2.1"), Entry("sw-b", "192.0.2.2", "cmdb:2")));

		// Assert
		Assert.Equal(["sw-c", null], listing.SkippedDevices.Select(static device => device.Name));
	}

	/// <summary>
	/// Verifies that a source does not take back its own report of a skipped device by listing another device of that name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfADeviceSkippedByTheSourceThatListsTheName_ReportsIt()
	{
		// Arrange
		StubDetailedInventorySource one = new("one") { Listing = new() { Entries = [Entry("sw-a", "192.0.2.1")], SkippedDevices = [Skip("one", "sw-a")] } };

		// Act
		InventoryListing listing = await ListAsync(one);

		// Assert
		_ = Assert.Single(listing.SkippedDevices);
	}

	/// <summary>
	/// Verifies that a name another source of the same server lists does not hide a skipped device, because they may be two devices.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfASkippedNameThatTheSameServerListsElsewhere_ReportsIt()
	{
		// Arrange
		StubDetailedInventorySource one = new("one") { ServerIdentity = _serverA, Listing = new() { Entries = [], SkippedDevices = [Skip("one", "sw-a", "netbox:one:5")] } };

		// Act
		InventoryListing listing = await ListAsync(one, Server("two", _serverA, Entry("sw-a", "192.0.2.1", "netbox:two:9")));

		// Assert
		Assert.Equal("netbox:one:5", Assert.Single(listing.SkippedDevices).DeviceKey);
	}

	#endregion

	#region What the sources report

	/// <summary>
	/// Verifies that the conflicts, failed sources, server filters and staleness of the listings of the sources are part of the listing of the composite.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfListingsWithDetails_CarriesThemOver()
	{
		// Arrange
		StubDetailedInventorySource inner = new("inner")
		{
			Listing = new()
			{
				Entries = [],
				MergeConflicts = [new("x", "a", "h1", "b", "h2")],
				FailedSources = [new("lost")],
				ServerFilters = [new("inner", "site", "berlin")],
				IsStale = true,
			},
		};

		// Act
		InventoryListing listing = await ListAsync(inner, new StubInventorySource("plain", Entry("sw-a", "192.0.2.1")));

		// Assert
		Assert.Equal(new InventoryMergeConflict("x", "a", "h1", "b", "h2"), Assert.Single(listing.MergeConflicts));
		Assert.Equal(new FailedInventorySource("lost"), Assert.Single(listing.FailedSources));
		Assert.Equal(new InventoryServerFilter("inner", "site", "berlin"), Assert.Single(listing.ServerFilters));
		Assert.True(listing.IsStale);
		_ = Assert.Single(listing.Entries);
	}

	#endregion

	#region Failures

	/// <summary>
	/// Gets the names of the scenarios that every inventory source has to pass.
	/// </summary>
	/// <value>The names.</value>
	public static TheoryData<string> SourceScenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that a composite is an inventory source like any other: unique names, the same listing for every caller, cancellation and failure before the first entry.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(SourceScenarios))]
	public async Task SourceScenario_OnAComposite_Passes(string scenario)
	{
		// Arrange
		await using CompositeHarness harness = new();

		// Act and Assert
		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that a cancellation is observed between two entries too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenCancelledAfterTheFirstEntry_Throws()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		CompositeDeviceInventorySource composite = Composite(InventorySourceFailureMode.Fail, new StubInventorySource("one", Entry("sw-a", "192.0.2.1"), Entry("sw-b", "192.0.2.2")));
		await using IAsyncEnumerator<DeviceInventoryEntry> entries = composite.ListAsync(cancellation.Token).GetAsyncEnumerator(Ct);
		Assert.True(await entries.MoveNextAsync());

		// Act
		await cancellation.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await entries.MoveNextAsync());
	}

	/// <summary>
	/// Verifies that a skipped source is named in the listing and in one warning that holds neither the text of its failure nor the exception.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenASourceIsSkipped_NamesItAndLogsItsNameOnly()
	{
		// Arrange
		ListLogger<CompositeDeviceInventorySource> logger = new();
		StubDetailedInventorySource broken = new("broken") { Failure = new InvalidOperationException("secret text of the failure") };
		CompositeDeviceInventorySource composite = new("all", [broken, new StubInventorySource("good", Entry("sw-a", "192.0.2.1"))], new CompositeInventoryOptions { OnSourceFailure = InventorySourceFailureMode.Skip }, logger);

		// Act
		InventoryListing listing = await composite.ListDetailedAsync(Ct);

		// Assert
		Assert.Equal(new FailedInventorySource("broken"), Assert.Single(listing.FailedSources));
		(LogLevel level, int id, string text, Exception? exception) = Assert.Single(logger.Entries);
		Assert.Equal((LogLevel.Warning, 15000), (level, id));
		Assert.Contains("broken", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
		Assert.Null(exception);
	}

	/// <summary>
	/// Verifies that with <see cref="InventorySourceFailureMode.Fail"/> the failure of a source reaches the caller as it is, so that a caller can act on its type.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenASourceFailsAndTheModeIsFail_ThrowsItsException()
	{
		// Arrange
		InvalidDataException cause = new("fixed text");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ListAsync(new StubDetailedInventorySource("broken") { Failure = cause }));

		// Assert
		Assert.Same(cause, failure);
	}

	/// <summary>
	/// Verifies that when every source fails the listing fails with fixed text, and that the causes can still be read from it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenEverySourceFailsAndTheModeIsSkip_KeepsTheCauses()
	{
		// Arrange
		InvalidDataException first = new("one");
		UnauthorizedAccessException second = new("two");
		CompositeDeviceInventorySource composite = Composite(InventorySourceFailureMode.Skip, new StubDetailedInventorySource("a") { Failure = first }, new StubDetailedInventorySource("b") { Failure = second });

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => composite.ListDetailedAsync(Ct));

		// Assert
		Assert.Equal("No source of the composite inventory source could list.", failure.Message);
		Assert.Equal([first, second], Assert.IsType<AggregateException>(failure.InnerException).InnerExceptions);
	}

	/// <summary>
	/// Verifies that a source that gives up on its own, by a timeout for example, is a failed source like any other.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenASourceTimesOutAndTheModeIsSkip_SkipsIt()
	{
		// Arrange
		StubDetailedInventorySource slow = new("slow") { Failure = new TaskCanceledException() };
		CompositeDeviceInventorySource composite = Composite(InventorySourceFailureMode.Skip, slow, new StubInventorySource("good"));

		// Act
		InventoryListing listing = await composite.ListDetailedAsync(Ct);

		// Assert
		Assert.Equal("slow", Assert.Single(listing.FailedSources).Source);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is not taken for the failure of a source.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenTheCallerCancels_Throws()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		ListLogger<CompositeDeviceInventorySource> logger = new();
		StubInventorySource held = new("held") { Gate = new TaskCompletionSource().Task };
		CompositeDeviceInventorySource composite = new("all", [held, new StubInventorySource("good")], new CompositeInventoryOptions { OnSourceFailure = InventorySourceFailureMode.Skip }, logger);
		Task<InventoryListing> listing = composite.ListDetailedAsync(cancellation.Token);

		// Act
		await cancellation.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listing);
		Assert.Empty(logger.Entries);
	}

	#endregion

	private sealed class CompositeHarness : IDeviceInventorySourceContractHarness
	{
		private static readonly DeviceInventoryEntry _first = Entry("sw-a", "192.0.2.1", "cmdb:1");

		private static readonly DeviceInventoryEntry _second = Entry("sw-b", "192.0.2.2");

		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; } = Composite(InventorySourceFailureMode.Fail, new StubInventorySource("one", _first), new StubInventorySource("two", _second));

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = [_first, _second];

		public IReadOnlyList<string> Sensitive { get; } = ["sw-a", "192.0.2.1"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(Composite(InventorySourceFailureMode.Skip, new StubInventorySource("one") { Fails = true }));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
