// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The log ids of the package stay inside the block it declares, clear of the blocks of the core.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotLogTests
{
	[Fact]
	public void Block_IsFreeForThisPackage()
	{
		Assert.Empty(LogEventBlocks.Check(NautobotLog.OWNER, NautobotLog.Block));
		Assert.Equal((15200, 15299), (NautobotLog.Block.First, NautobotLog.Block.Last));
		Assert.InRange(NautobotLog.DEVICES_WITHOUT_TYPE, NautobotLog.FIRST, NautobotLog.LAST);
		Assert.InRange(NautobotLog.DEVICES_SKIPPED, NautobotLog.FIRST, NautobotLog.LAST);
		Assert.Equal(NautobotLog.OWNER, typeof(NautobotInventorySource).Assembly.GetName().Name);
	}
}
