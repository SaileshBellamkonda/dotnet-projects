// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Tests of the values of a detailed lifecycle listing: the copies that keep a listing from being changed afterwards, and the closed shape of a skipped row.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LifecycleListingTests
{
	private static DeviceLifecycleRecord Record() => new("Contoso", "C-48", null, null, null, null, new DateOnly(2030, 1, 31), "file", null);

	/// <summary>
	/// Verifies that a listing keeps its own copy of both lists.
	/// </summary>
	[Fact]
	public void LifecycleListing_WhenTheGivenListsChange_KeepsWhatItWasGiven()
	{
		// Arrange
		List<DeviceLifecycleRecord> records = [Record()];
		List<SkippedLifecycleRow> skipped = [new() { Source = "file", Reference = "3", Reason = SkippedLifecycleRowReason.MissingModel }];
		LifecycleListing listing = new() { Records = records, SkippedRows = skipped };

		// Act
		records.Clear();
		skipped.Clear();

		// Assert
		_ = Assert.Single(listing.Records);
		_ = Assert.Single(listing.SkippedRows);
	}

	/// <summary>
	/// Verifies that a listing without skipped rows has an empty list and that no list may be missing.
	/// </summary>
	[Fact]
	public void LifecycleListing_WithANullList_Throws()
	{
		// Act and Assert
		Assert.Empty(new LifecycleListing { Records = [] }.SkippedRows);
		_ = Assert.Throws<ArgumentNullException>(() => new LifecycleListing { Records = null! });
		_ = Assert.Throws<ArgumentNullException>(() => new LifecycleListing { Records = [], SkippedRows = null! });
	}

	/// <summary>
	/// Verifies that a skipped row has a place for the source, the position and the reason only. A message or a field of the row would carry file or server text into a report, so adding a property is a deliberate change.
	/// </summary>
	[Fact]
	public void SkippedLifecycleRow_HoldsTheSourceTheReferenceAndTheReasonOnly()
	{
		// Act
		string[] properties = [.. typeof(SkippedLifecycleRow).GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["Reason", "Reference", "Source"], properties);
	}
}
