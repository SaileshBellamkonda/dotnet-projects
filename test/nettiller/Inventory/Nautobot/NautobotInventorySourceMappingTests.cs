// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// How a device of Nautobot becomes an inventory entry, over the recorded pages. The expected values come from the fixtures; which device is skipped and why is in
/// the Skipped part of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NautobotInventorySourceMappingTests : IDisposable
{
	private readonly StubNautobotServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ListDetailedAsync_Pages_GivesAnEntryForEachActiveDeviceWithAnAddress()
	{
		InventoryListing listing = await ListAsync();

		Assert.Equal(NautobotTestData.ListedEntries(), listing.Entries);
	}

	[Fact]
	public async Task ListAsync_GivesTheEntriesOfTheDetailedListing()
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(), _server);
		List<DeviceInventoryEntry> entries = [];

		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			entries.Add(entry);
		}

		Assert.Equal(NautobotTestData.ListedEntries(), entries);
		Assert.Equal("nautobot", source.Name);
		Assert.Equal("nautobot", source.ServerIdentity?.Kind);
	}

	/// <summary>A device of depth 1 names no manufacturer, so the device types are read once for the whole listing.</summary>
	[Fact]
	public async Task ListDetailedAsync_Manufacturers_ComeFromOneReadOfTheDeviceTypes()
	{
		_ = await ListAsync();

		Uri request = Assert.Single(_server.Requests, static request => request.AbsolutePath == "/api/dcim/device-types/");
		Assert.Contains("depth=1", request.Query, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ListDetailedAsync_DeviceTypesThatCannotBeRead_FailsTheListing()
	{
		_server.DeviceTypes = static () => StubNautobotServer.Json("{}", System.Net.HttpStatusCode.InternalServerError);

		await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());
	}

	/// <summary>A device type can be added between the two reads. The device is listed with what it says itself.</summary>
	[Fact]
	public async Task ListDetailedAsync_DeviceTypeThatIsNotListed_KeepsTheDeviceWithoutAManufacturer()
	{
		_server.DeviceTypes = static () => StubNautobotServer.Json("{\"count\":0,\"next\":null,\"previous\":null,\"results\":[]}");
		_server.Holds(NautobotTestData.Device(1, "core"));

		InventoryListing listing = await ListAsync();

		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal("ISR4331", entry.Attributes[DeviceInventoryAttributes.MODEL]);
		Assert.False(entry.Attributes.ContainsKey(DeviceInventoryAttributes.MANUFACTURER));
	}

	[Theory]
	[InlineData(InventoryHostSource.PrimaryIPv6, new[] { "edge-router-1=2001:db8::1", "v6-only-switch=2001:db8::4" })]
	[InlineData(InventoryHostSource.Name, new[] { "edge-router-1=edge-router-1", "access-switch-1=access-switch-1", "v6-only-switch=v6-only-switch", "no-address-switch=no-address-switch" })]
	public async Task ListDetailedAsync_HostSource_DecidesWhatTheHostIs(InventoryHostSource hostSource, string[] expected)
	{
		InventoryListing listing = await ListAsync(options => options.HostSource = hostSource);

		Assert.Equal(expected, listing.Entries.Select(entry => entry.Name + "=" + entry.Host));
	}

	/// <summary>The map of the host comes first, then the Netmiko driver that the server derives, then the network driver as it stands.</summary>
	[Theory]
	[InlineData("Cisco IOS XE", "cisco_ios", "cisco_ios", "cisco_xe")]
	[InlineData("cisco ios xe", "", null, "cisco_xe")]
	[InlineData("Other OS", "nokia_os", "nokia_sros", "nokia_sros")]
	[InlineData("Other OS", "linux", null, "linux")]
	[InlineData("Other OS", "", null, null)]
	public async Task ListDetailedAsync_DeviceType_ComesFromTheMapThenTheDriversOfThePlatform(string platform, string networkDriver, string? netmiko, string? expected)
	{
		_server.Holds(NautobotTestData.Device(1, "core", platform: NautobotTestData.Platform(platform, networkDriver, netmiko)));

		InventoryListing listing = await ListAsync();

		Assert.Equal(expected, Assert.Single(listing.Entries).DeviceType);
	}

	/// <summary>An unmapped platform keeps the device, because a report has to count it, and is said once in the log.</summary>
	[Fact]
	public async Task ListDetailedAsync_PlatformWithoutADeviceType_KeepsTheDeviceAndLogsOnce()
	{
		ListLogger<NautobotInventorySource> logger = new();
		_server.Holds(
			NautobotTestData.Device(1, "a", platform: NautobotTestData.Platform("Other OS")),
			NautobotTestData.Device(2, "b", platform: NautobotTestData.Platform("Other OS")),
			NautobotTestData.Device(3, "c", platform: "null"));

		InventoryListing listing = await ListAsync(logger: logger);

		Assert.Equal([null, null, null], listing.Entries.Select(entry => entry.DeviceType));
		Assert.Equal("Other OS", listing.Entries[0].Attributes[DeviceInventoryAttributes.PLATFORM]);
		Assert.Single(logger.Entries, entry => entry.Id.Id is >= 15200 and <= 15299);
	}

	[Fact]
	public async Task ListDetailedAsync_CustomFields_GiveTheIncludedAttributesAndThePort()
	{
		InventoryListing listing = await ListAsync(options =>
		{
			options.IncludedCustomFields.Add("owner_team");
			options.IncludedCustomFields.Add("services");
			options.PortCustomField = "ssh_port";
		});

		DeviceInventoryEntry first = listing.Entries[0];
		Assert.Equal(2222, first.Port);
		Assert.Equal("netops", first.Attributes[DeviceInventoryAttributes.CUSTOM_PREFIX + "owner_team"]);
		Assert.Equal("bgp,ospf", first.Attributes[DeviceInventoryAttributes.CUSTOM_PREFIX + "services"]);
		Assert.DoesNotContain(first.Attributes.Keys, key => key == DeviceInventoryAttributes.CUSTOM_PREFIX + "credential_zone");
		DeviceInventoryEntry second = listing.Entries[1];
		Assert.Null(second.Port);
		Assert.DoesNotContain(second.Attributes.Keys, key => key.StartsWith(DeviceInventoryAttributes.CUSTOM_PREFIX, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ListDetailedAsync_NoCredentialDomainMap_GivesNoCredentialDomain()
	{
		InventoryListing listing = await ListAsync(options => options.IncludedCustomFields.Add("credential_zone"));

		Assert.All(listing.Entries, entry => Assert.Null(entry.CredentialDomain));
		Assert.Equal("dmz", listing.Entries[0].Attributes[DeviceInventoryAttributes.CUSTOM_PREFIX + "credential_zone"]);
	}

	/// <summary>Two servers can hold equal ids, one restored from the other, so the name of the source is part of the key.</summary>
	[Fact]
	public async Task ListDetailedAsync_TwoSourcesOfDifferentNames_GiveDifferentKeys()
	{
		InventoryListing east = await ListAsync(options => options.Name = "east");
		InventoryListing west = await ListAsync(options => options.Name = "west");

		Assert.Equal(["nautobot:east:" + NautobotTestData.Id(1), "nautobot:east:" + NautobotTestData.Id(2)], east.Entries.Select(entry => entry.DeviceKey));
		Assert.Equal(["nautobot:west:" + NautobotTestData.Id(1), "nautobot:west:" + NautobotTestData.Id(2)], west.Entries.Select(entry => entry.DeviceKey));
		Assert.All(west.SkippedDevices, skipped => Assert.Equal("west", skipped.Source));
	}

	private async Task<InventoryListing> ListAsync(Action<NautobotInventoryOptions>? configure = null, ILogger<NautobotInventorySource>? logger = null)
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(configure), _server, logger: logger);

		return await source.ListDetailedAsync(Ct);
	}
}
