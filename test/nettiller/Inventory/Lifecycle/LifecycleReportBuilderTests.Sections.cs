// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// What the report says about its own completeness. No device disappears silently: a skipped device is classified and counted, and a failed source, a merge
/// conflict, a stale listing, a server filter and a skipped row are all named.
/// </summary>
public sealed partial class LifecycleReportBuilderTests
{
	[Fact]
	public async Task BuildAsync_SkippedDevices_AreClassifiedAndCountedApart()
	{
		SkippedDevice known = new() { Source = "netbox", Name = "gone", Reason = SkippedDeviceReason.MissingAddress, Attributes = Hardware(site: "oslo") };
		SkippedDevice unnamed = new() { Source = "netbox", DeviceKey = "netbox:netbox:7", Reason = SkippedDeviceReason.MissingName };
		StubDetailedInventorySource inventory = Inventory(Device("sw1", site: "oslo"));
		inventory.Listing = inventory.Listing with { SkippedDevices = [known, unnamed] };

		LifecycleReport report = await BuildAsync(inventory, new StubLifecycleSource("dates", Record(support: _past)));

		Assert.Equal("sw1", Assert.Single(report.Devices).Name);
		Assert.Equal([known, unnamed], report.SkippedDevices.Select(skipped => skipped.Device));
		Assert.Equal([LifecycleStatus.Expired, LifecycleStatus.Unknown], report.SkippedDevices.Select(skipped => skipped.Lifecycle.Status));
		Assert.Equal(new LifecycleStatusCounts { Expired = 2, Unknown = 1 }, report.Counts);
		Assert.Equal(3, report.Counts.Total);
		LifecycleModelCount oslo = Assert.Single(report.ModelCounts, count => count.Site == "oslo");
		Assert.Equal(new LifecycleStatusCounts { Expired = 2 }, oslo.Counts);
	}

	[Fact]
	public async Task BuildAsync_Counts_ArePerSiteAndModel()
	{
		StubDetailedInventorySource inventory = Inventory(
			Device("a", site: "oslo"),
			Device("b", site: "oslo"),
			Device("c", model: "other", site: "oslo"),
			Device("d", site: "bergen"),
			Device("e", manufacturer: null, model: null));

		LifecycleReport report = await BuildAsync(inventory, new StubLifecycleSource("dates", Record(support: _future)));

		Assert.Equal(new LifecycleStatusCounts { Supported = 3, Unknown = 2 }, report.Counts);
		Assert.Equal(4, report.ModelCounts.Count);
		Assert.Contains(new LifecycleModelCount { Site = "oslo", Manufacturer = "Cisco", Model = "C9300", Counts = new() { Supported = 2 } }, report.ModelCounts);
		Assert.Contains(new LifecycleModelCount { Site = "oslo", Manufacturer = "Cisco", Model = "other", Counts = new() { Unknown = 1 } }, report.ModelCounts);
		Assert.Contains(new LifecycleModelCount { Site = "bergen", Manufacturer = "Cisco", Model = "C9300", Counts = new() { Supported = 1 } }, report.ModelCounts);
		Assert.Contains(new LifecycleModelCount { Counts = new() { Unknown = 1 } }, report.ModelCounts);
	}

	/// <summary>Two inventory sources may write one model two ways; the counts name it once, as it was seen first.</summary>
	[Fact]
	public async Task BuildAsync_Counts_GroupTextThatDiffersInCaseAndSpace()
	{
		StubDetailedInventorySource inventory = Inventory(
			Device("a", site: "Oslo"),
			Device("b", manufacturer: "CISCO ", model: " c9300", site: "oslo"),
			Device("c", manufacturer: "", model: " ", site: " "),
			Device("d", manufacturer: null, model: null));

		LifecycleReport report = await BuildAsync(inventory);

		Assert.Equal(
			[
				new LifecycleModelCount { Site = "Oslo", Manufacturer = "Cisco", Model = "C9300", Counts = new() { Unknown = 2 } },
				new LifecycleModelCount { Counts = new() { Unknown = 2 } },
			],
			report.ModelCounts);
	}

