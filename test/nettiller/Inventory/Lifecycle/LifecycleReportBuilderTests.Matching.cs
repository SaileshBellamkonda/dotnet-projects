// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Which record speaks for a device. A loose match would report supported hardware for a device that is out of support, so a model is compared whole, and where
/// rows or sources disagree the report either takes the earlier date of one source or the earlier source and says that the sources differ.
/// </summary>
public sealed partial class LifecycleReportBuilderTests
{
	private static readonly DateOnly _past = new(2020, 1, 1);

	private static readonly DateOnly _future = new(2035, 1, 1);

	[Fact]
	public async Task BuildAsync_PartNumber_WinsOverManufacturerAndModel()
	{
		StubLifecycleSource dates = new("dates", Record(support: _future), Record(model: "bundle", partNumber: "C9300-48P-E", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", partNumber: "c9300-48p-e")), dates);

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	[Fact]
	public async Task BuildAsync_ManufacturerAndModel_AreComparedIgnoringCase()
	{
		StubLifecycleSource dates = new("dates", Record(manufacturer: "CISCO", model: "c9300", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), dates);

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	/// <summary>A source that gives no part number for a model still speaks for a device that has one.</summary>
	[Fact]
	public async Task BuildAsync_PartNumberNoRecordHas_FallsBackToTheRecordWithoutOne()
	{
		StubLifecycleSource dates = new("dates", Record(support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", partNumber: "C9300-48P-E")), dates);

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	/// <summary>The record of the model speaks for another part, so its dates say nothing about this one.</summary>
	[Fact]
	public async Task BuildAsync_PartNumberNoRecordHas_WithAModelRecordOfAnotherPart_IsUnknown()
	{
		StubLifecycleSource dates = new("dates", Record(partNumber: "C9300-24T-E", support: _future));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", partNumber: "C9300-48P-E")), dates);

		Assert.Equal(new LifecycleAssessment { Status = LifecycleStatus.Unknown }, Assert.Single(report.Devices).Lifecycle);
	}

	/// <summary>A file source keeps the space after a comma, so the text is compared without the space around it.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData(" pn-1 ")]
	public async Task BuildAsync_SpaceAroundTheText_IsNotPartOfTheComparison(string? partNumber)
	{
		DeviceLifecycleRecord record = partNumber is null
			? Record(manufacturer: " Cisco", model: "C9300 ", support: _past)
			: Record(manufacturer: "other", model: "other", partNumber: " PN-1", support: _past);

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", manufacturer: "Cisco ", model: " c9300", partNumber: partNumber)), new StubLifecycleSource("dates", record));

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	[Fact]
	public async Task BuildAsync_TwoRowsOfOneModel_GiveTheReferenceOfTheDateThatCounts()
	{
		StubLifecycleSource dates = new("dates", Record(support: _future) with { Reference = "later" }, Record(support: _past) with { Reference = "earlier" });

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), dates);

		Assert.Equal("earlier", Assert.Single(report.Devices).Lifecycle.Reference);
	}

	[Fact]
	public async Task BuildAsync_DateTheEarlierSourceLeavesOut_ComesFromTheLaterSource()
	{
		DeviceLifecycleRecord sale = Record() with { EndOfSale = new DateOnly(2019, 1, 1), Reference = "sale" };
		DeviceLifecycleRecord support = Record(support: _past) with { Reference = "support" };

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), new StubLifecycleSource("first", sale), new StubLifecycleSource("second", support));

		LifecycleAssessment expected = new()
		{
			Status = LifecycleStatus.Expired,
			EffectiveDate = _past,
			EndOfSale = new DateOnly(2019, 1, 1),
			EndOfSupport = _past,
			Source = "second",
			Reference = "support",
		};
		Assert.Equal(expected, Assert.Single(report.Devices).Lifecycle);
		Assert.Empty(report.DateConflicts);
	}

	/// <summary>The earlier source wins only the dates it states: a later security date it lacks still ends the support.</summary>
	[Fact]
	public async Task BuildAsync_LaterSourceFillsOneDateAndDisagreesOnAnother_UsesTheFirstAndListsTheSecond()
	{
		StubLifecycleSource first = new("first", Record(support: _future));
		StubLifecycleSource second = new("second", Record(support: new DateOnly(2040, 1, 1), security: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), first, second);

		LifecycleAssessment assessment = Assert.Single(report.Devices).Lifecycle;
		Assert.Equal(LifecycleStatus.Expired, assessment.Status);
		Assert.Equal("second", assessment.Source);
		Assert.Equal(_future, assessment.EndOfSupport);
		Assert.Equal(LifecycleDateKind.EndOfSupport, Assert.Single(report.DateConflicts).Kind);
	}

	[Fact]
	public async Task BuildAsync_DeviceWithoutPartNumber_MatchesByManufacturerAndModel()
	{
		StubLifecycleSource dates = new("dates", Record(partNumber: "C9300-48P-E", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), dates);

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	[Fact]
	public async Task BuildAsync_PartNumberAlone_Matches()
	{
		StubLifecycleSource dates = new("dates", Record(partNumber: "C9300-48P-E", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", manufacturer: null, model: null, partNumber: "C9300-48P-E")), dates);

		Assert.Equal(LifecycleStatus.Expired, Assert.Single(report.Devices).Lifecycle.Status);
	}

	[Theory]
	[InlineData("Juniper", "C9300")]
	[InlineData("Cisco", "C9300-48P")]
	[InlineData("Cisco", "C930")]
	[InlineData("Cisco", null)]
	[InlineData(null, "C9300")]
	[InlineData(null, null)]
	public async Task BuildAsync_OtherOrMissingHardware_IsUnknown(string? manufacturer, string? model)
	{
		StubLifecycleSource dates = new("dates", Record(support: _future), Record(partNumber: "C9300-48P-E", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1", manufacturer, model)), dates);

		Assert.Equal(new LifecycleAssessment { Status = LifecycleStatus.Unknown }, Assert.Single(report.Devices).Lifecycle);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task BuildAsync_TwoRowsOfOneModelInOneSource_TakeTheEarlierDate(bool earlierFirst)
	{
		DeviceLifecycleRecord earlier = Record(support: _past);
		DeviceLifecycleRecord later = Record(support: _future, security: _future);
		StubLifecycleSource dates = new("dates", earlierFirst ? [earlier, later] : [later, earlier]);

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), dates);

		LifecycleAssessment assessment = Assert.Single(report.Devices).Lifecycle;
		Assert.Equal(LifecycleStatus.Expired, assessment.Status);
		Assert.Equal(_past, assessment.EffectiveDate);
		Assert.Empty(report.DateConflicts);
	}

	[Fact]
	public async Task BuildAsync_SourcesThatDisagree_TakeTheEarlierSourceAndListTheConflictOnce()
	{
		StubLifecycleSource first = new("first", Record(support: _future));
		StubLifecycleSource second = new("second", Record(manufacturer: "cisco", support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1"), Device("sw2")), first, second);

		Assert.All(report.Devices, device =>
		{
			Assert.Equal(LifecycleStatus.Supported, device.Lifecycle.Status);
			Assert.Equal("first", device.Lifecycle.Source);
		});
		LifecycleDateConflict expected = new()
		{
			Manufacturer = "Cisco",
			Model = "C9300",
			Kind = LifecycleDateKind.EndOfSupport,
			KeptSource = "first",
			KeptDate = _future,
			OtherSource = "second",
			OtherDate = _past,
		};
		Assert.Equal(expected, Assert.Single(report.DateConflicts));
	}

	[Fact]
	public async Task BuildAsync_SourcesThatAgree_ListNoConflict()
	{
		StubLifecycleSource first = new("first", Record(support: _future));
		StubLifecycleSource second = new("second", Record(support: _future));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), first, second);

		Assert.Equal("first", Assert.Single(report.Devices).Lifecycle.Source);
		Assert.Empty(report.DateConflicts);
	}

	[Fact]
	public async Task BuildAsync_ModelTheEarlierSourceLacks_ComesFromTheLaterSource()
	{
		StubLifecycleSource first = new("first", Record(model: "other", support: _future));
		StubLifecycleSource second = new("second", Record(support: _past));

		LifecycleReport report = await BuildAsync(Inventory(Device("sw1")), first, second);

		LifecycleAssessment assessment = Assert.Single(report.Devices).Lifecycle;
		Assert.Equal(LifecycleStatus.Expired, assessment.Status);
		Assert.Equal("second", assessment.Source);
		Assert.Empty(report.DateConflicts);
	}
}
