// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of which terminal control sequences <see cref="TerminalText.RemoveEscapeSequences"/> takes out. The rule under test is the structure of a control sequence and not a list of known ones: an escape
/// character, a left bracket, any number of parameter characters (0x30 to 0x3F), any number of intermediate characters (0x20 to 0x2F) and one final character (0x40 to 0x7E). Every sequence of that
/// shape is removed, whatever it means, except an insert-line sequence, which has its own tests. The sequences are written without their leading escape character so that a row reads as the part that follows it.
/// </summary>
/// <remarks>
/// <para>
/// The rows that expect text to be kept (a lone escape character, a sequence of another family, an incomplete sequence at the end) are out of scope of the removal. They are pinned only so that no text is lost.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalTextGrammarRemovalTests
{
	private const string ESC = "\u001b";

	// The sequences a device is known to print; each must be removed whatever else the rule covers.
	private static readonly string[] _floorSequences =
	[
		"[A", "[3A", "[2B", "[12C", "[1D", "[3D", "[12D", "[1;1H", "[10;20H", "[J", "[2J", "[K", "[2K", "[1M", "[c",
		"[?7h", "[?25h", "[?2004h", "[?1l", "[?7l", "[?12l", "[?25l", "[?1049l", "[?2004l",
		"[m", "[0m", "[1m", "[4m", "[7m", "[00m", "[31m", "[91m", "[100m", "[1;32m", "[6n", "[5;20r",
	];

	// Well-formed sequences that are not in the list above and do not end in the insert-line character. Colours with several parts, erase variants, cursor movement and position, private modes,
	// reports, and the forms with intermediate characters.
	private static readonly string[] _supersetSequences =
	[
		"[1;31;40m", "[38;5;196m", "[48;2;10;20;30m", "[38;2;255;128;0m", "[0;1;4;31;42m", "[1;2;3;4;5;6;7;8;9;10;11;12;13;14;15;16m", "[38:2::10:20:30m", "[4:3m",
		"[22m", "[39m", "[49m", "[27m", "[5m", "[;m", "[0;m", "[107m", "[1;31m", "[>4;2m",
		"[0K", "[1K", "[0J", "[1J", "[3J", "[?1K", "[?2J", "[X", "[4X", "[P", "[2P", "[@", "[3@", "[1S", "[2T", "[M", "[5M",
		"[5;10f", "[E", "[F", "[G", "[2E", "[3F", "[10G", "[s", "[u", "[2~", "[15~", "[H", "[5H", "[;5H", "[200;300H", "[D", "[5D", "[1;5C", "[5d", "[d", "[5`", "[2e", "[2I", "[Z", "[2Z",
		"[g", "[3g", "[18t", "[8;24;80t", "[r", "[;r", "[1;24r",
		"[?1h", "[?12h", "[?1049h", "[?47h", "[?47l", "[?1000h", "[?1006h", "[?1004l", "[?3h", "[?5l", "[?9001h", "[?1;7h", "[4h", "[4l", "[20h", "[20l",
		"[?6n", "[5n", "[0c", "[>c", "[=c", "[>0c", "[?62;1;2;6;9;15c", "[>q", "[?u", "[=5u", "[>1u",
		"[ q", "[2 q", "[0 q", "[!p", "[\"q", "[2\"q", "[61;1\"p", "[$p", "[?1$p", "[#P", "[#Q", "[2 @", "[ A", "[1;1;2;2$r", "[2;1$|", "[ !q",
	];

	/// <summary>Gets every sequence of the known list.</summary>
	public static TheoryData<string> FloorCases => [.. _floorSequences];

	/// <summary>Gets every well-formed sequence outside the known list.</summary>
	public static TheoryData<string> SupersetCases => [.. _supersetSequences];

	/// <summary>Gets texts that must come back unchanged.</summary>
	public static TheoryData<string> ShapesOutsideTheGrammar =>
	[
		"firstESCplain text",
		"firstESC(Bsecond",
		"firstESC]0;title\asecond",
		"firstESC",
		"firstESC[",
		"firstESC[1;",
		"first\u009b31msecond",
		"a\u009b31mbESC",
	];

	/// <summary>Gets texts that look like sequences but carry no escape character.</summary>
	public static TheoryData<string> SequenceLikeTexts => ["", "plain", "[31mred[0m", "[?1049h", "^[[2J", "a[2Lb", "1;31m", "\u009b31mred", "[1;", "[ q"];

	private static string Raw(string text) => text.Replace("ESC", ESC, StringComparison.Ordinal);

	private static bool IsWellFormed(string sequence)
	{
		if (sequence.Length < 2 || sequence[0] != '[')
		{
			return false;
		}

		int index = 1;
		while (index < sequence.Length && sequence[index] is >= '0' and <= '?')
		{
			index++;
		}

		while (index < sequence.Length && sequence[index] is >= ' ' and <= '/')
		{
			index++;
		}

		return index == sequence.Length - 1 && sequence[index] is >= '@' and <= '~';
	}

	/// <summary>
	/// Verifies that each sequence a device is known to print is removed and the text on both sides of it is kept.
	/// </summary>
	/// <param name="sequence">The sequence without its escape character.</param>
	[Theory]
	[MemberData(nameof(FloorCases))]
	public void RemoveEscapeSequences_WithAKnownSequence_RemovesItAndKeepsTheSurroundingText(string sequence)
	{
		// Arrange
		string text = "first" + ESC + sequence + "second";

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal("firstsecond", result);
	}

	/// <summary>
	/// Verifies that a well-formed sequence is removed whether or not a list of known sequences holds it: colours with several parts, erase variants, cursor movement and position, private modes, reports, and
	/// the forms with intermediate characters.
	/// </summary>
	/// <param name="sequence">The sequence without its escape character.</param>
	[Theory]
	[MemberData(nameof(SupersetCases))]
	public void RemoveEscapeSequences_WithAWellFormedSequenceOutsideTheKnownList_RemovesItAndKeepsTheSurroundingText(string sequence)
	{
		// Arrange
		string text = "first" + ESC + sequence + "second";

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal("firstsecond", result);
	}

	/// <summary>
	/// Verifies that the number of parameters does not matter: a sequence with a long list of them is removed as one sequence.
	/// </summary>
	/// <param name="parameterCount">How many parameters the sequence carries.</param>
	[Theory]
	[InlineData(16)]
	[InlineData(300)]
	[InlineData(5000)]
	public void RemoveEscapeSequences_WithALongParameterList_RemovesItAndKeepsTheSurroundingText(int parameterCount)
	{
		// Arrange
		string text = "first" + ESC + "[" + string.Join(';', Enumerable.Range(1, parameterCount)) + "m" + "second";

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal("firstsecond", result);
	}

	/// <summary>
	/// Verifies that the size of a number does not matter either: parameters with thousands of digits, far beyond any integer type, are removed with the sequence.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithVeryLongNumbers_RemovesTheSequence()
	{
		// Arrange
		string text = "first" + ESC + "[" + new string('9', 5000) + ";" + new string('8', 5000) + "H" + "second";

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal("firstsecond", result);
	}

	/// <summary>
	/// Verifies that sequences next to each other, and at the start or the end of the text, are all removed and nothing else.
	/// </summary>
	/// <param name="text">The text, with ESC for the escape character.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("ESC[1;31;40m", "")]
	[InlineData("ESC[1;31;40mESC[0KESC[?1hESC[38;5;196m", "")]
	[InlineData("ESC[1;31;40mtextESC[0K", "text")]
	[InlineData("aESC[1;31;40mESC[0KESC[?1hESC[38;5;196mb", "ab")]
	[InlineData("ESC[?1hESC[?12hx", "x")]
	public void RemoveEscapeSequences_WithSequencesNextToEachOtherOrAtTheEdges_RemovesThemAll(string text, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		string result = TerminalText.RemoveEscapeSequences(Raw(text), "\n");

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a sequence ends at its final character: digits, semicolons and letters right after it are text and stay.
	/// </summary>
	/// <param name="text">The text, with ESC for the escape character.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("aESC[m123b", "a123b")]
	[InlineData("aESC[1;2m;3Hb", "a;3Hb")]
	[InlineData("aESC[?1h 25hb", "a 25hb")]
	[InlineData("aESC[2 q1b", "a1b")]
	[InlineData("aESC[0K;1b", "a;1b")]
	[InlineData("aESC[AEb", "aEb")]
	[InlineData("aESC[1;31;40m[0mb", "a[0mb")]
	[InlineData("aESC[38;5;196m;5;1mb", "a;5;1mb")]
	public void RemoveEscapeSequences_WithTextRightAfterTheFinalCharacter_KeepsThatText(string text, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		string result = TerminalText.RemoveEscapeSequences(Raw(text), "\n");

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that text which only looks like a control sequence, because it has no escape character in front of it, is never touched.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(SequenceLikeTexts))]
	public void RemoveEscapeSequences_WithSequenceLikeTextAndNoEscapeCharacter_ReturnsTheTextUnchanged(string text)
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal(text, result);
	}

	/// <summary>
	/// Verifies that what is neither a complete control sequence nor the next-line escape is left as it is.
	/// </summary>
	/// <param name="text">The text, with ESC for the escape character.</param>
	[Theory]
	[MemberData(nameof(ShapesOutsideTheGrammar))]
	public void RemoveEscapeSequences_WithTextThatIsNoSequence_ReturnsItUnchanged(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		string result = TerminalText.RemoveEscapeSequences(Raw(text), "\n");

		// Assert
		Assert.Equal(Raw(text), result);
	}

	/// <summary>
	/// Verifies that an escape character in front of a sequence stays, and that next-line escapes among removed sequences still break the line.
	/// </summary>
	/// <param name="text">The text, with ESC for the escape character.</param>
	/// <param name="expected">The cleaned text, with ESC for the escape character.</param>
	[Theory]
	[InlineData("aESCESC[mb", "aESCb")]
	[InlineData("aESC[31mESCEESC[0mb", "a\nb")]
	[InlineData("ESCEESCE", "\n\n")]
	public void RemoveEscapeSequences_WithSequencesAroundOtherEscapes_CleansEachOnItsOwn(string text, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string result = TerminalText.RemoveEscapeSequences(Raw(text), "\n");

		// Assert
		Assert.Equal(Raw(expected), result);
	}

	/// <summary>
	/// Verifies the rows of this class themselves: every sequence is well formed, no sequence is listed twice, the extra rows are outside the known list, and none of them ends in the insert-line character.
	/// </summary>
	[Fact]
	public void SequenceRows_WhenListed_AreWellFormedDistinctAndOutsideTheKnownList()
	{
		// Arrange
		string[] all = [.. _floorSequences, .. _supersetSequences];

		// Act
		string[] malformed = [.. all.Where(static sequence => !IsWellFormed(sequence))];
		string[] listedTwice = [.. all.GroupBy(static sequence => sequence, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(static group => group.Key)];
		string[] insertLine = [.. _supersetSequences.Where(static sequence => sequence[^1] == 'L')];

		// Assert
		Assert.Empty(malformed);
		Assert.Empty(listedTwice);
		Assert.Empty(insertLine);
		Assert.True(_supersetSequences.Length >= 60);
	}
}