	[Fact]
	public async Task BuildAsync_Devices_KeepTheirOrderAndDetails()
	{
		DeviceInventoryEntry second = Device("z", partNumber: "PN-1", site: "oslo") with { DeviceKey = "netbox:netbox:2" };

		LifecycleReport report = await BuildAsync(Inventory(second, Device("a")));

		Assert.Equal(["z", "a"], report.Devices.Select(device => device.Name));
		LifecycleReportDevice expected = new()
		{
			Name = "z",
			DeviceKey = "netbox:netbox:2",
			Manufacturer = "Cisco",
			Model = "C9300",
			PartNumber = "PN-1",
			Site = "oslo",
			Lifecycle = new() { Status = LifecycleStatus.Unknown },
		};
		Assert.Equal(expected, report.Devices[0]);
	}

	[Fact]
	public async Task BuildAsync_ListingDetails_AreCarriedIntoTheReport()
	{
		StubDetailedInventorySource inventory = Inventory();
		InventoryMergeConflict conflict = new("sw1", "netbox", "10.0.0.1", "nautobot", "10.0.0.2");
		FailedInventorySource failed = new("nautobot");
		InventoryServerFilter filter = new("netbox", "site", "oslo");
		inventory.Listing = inventory.Listing with { MergeConflicts = [conflict], FailedSources = [failed], ServerFilters = [filter], IsStale = true };

		LifecycleReport report = await BuildAsync(inventory);

		Assert.Equal([conflict], report.MergeConflicts);
		Assert.Equal([failed], report.FailedSources);
		Assert.Equal([filter], report.ServerFilters);
		Assert.True(report.IsStale);
	}

	[Fact]
	public async Task BuildAsync_Header_NamesTheDateAndTheSources()
	{
		LifecycleReport report = await BuildAsync(Inventory(), new StubLifecycleSource("vendor-file"), new StubDetailedLifecycleSource("netbox", []));

		Assert.Equal(new DateOnly(2026, 6, 15), report.Date);
		Assert.Equal(12, report.WarningMonths);
		Assert.Equal("inventory", report.InventorySource);
		Assert.Equal(["vendor-file", "netbox"], report.LifecycleSources);
	}

	[Fact]
	public async Task BuildAsync_InventoryWithoutDetails_ListsItsDevices()
	{
		StubInventorySource inventory = new("plain", Device("sw1"));

		LifecycleReport report = await BuildAsync(inventory);

		Assert.Equal("plain", report.InventorySource);
		Assert.Single(report.Devices);
		Assert.Empty(report.SkippedDevices);
		Assert.Empty(report.FailedSources);
		Assert.Empty(report.MergeConflicts);
		Assert.Empty(report.ServerFilters);
		Assert.False(report.IsStale);
	}

	[Fact]
	public async Task BuildAsync_SkippedRows_AreListedInTheOrderOfTheSources()
	{
		SkippedLifecycleRow first = new() { Source = "first", Reference = "3", Reason = SkippedLifecycleRowReason.MissingModel };
		SkippedLifecycleRow second = new() { Source = "second", Reference = "1", Reason = SkippedLifecycleRowReason.InvalidField };

		LifecycleReport report = await BuildAsync(
			Inventory(Device("sw1")),
			new StubDetailedLifecycleSource("first", [], first),
			new StubLifecycleSource("plain"),
			new StubDetailedLifecycleSource("second", [Record(support: _past)], second));

		Assert.Equal([first, second], report.SkippedRows);
		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	/// <summary>Without the source the report would call its models unknown or take later dates, and not say why.</summary>
	[Fact]
	public async Task BuildAsync_LifecycleSourceThatFails_FailsTheReport()
	{
		StubLifecycleSource broken = new("broken") { Failure = new InvalidDataException("fixed") };

		InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(() => BuildAsync(Inventory(Device("sw1")), broken));

		Assert.Same(broken.Failure, exception);
	}

	[Fact]
	public async Task BuildAsync_InventoryThatFails_FailsTheReport()
	{
		StubDetailedInventorySource inventory = Inventory();
		inventory.Failure = new InvalidOperationException("fixed");

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => BuildAsync(inventory));

		Assert.Same(inventory.Failure, exception);
	}
}
