// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of the values that a detailed listing is made of: the attribute names that sources and the report share, and the copies that keep a cached listing from being changed by a caller.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryListingTests
{
	/// <summary>
	/// Verifies the attribute names. They are data that hosts read and that two packages must agree on, so a change of one is deliberate.
	/// </summary>
	[Fact]
	public void AttributeNames_AreTheAgreedOnes()
	{
		// Act
		string[] names =
		[
			DeviceInventoryAttributes.MANUFACTURER,
			DeviceInventoryAttributes.MODEL,
			DeviceInventoryAttributes.PART_NUMBER,
			DeviceInventoryAttributes.SERIAL_NUMBER,
			DeviceInventoryAttributes.PLATFORM,
			DeviceInventoryAttributes.ROLE,
			DeviceInventoryAttributes.SITE,
			DeviceInventoryAttributes.TAGS,
			DeviceInventoryAttributes.STATUS,
			DeviceInventoryAttributes.CUSTOM_PREFIX,
		];

		// Assert
		Assert.Equal(["manufacturer", "model", "partNumber", "serialNumber", "platform", "role", "site", "tags", "status", "custom."], names);
	}

	/// <summary>
	/// Verifies that a listing keeps its own copy of every list.
	/// </summary>
	[Fact]
	public void InventoryListing_WhenTheGivenListsChange_KeepsWhatItWasGiven()
	{
		// Arrange
		List<DeviceInventoryEntry> entries = [new() { Name = "sw-a", Host = "192.0.2.1" }];
		List<SkippedDevice> skipped = [new() { Source = "one", Reason = SkippedDeviceReason.MissingName }];
		List<InventoryMergeConflict> conflicts = [new("sw-a", "one", "192.0.2.1", "two", "192.0.2.2")];
		List<FailedInventorySource> failed = [new("three")];
		List<InventoryServerFilter> filters = [new("one", "site", "berlin")];
		InventoryListing listing = new() { Entries = entries, SkippedDevices = skipped, MergeConflicts = conflicts, FailedSources = failed, ServerFilters = filters };

		// Act
		entries.Clear();
		skipped.Clear();
		conflicts.Clear();
		failed.Clear();
		filters.Clear();

		// Assert
		_ = Assert.Single(listing.Entries);
		_ = Assert.Single(listing.SkippedDevices);
		_ = Assert.Single(listing.MergeConflicts);
		_ = Assert.Single(listing.FailedSources);
		_ = Assert.Single(listing.ServerFilters);
		Assert.False(listing.IsStale);
	}

	/// <summary>
	/// Verifies that a listing refuses a missing list, so a reader never has to check for one.
	/// </summary>
	[Fact]
	public void InventoryListing_WithANullList_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => new InventoryListing { Entries = null! });
		_ = Assert.Throws<ArgumentNullException>(() => new InventoryListing { Entries = [], SkippedDevices = null! });
		_ = Assert.Throws<ArgumentNullException>(() => new InventoryListing { Entries = [], MergeConflicts = null! });
		_ = Assert.Throws<ArgumentNullException>(() => new InventoryListing { Entries = [], FailedSources = null! });
		_ = Assert.Throws<ArgumentNullException>(() => new InventoryListing { Entries = [], ServerFilters = null! });
	}

	/// <summary>
	/// Verifies that a skipped device keeps its own copy of what is known about its hardware.
	/// </summary>
	[Fact]
	public void SkippedDevice_WhenTheGivenAttributesChange_KeepsWhatItWasGiven()
	{
		// Arrange
		Dictionary<string, string> attributes = new() { [DeviceInventoryAttributes.MODEL] = "C9300-48P" };
		SkippedDevice device = new() { Source = "one", Reason = SkippedDeviceReason.MissingAddress, Attributes = attributes };

		// Act
		attributes[DeviceInventoryAttributes.MODEL] = "changed";

		// Assert
		Assert.Equal("C9300-48P", device.Attributes[DeviceInventoryAttributes.MODEL]);
		Assert.Null(device.Name);
		Assert.Null(device.DeviceKey);
		_ = Assert.Throws<ArgumentNullException>(() => device with { Attributes = null! });
	}
}
