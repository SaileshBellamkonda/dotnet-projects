// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the public driver class that the flows of a session do not reach: a request whose lines are not a list.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverEdgeCaseTests
{
	/// <summary>
	/// Verifies that the check before a send reads the lines of a request that is not a list (a set) as it reads a list: the lines count, so a commit after them is accepted, and a lone line
	/// without a commit is refused as lost.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithLinesThatAreNotAList_ChecksTheLinesLikeAList()
	{
		// Arrange
		DescriptorDriver driver = new(CandidateDescriptors.Base());
		HashSet<string> lines = ["set a"];

		// Act
		Exception? committed = Record.Exception(() => driver.ThrowIfConfigWouldNotPersist("candidate_test", lines, new ConfigOptions { CommitAfter = true }));
		DeviceConfigException lost = Assert.Throws<DeviceConfigException>(() => driver.ThrowIfConfigWouldNotPersist("candidate_test", lines, new ConfigOptions()));

		// Assert
		Assert.Null(committed);
		Assert.Contains("lost without an error", lost.Message, StringComparison.Ordinal);
	}
}
