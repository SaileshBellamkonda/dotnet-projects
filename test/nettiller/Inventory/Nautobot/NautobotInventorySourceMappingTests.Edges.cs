// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// What a listing says besides its entries, and values at the edge of what an entry takes.
/// </summary>
public sealed partial class NautobotInventorySourceMappingTests
{
	[Fact]
	public async Task ListDetailedAsync_ServerFilters_AreNamedInTheListing()
	{
		InventoryListing listing = await ListAsync(static options =>
		{
			options.Filters.Locations.Add("Oslo North");
			options.Filters.Tags.Add("core");
			options.Filters.Statuses.Add("Active");
		});

		Assert.Equal([new("nautobot", "location", "Oslo North"), new InventoryServerFilter("nautobot", "tags", "core")], listing.ServerFilters);
	}

	/// <summary>A caller of <c>ListAsync</c> sees no skipped devices, so their number is said in the log. A status that was left out on purpose is not one.</summary>
	[Fact]
	public async Task ListDetailedAsync_SkippedDevices_AreCountedInOneLogEntry()
	{
		ListLogger<NautobotInventorySource> logger = new();
		_server.Holds(
			NautobotTestData.Device(1, "core", address: null),
			NautobotTestData.Device(2, null),
			NautobotTestData.Device(3, "lab", status: "Planned"));

		_ = await ListAsync(logger: logger);

		(Microsoft.Extensions.Logging.EventId id, string text) = Assert.Single(logger.Entries);
		Assert.InRange(id.Id, 15200, 15299);
		Assert.Contains(" 2 ", text, StringComparison.Ordinal);
		Assert.DoesNotContain("core", text, StringComparison.Ordinal);
	}

	/// <summary>A source applies the cap itself: a composite does not cap an entry that only one source lists.</summary>
	[Fact]
	public async Task ListDetailedAsync_MoreAttributesThanAnEntryTakes_DropsTheLastOnes()
	{
		string[] fields = [.. Enumerable.Range(1, 70).Select(static number => "f" + number.ToString(CultureInfo.InvariantCulture))];
		_server.Holds(NautobotTestData.Device(1, "core", customFields: "{" + string.Join(',', fields.Select(static field => $"\"{field}\":\"x\"")) + "}"));

		InventoryListing listing = await ListAsync(options =>
		{
			foreach (string field in fields)
			{
				options.IncludedCustomFields.Add(field);
			}
		});

		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.Equal(InventoryFieldRules.MAX_ATTRIBUTES, entry.Attributes.Count);
		Assert.Equal("Cisco", entry.Attributes[DeviceInventoryAttributes.MANUFACTURER]);
	}

	[Theory]
	[InlineData("not-an-address")]
	[InlineData("fe80::1%eth0/64")]
	public async Task ListDetailedAsync_AddressThatCannotBeUsed_SkipsTheDevice(string address)
	{
		_server.Holds(NautobotTestData.Device(1, "core", address: address));

		InventoryListing listing = await ListAsync();

		Assert.Equal(SkippedDeviceReason.MissingAddress, Assert.Single(listing.SkippedDevices).Reason);
	}

	/// <summary>The host is written in one form, so that what the allow list checks is what is connected to.</summary>
	[Fact]
	public async Task ListDetailedAsync_AddressInALongForm_GivesTheShortForm()
	{
		_server.Holds(NautobotTestData.Device(1, "core", address: "2001:0DB8:0000:0000:0000:0000:0000:0001/64"));

		InventoryListing listing = await ListAsync(static options =>
		{
			options.AllowAnyHost = false;
			options.AllowedHosts.Add("2001:db8::1");
		});

		Assert.Equal("2001:db8::1", Assert.Single(listing.Entries).Host);
	}

	[Fact]
	public async Task ListDetailedAsync_SuffixWithALeadingDot_AllowsOnlyWhatIsBelowIt()
	{
		_server.Holds(NautobotTestData.Device(1, "sw1.example.net"), NautobotTestData.Device(2, "example.net"));

		InventoryListing listing = await ListAsync(static options =>
		{
			options.HostSource = InventoryHostSource.Name;
			options.AllowAnyHost = false;
			options.AllowedHosts.Add(".Example.net");
		});

		Assert.Equal("sw1.example.net", Assert.Single(listing.Entries).Name);
	}

	// A lone surrogate is valid JSON text but no string, and reading it must not fail the listing.
	[Theory]
	[InlineData("{ \"owner_team\": \"\\ud800\" }")]
	[InlineData("{ \"ssh_port\": [ 22, 23 ] }")]
	public async Task ListDetailedAsync_CustomValueThatIsNoUse_DoesNotFailTheListing(string customFields)
	{
		_server.Holds(NautobotTestData.Device(1, "odd", customFields: customFields), NautobotTestData.Device(2, "fine", address: "192.0.2.51/24"));

		InventoryListing listing = await ListAsync(static options =>
		{
			options.IncludedCustomFields.Add("owner_team");
			options.PortCustomField = "ssh_port";
		});

		Assert.Contains(listing.Entries, entry => entry.Name == "fine");
	}
}
