// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// What a token that may not view a nested object gets: the object without its name. Nothing is decided on such a device, and it is not left out without a word.
/// </summary>
public sealed partial class NautobotInventorySourceMappingTests
{
	private const string HIDDEN = "{ \"id\": \"31000000-0000-4000-8000-000000000001\", \"object_type\": \"extras.hidden\", \"display\": \"Oslo North\" }";

	// Read as a status outside the filter, every device of such a token would be left out, and the log would not say it.
	[Theory]
	[InlineData(HIDDEN)]
	[InlineData("null")]
	public async Task ListDetailedAsync_StatusWithoutAName_SkipsTheDeviceAsUnreadableAndCountsIt(string status)
	{
		ListLogger<NautobotInventorySource> logger = new();
		_server.Holds(Changed(NautobotTestData.Device(1, "core"), "\"status\": { \"name\": \"Active\" }", "\"status\": " + status));

		InventoryListing listing = await ListAsync(logger: logger);

		Assert.Empty(listing.Entries);
		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal((SkippedDeviceReason.Unreadable, "core"), (skipped.Reason, skipped.Name));
		Assert.Equal("ISR4331", skipped.Attributes[DeviceInventoryAttributes.MODEL]);
		(Microsoft.Extensions.Logging.EventId id, string text) = Assert.Single(logger.Entries);
		Assert.InRange(id.Id, 15200, 15299);
		Assert.Contains(" 1 ", text, StringComparison.Ordinal);
	}

	// With the name hidden, the map would give no domain and the device the default credentials.
	[Theory]
	[InlineData("location", "\"location\": { \"name\": \"Oslo North\" }", "\"location\": " + HIDDEN)]
	[InlineData("role", "\"tags\": []", "\"tags\": [], \"role\": " + HIDDEN)]
	[InlineData("tag", "\"tags\": []", "\"tags\": [ " + HIDDEN + " ]")]
	public async Task ListDetailedAsync_CredentialFieldWithoutAName_SkipsTheDeviceAsUnreadable(string field, string original, string hidden)
	{
		_server.Holds(Changed(NautobotTestData.Device(1, "core"), original, hidden));

		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = field;
			options.CredentialDomainMap["Oslo North"] = "branch";
		});

		Assert.Empty(listing.Entries);
		Assert.Equal(SkippedDeviceReason.Unreadable, Assert.Single(listing.SkippedDevices).Reason);
	}

	// A hidden object that decides nothing costs the attribute and keeps the device.
	[Fact]
	public async Task ListDetailedAsync_AnotherFieldWithoutAName_KeepsTheDevice()
	{
		_server.Holds(Changed(NautobotTestData.Device(1, "core"), "\"location\": { \"name\": \"Oslo North\" }", "\"location\": " + HIDDEN));

		InventoryListing listing = await ListAsync(options =>
		{
			options.CredentialDomainField = "role";
			options.CredentialDomainMap["Edge router"] = "branch";
		});

		DeviceInventoryEntry entry = Assert.Single(listing.Entries);
		Assert.False(entry.Attributes.ContainsKey(DeviceInventoryAttributes.SITE));
	}

	// The id goes into the device key, so only an id of the form that Nautobot gives is taken.
	[Fact]
	public async Task ListDetailedAsync_IdThatIsNoUuid_SkipsTheDeviceWithoutAKey()
	{
		_server.Holds("{ \"id\": \"two\", \"name\": \"odd\", \"status\": { \"name\": \"Active\" } }");

		InventoryListing listing = await ListAsync();

		SkippedDevice skipped = Assert.Single(listing.SkippedDevices);
		Assert.Equal((SkippedDeviceReason.Unreadable, null), (skipped.Reason, skipped.DeviceKey));
	}

	private static string Changed(string device, string original, string changed)
	{
		Assert.Contains(original, device, StringComparison.Ordinal);
		return device.Replace(original, changed, StringComparison.Ordinal);
	}
}
