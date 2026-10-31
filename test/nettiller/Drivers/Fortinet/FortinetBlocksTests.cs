// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the block structure the engine follows on the Fortinet command line: which prompts show an open block, and how many lines of a send the device still holds
/// when an <c>abort</c> discards the block that held a rejected line.
/// </summary>
/// <remarks>The model is checked against the scripted device only; it is not verified against a FortiGate.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FortinetBlocksTests
{
	private const string REJECTED = "set bogus 1";

	/// <summary>Gets the nesting cases: the lines (the last one is rejected), the index of the rejected line, and the number of lines before the outermost block that was open at it.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string[], int, int?> NestingCases() => new()
	{
		// Blocks nested five levels deep, none of them closed.
		{ ["config a", "edit 1", "config b", "edit 2", "config c", "edit 3", "set x 1", REJECTED], 7, 0 },

		// An end closes the innermost config together with the entries inside it, so two ends close both levels.
		{ ["config a", "edit 1", "config b", "edit 2", "end", "end", "set y 1", REJECTED], 7, 7 },

		// The inner config and its entry are closed, the outer one is not, and a new entry opens inside it.
		{ ["config a", "edit 1", "config b", "set x 1", "end", "next", "edit 2", REJECTED], 7, 0 },

		// An end with nothing open closes nothing.
		{ ["end", "config a", REJECTED], 2, 1 },

		// A next closes an entry only: the config block on top of the stack stays open.
		{ ["config a", "next", "set x 1", REJECTED], 3, 0 },

		// An entry without a config block around it is a block like any other.
		{ ["edit 1", REJECTED], 1, 0 },

		// The index of the last line is the length of the send: everything before it is followed.
		{ ["config a", "end"], 2, 2 },
		{ ["config a"], 1, 0 },

		// The block commands are recognised in any case.
		{ ["CONFIG a", "set x 1", REJECTED], 2, 0 },
		{ ["config a", "END", "config b", REJECTED], 3, 2 },
		{ ["config a", "end", "EDIT 1", REJECTED], 3, 2 },
		{ ["edit 1", "NEXT", "edit 2", REJECTED], 3, 2 },

		// An index that is not one of the lines (or the end of the send) says nothing.
		{ ["config a", "end"], -1, null },
		{ ["config a", "end"], 3, null },
	};

	/// <summary>Gets the prompts and whether each shows an open block.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, bool> PromptCases() => new()
	{
		{ "FGT-01 #", false },
		{ "FGT-01 $", false },
		{ "FGT-01 (port1) #", true },
		{ "FGT-01 (global) $", true },
		{ "FGT-01 (system) (interface) #", true },
		{ "FGT-01 (port1) # ", true },
		{ "FGT-01 (vdom1) #", true },

		// No prompt was read, a terminator without a name, a context that is not separated from the name, and a context that is not at the end.
		{ string.Empty, false },
		{ "(port1) #", false },
		{ "FGT-01(port1) #", false },
		{ "FGT-01 (port1) # more", false },
		{ "FGT-01 () #", false },
	};

	/// <summary>
	/// Verifies the count for each nesting case, including blocks nested to any depth.
	/// </summary>
	/// <param name="lines">The lines of the send; the last one is rejected, except in the rows that name an index of their own.</param>
	/// <param name="rejectedIndex">The index of the rejected line.</param>
	/// <param name="expected">The number of lines before the outermost open block, or <see langword="null"/>.</param>
	[Theory]
	[MemberData(nameof(NestingCases))]
	public void LinesBeforeOutermostOpenBlock_WithNestedBlocks_CountsTheLinesBeforeTheOutermostOpenOne(string[] lines, int rejectedIndex, int? expected)
	{
		// Arrange

		// Act
		int? count = FortinetBlocks.LinesBeforeOutermostOpenBlock(lines, rejectedIndex);

		// Assert
		Assert.Equal(expected, count);
	}

	/// <summary>Gets the depth cases of the kept session tests: the lines (the last one is rejected), the index of the rejected line, and how many lines are left after the abort.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string[], int, int> SessionDepthCases() => new()
	{
		// No block open: every earlier line (none here) is on the device.
		{ [REJECTED], 0, 0 },

		// The rejected line is inside an edit inside a config block that the send opened: nothing before it survives.
		{ ["config system interface", "edit port1", "set alias x", REJECTED], 3, 0 },

		// A block that ended with end before the block that held the rejected line stays applied.
		{ ["config system dns", "set primary 1.1.1.1", "end", "config system interface", "edit port1", REJECTED], 5, 3 },

		// A next closes the edit, but the config block around it is still open: an abort discards the earlier entries too.
		{ ["config system interface", "edit port1", "set alias x", "next", "edit port2", REJECTED], 5, 0 },

		// Two complete blocks, then a third that holds the rejected line.
		{ ["config system interface", "edit port1", "set alias x", "next", "end", "config system dns", "set primary 1.1.1.1", REJECTED], 7, 5 },

		// A block that was opened and closed has no effect on the count, whatever it held.
		{ ["config system dns", "set primary 1.1.1.1", "end", "config system dns", "set secondary 1.0.0.1", "end", REJECTED], 6, 6 },
	};

	/// <summary>Gets the abbreviation cases of the kept session tests: the lines (the last one is rejected), the index of the rejected line, and the count, or <see langword="null"/> when it is not known.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string[], int, int?> SessionAbbreviationCases() => new()
	{
		// FortiOS accepts command abbreviations; a first word that may be a block command in disguise makes the depth unknown.
		{ ["conf system dns", "set primary 1.1.1.1", REJECTED], 2, null },
		{ ["config system interface", "ed port1", "set alias x", REJECTED], 3, null },
		{ ["config system dns", "set primary 1.1.1.1", "en", REJECTED], 3, null },
		{ ["config system interface", "edit port1", "nex", REJECTED], 3, null },
		{ ["config system interface", "edit port1", "abo", REJECTED], 3, null },
		{ ["config system dns", "ex", REJECTED], 2, null },
		{ ["qu", REJECTED], 1, null },
		{ ["CONF system dns", REJECTED], 1, null },
		{ ["config system dns", "set primary 1.1.1.1", "end", "  Ed port1", REJECTED], 4, null },

		// A first word that only starts with a keyword, a single character, and the other verbs are followed as before.
		{ ["configure x", "set a 1", REJECTED], 2, 2 },
		{ ["c", "e", "n", REJECTED], 3, 3 },
		{ ["set primary 1.1.1.1", "unset x", "show system status", "get system status", "select 1", "append x 1", "delete 1", "purge", "rename a to b", "clone a to b", "move 1 after 2", REJECTED], 11, 11 },

		// Only the lines before the rejected one are looked at.
		{ [REJECTED, "conf system dns"], 0, 0 },

		// The exact commands are still followed, in any case.
		{ ["CONFIG system dns", "set primary 1.1.1.1", "END", REJECTED], 3, 3 },
	};

	/// <summary>
	/// Verifies the depth cases of the kept session tests on the model itself: the same lines give the same count whether the model or the session is asked.
	/// </summary>
	/// <param name="lines">The lines of the send; the last one is rejected.</param>
	/// <param name="rejectedIndex">The index of the rejected line.</param>
	/// <param name="expected">The number of lines before the outermost open block.</param>
	[Theory]
	[MemberData(nameof(SessionDepthCases))]
	public void LinesBeforeOutermostOpenBlock_WithTheDepthCasesOfTheSessionTests_GivesTheSameCount(string[] lines, int rejectedIndex, int expected)
	{
		// Arrange

		// Act
		int? count = FortinetBlocks.LinesBeforeOutermostOpenBlock(lines, rejectedIndex);

		// Assert
		Assert.Equal(expected, count);
	}

	/// <summary>
	/// Verifies that a first word that may be a block command in disguise (a shortened form, in any case) or a command that leaves the block makes the count unknown, and that
	/// the exact commands and the other verbs are followed.
	/// </summary>
	/// <param name="lines">The lines of the send; the last one is rejected.</param>
	/// <param name="rejectedIndex">The index of the rejected line.</param>
	/// <param name="expected">The count, or <see langword="null"/> when it is not known.</param>
	[Theory]
	[MemberData(nameof(SessionAbbreviationCases))]
	public void LinesBeforeOutermostOpenBlock_WithAnAbbreviatedCommand_IsUnknown(string[] lines, int rejectedIndex, int? expected)
	{
		// Arrange

		// Act
		int? count = FortinetBlocks.LinesBeforeOutermostOpenBlock(lines, rejectedIndex);

		// Assert
		Assert.Equal(expected, count);
	}

	/// <summary>
	/// Verifies that a line of the send that leaves the block itself (<c>abort</c>, <c>exit</c>, <c>quit</c>) makes the count unknown, in any case.
	/// </summary>
	/// <param name="leaving">The line that leaves the block.</param>
	[Theory]
	[InlineData("abort")]
	[InlineData("ABORT")]
	[InlineData("exit")]
	[InlineData("Quit")]
	[InlineData("  abort")]
	public void LinesBeforeOutermostOpenBlock_WithALineThatLeavesTheBlock_IsUnknown(string leaving)
	{
		// Arrange
		string[] lines = ["config system interface", leaving, "config system dns", REJECTED];

		// Act
		int? count = FortinetBlocks.LinesBeforeOutermostOpenBlock(lines, 3);

		// Assert
		Assert.Null(count);
	}

	/// <summary>
	/// Verifies that a block keyword followed by arguments is followed by its first word only, and that a tab separates the words as a blank does.
	/// </summary>
	[Fact]
	public void LinesBeforeOutermostOpenBlock_WithArgumentsAndTabs_FollowsTheFirstWord()
	{
		// Arrange
		string[] lines = ["config\tsystem\tdns", "set primary 1.1.1.1", "end", "edit\tport1", REJECTED];

		// Act
		int? count = FortinetBlocks.LinesBeforeOutermostOpenBlock(lines, 4);

		// Assert
		Assert.Equal(3, count);
	}

	/// <summary>
	/// Verifies that a missing list of lines is refused.
	/// </summary>
	[Fact]
	public void LinesBeforeOutermostOpenBlock_WithNullLines_ThrowsArgumentNullException()
	{
		// Arrange
		string[]? lines = null;

		// Act
		Exception? failure = Record.Exception(() => FortinetBlocks.LinesBeforeOutermostOpenBlock(lines!, 0));

		// Assert
		Assert.IsType<ArgumentNullException>(failure);
	}

	/// <summary>
	/// Verifies which prompts show an open block: a parenthesized context before the terminator, separated from the name by white space.
	/// </summary>
	/// <param name="prompt">The prompt.</param>
	/// <param name="expected">Whether it shows an open block.</param>
	[Theory]
	[MemberData(nameof(PromptCases))]
	public void ShowsBlock_WithAPrompt_SaysWhetherAContextIsOpen(string prompt, bool expected)
	{
		// Arrange

		// Act
		bool shows = FortinetBlocks.ShowsBlock(prompt);

		// Assert
		Assert.Equal(expected, shows);
	}

	/// <summary>
	/// Verifies that a missing prompt is refused.
	/// </summary>
	[Fact]
	public void ShowsBlock_WithNullPrompt_ThrowsArgumentNullException()
	{
		// Arrange
		string? prompt = null;

		// Act
		Exception? failure = Record.Exception(() => FortinetBlocks.ShowsBlock(prompt!));

		// Assert
		Assert.IsType<ArgumentNullException>(failure);
	}
}
