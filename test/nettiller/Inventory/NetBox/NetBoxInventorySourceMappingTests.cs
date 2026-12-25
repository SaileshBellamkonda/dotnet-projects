// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// How a device of NetBox becomes an inventory entry, over the recorded pages. The expected values come from the fixtures; which device is skipped and why is in
/// the Skipped part of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetBoxInventorySourceMappingTests : IDisposable
{
	private readonly StubNetBoxServer _server = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Fact]
	public async Task ListDetailedAsync_CursorPages_GivesAnEntryForEachActiveDeviceWithAnAddress()
	{
		InventoryListing listing = await ListAsync();

		Assert.Equal(NetBoxTestData.ListedEntries(), listing.Entries);
	}

	[Fact]
	public async Task ListAsync_GivesTheEntriesOfTheDetailedListing()
	{
		using NetBoxInventorySource source = new(NetBoxTestData.Options(), _server);
		List<DeviceInventoryEntry> entries = [];

		await foreach (DeviceInventoryEntry entry in source.ListAsync(Ct))
		{
			entries.Add(entry);
		}

		Assert.Equal(NetBoxTestData.ListedEntries(), entries);
		Assert.Equal("netbox", source.Name);
		Assert.Equal("netbox", source.ServerIdentity?.Kind);
	}

	/// <summary>The device listing names no part number, so the device types are read once for the whole listing.</summary>
	[Fact]
	public async Task ListDetailedAsync_PartNumbers_ComeFromOneReadOfTheDeviceTypes()
	{
		_ = await ListAsync();

		Assert.Single(_server.Requests, request => request.AbsolutePath == "/api/dcim/device-types/");
	}

	[Fact]
	public async Task ListDetailedAsync_DeviceTypesThatCannotBeRead_FailsTheListing()
	{
		_server.DeviceTypes = static () => StubNetBoxServer.Json("{}", System.Net.HttpStatusCode.InternalServerError);

		await Assert.ThrowsAsync<HttpRequestException>(() => ListAsync());
	}

	[Theory]
	[InlineData(InventoryHostSource.PrimaryIPv6, new[] { "edge-router-1=2001:db8::1", "v6-only-switch=2001:db8::4" })]
	[InlineData(InventoryHostSource.Name, new[] { "edge-router-1=edge-router-1", "access-switch-1=access-switch-1", "v6-only-switch=v6-only-switch", "no-address-switch=no-address-switch" })]
	public async Task ListDetailedAsync_HostSource_DecidesWhatTheHostIs(InventoryHostSource hostSource, string[] expected)
	{
		InventoryListing listing = await ListAsync(options => options.HostSource = hostSource);

		Assert.Equal(expected, listing.Entries.Select(entry => entry.Name + "=" + entry.Host));
	}

	/// <summary>An unmapped platform keeps the device, because a report has to count it, and is said once in the log.</summary>
	[Fact]
	public async Task ListDetailedAsync_PlatformWithoutADeviceType_KeepsTheDeviceAndLogsOnce()
	{
		ListLogger<NetBoxInventorySource> logger = new();
		_server.Holds(
			NetBoxTestData.Device(1, "a", platform: "Other OS"),
			NetBoxTestData.Device(2, "b", platform: "Other OS"),
			NetBoxTestData.Device(3, "c", platform: "cisco ios xe"));

		InventoryListing listing = await ListAsync(logger: logger);

		Assert.Equal([null, null, "cisco_xe"], listing.Entries.Select(entry => entry.DeviceType));
		Assert.Equal("Other OS", listing.Entries[0].Attributes[DeviceInventoryAttributes.PLATFORM]);
		Assert.Single(logger.Entries, entry => entry.Id.Id is >= 15100 and <= 15199);
	}

	/// <summary>NetBox 4.7 answers a selection as a value with its label and older releases answer the value alone; both give the value.</summary>
	[Theory]
	[InlineData(false, 2222)]
	[InlineData(true, 2200)]
	public async Task ListDetailedAsync_CustomFields_GiveTheIncludedAttributesAndThePort(bool olderServer, int port)
	{
		if (olderServer)
		{
			_server.Devices = StubNetBoxServer.OffsetPage;
		}

		InventoryListing listing = await ListAsync(options =>
		{
			options.IncludedCustomFields.Add("owner_team");
			options.IncludedCustomFields.Add("services");
			options.PortCustomField = "ssh_port";
		});

		DeviceInventoryEntry first = listing.Entries[0];
		Assert.Equal(port, first.Port);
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

	/// <summary>Two servers give equal ids, so the name of the source is part of the key.</summary>
	[Fact]
	public async Task ListDetailedAsync_TwoSourcesOfDifferentNames_GiveDifferentKeys()
	{
		InventoryListing east = await ListAsync(options => options.Name = "east");
		InventoryListing west = await ListAsync(options => options.Name = "west");

		Assert.Equal(["netbox:east:1", "netbox:east:2"], east.Entries.Select(entry => entry.DeviceKey));
		Assert.Equal(["netbox:west:1", "netbox:west:2"], west.Entries.Select(entry => entry.DeviceKey));
		Assert.All(west.SkippedDevices, skipped => Assert.Equal("west", skipped.Source));
	}

	private async Task<InventoryListing> ListAsync(Action<NetBoxInventoryOptions>? configure = null, ILogger<NetBoxInventorySource>? logger = null)
	{
		using NetBoxInventorySource source = new(NetBoxTestData.Options(configure), _server, logger: logger);

		return await source.ListDetailedAsync(Ct);
	}
}
