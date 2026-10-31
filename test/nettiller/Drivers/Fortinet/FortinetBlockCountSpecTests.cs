// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>Tests of what <c>next</c> closes when the lines a device keeps after a rejection are counted.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetBlockCountSpecTests
{
	[Theory]
	[InlineData(new[] { "next", "bad" }, 1)]
	[InlineData(new[] { "config system admin", "next", "bad" }, 0)]
	[InlineData(new[] { "config system admin", "edit a", "next", "bad" }, 0)]
	[InlineData(new[] { "edit a", "next", "bad" }, 2)]
	public void Next_ClosesOnlyAnEntryOnTop(string[] commands, int expected)
	{
		ArgumentNullException.ThrowIfNull(commands);

		Assert.Equal(expected, FortinetBlocks.LinesBeforeOutermostOpenBlock(commands, commands.Length - 1));
	}
}
