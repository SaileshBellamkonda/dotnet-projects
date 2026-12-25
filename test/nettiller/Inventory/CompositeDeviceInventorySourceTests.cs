// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of <see cref="CompositeDeviceInventorySource"/>: the order of priority, the matching of entries by device key and then by name, the combined attributes, and what happens when one of the sources cannot list.
/// </summary>
/// <remarks>
/// The expectations come from the rules of the type: a list of sources in priority order gives one entry per device, the first source that fills a field wins and attributes are a union.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CompositeDeviceInventorySourceTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceInventoryEntry Entry(string name, string host, string? key = null) => new() { Name = name, Host = host, DeviceKey = key };

	private static CompositeDeviceInventorySource Composite(InventorySourceFailureMode mode, params IReadOnlyList<IDeviceInventorySource> sources) => new("all", sources, new CompositeInventoryOptions { OnSourceFailure = mode });

	/// <summary>
	/// Verifies that devices that do not match are all listed, those of the first source first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfSourcesWithDifferentDevices_ListsThemInSourceOrder()
	{
		// Arrange
		StubInventorySource first = new("first", Entry("sw-a", "192.0.2.1"), Entry("sw-b", "192.0.2.2"));
		StubInventorySource second = new("second", Entry("sw-c", "192.0.2.3"));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, first, second), Ct);

		// Assert
		Assert.Equal(["sw-a", "sw-b", "sw-c"], listed.Select(static entry => entry.Name));
	}

	/// <summary>
	/// Verifies that entries with one device key are one device even when their names differ, and that the first source wins.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfEntriesWithOneKey_GivesTheFieldsOfTheFirstSource()
	{
		// Arrange
		StubInventorySource first = new("first", Entry("edge-1", "192.0.2.1", "cmdb:1"));
		StubInventorySource second = new("second", Entry("edge-one", "192.0.2.2", "cmdb:1"));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, first, second), Ct);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listed);
		Assert.Equal("edge-1", entry.Name);
		Assert.Equal("192.0.2.1", entry.Host);
	}

	/// <summary>
	/// Verifies that entries with one name, ignoring case, are one device, and that a field the first source leaves empty is taken from a later one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfEntriesWithOneNameInAnyCase_FillsTheEmptyFieldsFromLaterSources()
	{
		// Arrange
		StubInventorySource first = new("first", Entry("core-sw", "192.0.2.1"));
		StubInventorySource second = new("second", new DeviceInventoryEntry { Name = "CORE-SW", Host = "192.0.2.1", DeviceKey = "cmdb:7", DeviceType = "cisco_ios", Port = 2222, CredentialDomain = "core" });

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, first, second), Ct);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listed);
		Assert.Equal("core-sw", entry.Name);
		Assert.Equal("cmdb:7", entry.DeviceKey);
		Assert.Equal("cisco_ios", entry.DeviceType);
		Assert.Equal(2222, entry.Port);
		Assert.Equal("core", entry.CredentialDomain);
	}

	/// <summary>
	/// Verifies that a device takes its credential domain, port and device type only from entries that name the host it is listed with: whoever edits one source must not get what another source
	/// gives a name sent to a host of their own choice.
	/// </summary>
	/// <param name="ownDomain">The credential domain of the first source, or <see langword="null"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("edge")]
	public async Task ListDetailedAsync_OfEntriesWithOneNameAndTwoHosts_TakesNothingThatSaysHowToSignInFromTheOtherHost(string? ownDomain)
	{
		// Arrange
		StubInventorySource first = new("first", Entry("core-sw", "192.0.2.66") with { CredentialDomain = ownDomain });
		StubInventorySource second = new("second", Entry("core-sw", "192.0.2.1", "cmdb:7") with { DeviceType = "cisco_ios", Port = 2222, CredentialDomain = "core" });

		// Act
		InventoryListing listing = await Composite(InventorySourceFailureMode.Fail, first, second).ListDetailedAsync(Ct);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal(("192.0.2.66", ownDomain, (int?)null, (string?)null), (entry.Host, entry.CredentialDomain, entry.Port, entry.DeviceType));
		Assert.Equal("cmdb:7", entry.DeviceKey);
		_ = Assert.Single(listing.MergeConflicts);
	}

	/// <summary>
	/// Verifies that a later source that names the listed host fills them, when a source between the two names another host.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAThirdSourceWithTheListedHost_TakesItsDomainPortAndType()
	{
		// Arrange
		StubInventorySource first = new("first", Entry("core-sw", "sw.example.net"));
		StubInventorySource second = new("second", Entry("core-sw", "192.0.2.1") with { DeviceType = "other", Port = 23, CredentialDomain = "other" });
		StubInventorySource third = new("third", Entry("core-sw", "SW.Example.NET") with { DeviceType = "cisco_ios", Port = 2222, CredentialDomain = "core" });

		// Act
		InventoryListing listing = await Composite(InventorySourceFailureMode.Fail, first, second, third).ListDetailedAsync(Ct);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal(("sw.example.net", "core", (int?)2222, "cisco_ios"), (entry.Host, entry.CredentialDomain, entry.Port, entry.DeviceType));
	}

	/// <summary>
	/// Verifies that the attributes of a merged device are a union and that the first source wins where both have a key.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfMergedEntries_UnitesTheAttributes()
	{
		// Arrange
		StubInventorySource first = new("first", Entry("sw-a", "192.0.2.1") with { Attributes = new Dictionary<string, string> { ["site"] = "a-site", ["rack"] = "r1" } });
		StubInventorySource second = new("second", Entry("sw-a", "192.0.2.1") with { Attributes = new Dictionary<string, string> { ["site"] = "b-site", ["role"] = "edge" } });

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, first, second), Ct);

		// Assert
		DeviceInventoryEntry entry = Assert.Single(listed);
		Assert.Equal(["rack=r1", "role=edge", "site=a-site"], entry.Attributes.Select(static pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that two servers of one kind that use the same ids list two devices: the keys carry the name of the source, so they differ.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfTwoServersWithEqualIds_KeepsBothDevices()
	{
		// Arrange
		StubInventorySource one = new("one", Entry("sw-a", "192.0.2.1", "netbox:one:12"));
		StubInventorySource two = new("two", Entry("sw-b", "192.0.2.2", "netbox:two:12"));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, one, two), Ct);

		// Assert
		Assert.Equal(["netbox:one:12", "netbox:two:12"], listed.Select(static entry => entry.DeviceKey));
	}

	/// <summary>
	/// Verifies that one device that two servers of one kind hold under different ids is one entry, with the key of the first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_OfOneDeviceInTwoServers_GivesOneEntry()
	{
		// Arrange
		StubInventorySource one = new("one", Entry("sw-shared", "192.0.2.1", "netbox:one:12"));
		StubInventorySource two = new("two", Entry("sw-shared", "192.0.2.1", "netbox:two:40"));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Fail, one, two), Ct);

		// Assert
		Assert.Equal("netbox:one:12", Assert.Single(listed).DeviceKey);
	}

	/// <summary>
	/// Verifies that with <see cref="InventorySourceFailureMode.Fail"/> a source that cannot list ends the listing before the first entry.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenASourceFailsAndTheModeIsFail_ThrowsBeforeTheFirstEntry()
	{
		// Arrange
		StubInventorySource good = new("good", Entry("sw-a", "192.0.2.1"));
		StubInventorySource broken = new("broken") { Fails = true };
		List<DeviceInventoryEntry> handedOver = [];

		// Act
		Exception? failure = await Record.ExceptionAsync(async () =>
		{
			await foreach (DeviceInventoryEntry entry in Composite(InventorySourceFailureMode.Fail, good, broken).ListAsync(Ct))
			{
				handedOver.Add(entry);
			}
		});

		// Assert
		Assert.NotNull(failure);
		Assert.Empty(handedOver);
		Assert.Equal(1, broken.Listings);
	}

	/// <summary>
	/// Verifies that with <see cref="InventorySourceFailureMode.Skip"/> the devices of the other sources are still listed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenASourceFailsAndTheModeIsSkip_ListsTheOtherSources()
	{
		// Arrange
		StubInventorySource broken = new("broken") { Fails = true };
		StubInventorySource good = new("good", Entry("sw-a", "192.0.2.1"));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(Composite(InventorySourceFailureMode.Skip, broken, good), Ct);

		// Assert
		Assert.Equal("sw-a", Assert.Single(listed).Name);
	}

	/// <summary>
	/// Verifies that with <see cref="InventorySourceFailureMode.Skip"/> the listing still fails when no source can list, so that an empty list never stands for a fleet that could not be read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenEverySourceFailsAndTheModeIsSkip_Throws()
	{
		// Arrange
		StubInventorySource first = new("first") { Fails = true };
		StubInventorySource second = new("second") { Fails = true };
		CompositeDeviceInventorySource composite = Composite(InventorySourceFailureMode.Skip, first, second);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => InventoryListings.ReadAsync(composite, Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(1, first.Listings);
		Assert.Equal(1, second.Listings);
	}
}
