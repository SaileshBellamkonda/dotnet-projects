// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Tests of the one mapping from the hardware notices of an inventory server to lifecycle records, which the sources that read a server share.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryHardwareNoticeMapperTests
{
	private static InventoryHardwareNotice Notice(string? id = "7") => new()
	{
		Id = id,
		HardwareModel = new InventoryHardwareModel("Contoso", "C-48", "C-48-AC"),
		EndOfSale = "2025-01-31",
		EndOfSoftwareMaintenance = "2026-02-28",
		EndOfSecurityUpdates = "2027-03-31",
		EndOfSupport = "2030-04-30",
		Documentation = "https://example.com/c48",
	};

	[Fact]
	public void Map_CompleteNotice_IsARecordOfTheSource()
	{
		LifecycleListing listing = InventoryHardwareNoticeMapper.Map("inventory", [Notice()]);

		Assert.Equal(
			new DeviceLifecycleRecord("Contoso", "C-48", "C-48-AC", new DateOnly(2025, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2027, 3, 31), new DateOnly(2030, 4, 30), "inventory", "https://example.com/c48"),
			Assert.Single(listing.Records));
		Assert.Empty(listing.SkippedRows);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(" ")]
	public void Map_WithoutPartNumberDatesOrDocumentation_LeavesThemOut(string? empty)
	{
		InventoryHardwareNotice notice = new() { Id = "7", HardwareModel = new InventoryHardwareModel("Contoso", "C-48", empty), Documentation = empty };

		LifecycleListing listing = InventoryHardwareNoticeMapper.Map("inventory", [notice]);

		Assert.Equal(new DeviceLifecycleRecord("Contoso", "C-48", null, null, null, null, null, "inventory", null), Assert.Single(listing.Records));
	}

	[Theory]
	[InlineData(null, "C-48", SkippedLifecycleRowReason.MissingManufacturer)]
	[InlineData(" ", "C-48", SkippedLifecycleRowReason.MissingManufacturer)]
	[InlineData("Contoso", null, SkippedLifecycleRowReason.MissingModel)]
	[InlineData("Contoso", " ", SkippedLifecycleRowReason.MissingModel)]
	[InlineData("Con\ttoso", "C-48", SkippedLifecycleRowReason.InvalidField)]
	[InlineData("Contoso", "C\u2028", SkippedLifecycleRowReason.InvalidField)]
	public void Map_ModelThatCannotBeUsed_SkipsTheNotice(string? manufacturer, string? model, SkippedLifecycleRowReason reason) =>
		AssertSkipped(Notice() with { HardwareModel = new InventoryHardwareModel(manufacturer, model, null) }, reason);

	[Fact]
	public void Map_WithoutAHardwareModel_SkipsTheNotice() => AssertSkipped(Notice() with { HardwareModel = null }, SkippedLifecycleRowReason.MissingModel);

	[Fact]
	public void Map_TextWithAControlCharacter_SkipsTheNotice()
	{
		AssertSkipped(Notice() with { HardwareModel = new InventoryHardwareModel("Contoso", "C-48", "a\nb") }, SkippedLifecycleRowReason.InvalidField);
		AssertSkipped(Notice() with { Documentation = "a\nb" }, SkippedLifecycleRowReason.InvalidField);
	}

	/// <summary>A date is taken in one form only, because a form read leniently could move it by months.</summary>
	[Theory]
	[InlineData("31/01/2030")]
	[InlineData("2030-1-31")]
	[InlineData("2030-01-31T00:00:00Z")]
	[InlineData(" 2030-01-31")]
	public void Map_DateInAnotherForm_SkipsTheNotice(string date)
	{
		AssertSkipped(Notice() with { EndOfSale = date }, SkippedLifecycleRowReason.InvalidField);
		AssertSkipped(Notice() with { EndOfSoftwareMaintenance = date }, SkippedLifecycleRowReason.InvalidField);
		AssertSkipped(Notice() with { EndOfSecurityUpdates = date }, SkippedLifecycleRowReason.InvalidField);
		AssertSkipped(Notice() with { EndOfSupport = date }, SkippedLifecycleRowReason.InvalidField);
	}

	[Fact]
	public void Map_NoticeThatCannotBeRead_IsSkippedAsUnreadable() => AssertSkipped(Notice() with { IsUnreadable = true }, SkippedLifecycleRowReason.Unreadable);

	[Fact]
	public void Map_NoticeAboutOtherHardware_IsPassedOver()
	{
		LifecycleListing listing = InventoryHardwareNoticeMapper.Map("inventory", [Notice() with { IsOtherHardware = true, HardwareModel = null }]);

		Assert.Empty(listing.Records);
		Assert.Empty(listing.SkippedRows);
	}

	/// <summary>A page of an offset listing can give one notice twice. A notice without an id is named by its place.</summary>
	[Fact]
	public void Map_SeveralNotices_CountsOneIdOnceAndNamesAPlaceWithoutAnId()
	{
		LifecycleListing listing = InventoryHardwareNoticeMapper.Map(
			"inventory",
			[Notice("1"), Notice("1"), Notice(null) with { HardwareModel = null }, Notice(null)]);

		Assert.Equal(2, listing.Records.Count);
		Assert.Equal("item 3", Assert.Single(listing.SkippedRows).Reference);
	}

	[Theory]
	[InlineData("7")]
	[InlineData("{ \"end_of_sale\": 5 }")]
	public void Read_ItemThatCannotBeRead_IsAnUnreadableNoticeWithItsId(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);

		InventoryHardwareNotice notice = InventoryHardwareNotice.Read(document.RootElement, ItemType(), "9", static _ => Notice());

		Assert.Equal(new InventoryHardwareNotice { Id = "9", IsUnreadable = true }, notice);
	}

	[Fact]
	public void Read_ItemThatCanBeRead_IsWhatTheSourceMakesOfIt()
	{
		using JsonDocument document = JsonDocument.Parse("{ \"end_of_sale\": \"2030-01-31\" }");

		InventoryHardwareNotice notice = InventoryHardwareNotice.Read(document.RootElement, ItemType(), "9", static item => Notice("9") with { EndOfSale = item["end_of_sale"] });

		Assert.Equal(Notice("9") with { EndOfSale = "2030-01-31" }, notice);
	}

	// A dictionary of texts stands for what a source reads of an item.
	private static JsonTypeInfo<Dictionary<string, string>> ItemType() =>
		(JsonTypeInfo<Dictionary<string, string>>)JsonSerializerOptions.Default.GetTypeInfo(typeof(Dictionary<string, string>));

	private static void AssertSkipped(InventoryHardwareNotice notice, SkippedLifecycleRowReason reason)
	{
		LifecycleListing listing = InventoryHardwareNoticeMapper.Map("inventory", [notice]);

		Assert.Empty(listing.Records);
		Assert.Equal(new SkippedLifecycleRow { Source = "inventory", Reference = "7", Reason = reason }, Assert.Single(listing.SkippedRows));
	}
}
