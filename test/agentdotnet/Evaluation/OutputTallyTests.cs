// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers the counting of command output.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutputTallyTests
{
	[Theory]
	[InlineData("", "", 0, 0, null)]
	[InlineData("one\n", "", 4, 1, "one")]
	[InlineData("one\r\ntwo", "", 8, 2, "one")]
	[InlineData("o", "ne\ntwo\n", 8, 2, "one")]
	public void Add_ShouldCountBytesAndLinesAndKeepTheFirstLine(string first, string second, long bytes, long lines, string? firstLine)
	{
		OutputTally tally = new();

		tally.Add(Encoding.UTF8.GetBytes(first));
		tally.Add(Encoding.UTF8.GetBytes(second));

		Assert.Equal(bytes, tally.Bytes);
		Assert.Equal(lines, tally.Lines);
		Assert.Equal(firstLine, tally.FirstLine);
	}
}
