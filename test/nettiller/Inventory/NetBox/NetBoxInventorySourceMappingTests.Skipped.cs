// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Which devices are not listed. A device that is left out is reported with its reason, and nothing about one device fails the listing.
/// </summary>
public sealed partial class NetBoxInventorySourceMappingTests
{
	[Fact]
	public async Task ListDetailedAsync_CursorPages_ReportsEveryDeviceItLeavesOut()
	{
		InventoryListing listing = await ListAsync();

		Assert.Equal(
			[
				("netbox:netbox:3", "lab-box-1", SkippedDeviceReason.StatusExcluded),
				("netbox:netbox:4", "v6-only-switch", SkippedDeviceReason.MissingAddress),
				("netbox:netbox:5", null, SkippedDeviceReason.MissingName),
				("netbox:netbox:6", "no-address-switch", SkippedDeviceReason.MissingAddress),
			],
			listing.SkippedDevices.Select(skipped => (skipped.DeviceKey, skipped.Name, skipped.Reason)).OrderBy(skipped => skipped.DeviceKey, StringComparer.Ordinal));
	}

	/// <summary>A lifecycle report classifies skipped devices too, so they keep what says which hardware they are.</summary>
	[Fact]
	public async Task ListDetailedAsync_SkippedDevice_KeepsItsHardwareAttributes()
	{
		InventoryListing listing = await ListAsync();

		SkippedDevice excluded = listing.SkippedDevices.Single(skipped => skipped.Name == "lab-box-1");
		Assert.Equal("Cisco", excluded.Attributes[DeviceInventoryAttributes.MANUFACTURER]);
		Assert.Equal("C9200L", excluded.Attributes[DeviceInventoryAttributes.MODEL]);
		Assert.Equal("Oslo North", excluded.Attributes[DeviceInventoryAttributes.SITE]);
	}

	[Fact]
	public async Task ListDetailedAsync_StatusFilter_ListsTheStatusesAskedFor()
	{
		InventoryListing listing = await ListAsync(options => options.Filters.Statuses.Add("planned"));

		Assert.Equal("lab-box-1", Assert.Single(listing.Entries).Name);
	}

	/// <summary>Nobody can say which of two devices a caller means by one name, so neither is listed, also when they stand in two sites.</summary>
	[Fact]
	public async Task ListDetailedAsync_NameThatStandsTwice_SkipsEveryDeviceOfIt()
	{
		_server.Holds(
			NetBoxTestData.Device(1, "core"),
			NetBoxTestData.Device(2, "CORE", address: "192.0.2.51/24", site: "Bergen"),
			NetBoxTestData.Device(3, "other", address: "192.0.2.52/24"));

		InventoryListing listing = await ListAsync();

		Assert.Equal("other", Assert.Single(listing.Entries).Name);
		Assert.Equal(2, listing.SkippedDevices.Count(skipped => skipped.Reason == SkippedDeviceReason.DuplicateName));
	}

	[Fact]
	public async Task ListDetailedAsync_NameOfADeviceOutsideTheStatuses_DoesNotCount()
	{
		_server.Holds(NetBoxTestData.Device(1, "core"), NetBoxTestData.Device(2, "core", status: "planned"));

		InventoryListing listing = await ListAsync();

		Assert.Equal("netbox:netbox:1", Assert.Single(listing.Entries).DeviceKey);
		Assert.Equal(SkippedDeviceReason.StatusExcluded, Assert.Single(listing.SkippedDevices).Reason);
	}

	[Fact]
	public async Task ListDetailedAsync_IdThatComesTwice_IsOneDevice()
	{
		_server.Holds(NetBoxTestData.Device(1, "core"), NetBoxTestData.Device(1, "core"));

		InventoryListing listing = await ListAsync();

		Assert.Single(listing.Entries);
		Assert.Empty(listing.SkippedDevices);
	}

	[Theory]
	[InlineData("42")]
	[InlineData("{ \"id\": 2, \"name\": { \"first\": \"x\" } }")]
	[InlineData("{ \"id\": \"two\", \"name\": \"broken\" }")]
	public async Task ListDetailedAsync_ItemThatCannotBeRead_IsSkippedAndTheOthersListed(string broken)
	{
		_server.Holds(NetBoxTestData.Device(1, "first"), broken, NetBoxTestData.Device(3, "third", address: "192.0.2.53/24"));

		InventoryListing listing = await ListAsync();

		Assert.Equal(["first", "third"], listing.Entries.Select(entry => entry.Name));
		Assert.Equal(SkippedDeviceReason.Unreadable, Assert.Single(listing.SkippedDevices).Reason);
	}

	[Theory]
	[InlineData("bad\u0007name", "192.0.2.9/24", "{}")]
	[InlineData("port-too-high", "192.0.2.9/24", "{ \"ssh_port\": 70000 }")]
	[InlineData("port-not-a-number", "192.0.2.9/24", "{ \"ssh_port\": \"ssh\" }")]
	public async Task ListDetailedAsync_ValueThatIsRefused_SkipsTheDevice(string name, string address, string customFields)
	{
		_server.Holds(NetBoxTestData.Device(1, name, address: address, customFields: customFields));

		InventoryListing listing = await ListAsync(options => options.PortCustomField = "ssh_port");

		Assert.Empty(listing.Entries);
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal(SkippedDeviceReason.InvalidField, skipped.Reason);
		Assert.True(skipped.Name is null || InventoryFieldRules.IsValidText(skipped.Name), "A refused text reached the report.");
	}

	[Fact]
	public async Task ListDetailedAsync_AllowedRange_SkipsTheHostsOutsideIt()
	{
		_server.Holds(NetBoxTestData.Device(1, "inside", address: "192.0.2.1/24"), NetBoxTestData.Device(2, "outside", address: "192.0.2.200/24"));

		InventoryListing listing = await ListAsync(options =>
		{
			options.AllowAnyHost = false;
			options.AllowedHosts.Add("192.0.2.0/25");
		});

		Assert.Equal("inside", Assert.Single(listing.Entries).Name);
		Assert.Equal(SkippedDeviceReason.HostNotAllowed, Assert.Single(listing.SkippedDevices).Reason);
	}

	/// <summary>A suffix ends at a label, or a domain that merely ends in the same letters would be allowed.</summary>
	[Fact]
	public async Task ListDetailedAsync_AllowedSuffix_AllowsTheDomainAndNotALookalike()
	{
		_server.Holds(
			NetBoxTestData.Device(1, "sw1.example.net"),
			NetBoxTestData.Device(2, "sw2.badexample.net"),
			NetBoxTestData.Device(3, "sw3.example.net.attacker.test"));

		InventoryListing listing = await ListAsync(options =>
		{
			options.HostSource = InventoryHostSource.Name;
			options.AllowAnyHost = false;
			options.AllowedHosts.Add("example.net");
		});

		Assert.Equal("sw1.example.net", Assert.Single(listing.Entries).Name);
		Assert.Equal(2, listing.SkippedDevices.Count(skipped => skipped.Reason == SkippedDeviceReason.HostNotAllowed));
	}
}
