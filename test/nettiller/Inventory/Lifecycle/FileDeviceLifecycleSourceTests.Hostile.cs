// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Files and trees that are inside every size limit and are built to cost far more than their size says.
/// </summary>
public sealed partial class FileDeviceLifecycleSourceTests
{
	// Stored as cells, this many commas would take several megabytes; read and counted, they cost little more than the text itself.
	private const int SURPLUS_COMMAS = 200_000;

	private const long ALLOCATION_BUDGET = 1_000_000;

	[Fact]
	public async Task ListDetailedAsync_RowOfManyCommas_IsSkippedAndTheRestIsRead()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", "manufacturer,model\r\nCisco,first\r\n" + new string(',', SURPLUS_COMMAS) + "\r\nCisco,third\r\n");

		LifecycleListing listing = await Create(root, "lifecycle.csv").ListDetailedAsync(Ct);

		Assert.Equal(["first", "third"], listing.Records.Select(record => record.Model));
		Assert.Equal(new SkippedLifecycleRow { Source = "file", Reference = "2", Reason = SkippedLifecycleRowReason.Unreadable }, Assert.Single(listing.SkippedRows));
	}

	[Fact]
	public void Read_RowWithManySurplusCells_DoesNotStoreThem()
	{
		byte[] content = Encoding.UTF8.GetBytes("manufacturer,model\r\n" + new string(',', SURPLUS_COMMAS) + "\r\nCisco,C9300\r\n");
		LifecycleFileRows rows = new("file", new DeviceLifecycleFileOptions { Root = "/", Path = "lifecycle.csv" });
		long before = GC.GetAllocatedBytesForCurrentThread();

		LifecycleFileCsv.Read(content, rows, Ct);

		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, ALLOCATION_BUDGET);
		Assert.Single(rows.ToListing().Records);
		Assert.Single(rows.ToListing().SkippedRows);
	}

	[Fact]
	public void Read_HeaderWithManyCells_IsRefusedWithoutStoringThem()
	{
		byte[] content = Encoding.UTF8.GetBytes("manufacturer,model" + new string(',', SURPLUS_COMMAS) + "\r\n");
		LifecycleFileRows rows = new("file", new DeviceLifecycleFileOptions { Root = "/", Path = "lifecycle.csv" });
		long before = GC.GetAllocatedBytesForCurrentThread();

		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => LifecycleFileCsv.Read(content, rows, Ct));

		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, ALLOCATION_BUDGET);
		Assert.Equal(FileDeviceLifecycleSource.INVALID_FILE_MESSAGE, exception.Message);
	}

	[Fact]
	public async Task ListDetailedAsync_AFewLinksOnTheWay_AreFollowed()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", ONE_ROW);
		TempDirectory.CreateLinkOrSkip(root.Combine("a"), root.Path, directory: true);

		LifecycleListing listing = await Create(root, "a/a/a/a/a/lifecycle.csv").ListDetailedAsync(Ct);

		Assert.Single(listing.Records);
	}

	/// <summary>No link here is deeper than one, so only a count over the whole path stops the walk.</summary>
	[Fact]
	public async Task ListDetailedAsync_MoreLinksOnTheWayThanTheLimit_IsRefused()
	{
		using TempDirectory root = new();
		root.Write("lifecycle.csv", ONE_ROW);
		TempDirectory.CreateLinkOrSkip(root.Combine("a"), root.Path, directory: true);

		await AssertUnavailableAsync(root.Path, string.Concat(Enumerable.Repeat("a/", 100)) + "lifecycle.csv", root.Path);
	}
}
