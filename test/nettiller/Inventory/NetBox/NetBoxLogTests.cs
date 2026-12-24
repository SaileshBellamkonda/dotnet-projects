// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The event ids of the package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxLogTests
{
	[Fact]
	public void Block_IsFreeForThisPackage()
	{
		Assert.Empty(LogEventBlocks.Check(NetBoxLog.OWNER, NetBoxLog.Block));
		Assert.Equal((15100, 15199), (NetBoxLog.Block.First, NetBoxLog.Block.Last));
		Assert.InRange(NetBoxLog.DEVICES_WITHOUT_TYPE, NetBoxLog.FIRST, NetBoxLog.LAST);
		Assert.InRange(NetBoxLog.DEVICES_SKIPPED, NetBoxLog.FIRST, NetBoxLog.LAST);
		Assert.InRange(NetBoxLog.LIFECYCLE_RECORDS_SKIPPED, NetBoxLog.FIRST, NetBoxLog.LAST);
		Assert.Equal(NetBoxLog.OWNER, typeof(NetBoxInventorySource).Assembly.GetName().Name);
	}
}
