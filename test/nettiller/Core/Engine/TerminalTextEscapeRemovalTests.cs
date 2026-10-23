// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the removal of terminal control sequences by <see cref="TerminalText.RemoveEscapeSequences"/>: which sequences are taken out, how the insert-line expansion behaves, and how
/// the output limit applies. The sequences are written without their leading escape character so that a row reads as the part that follows it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property test reproducible; nothing here is security related.")]
public sealed class TerminalTextEscapeRemovalTests
{
	private const string ESC = "\u001b";

	private const char ESC_CHAR = '\u001b';

	/// <summary>
	/// Verifies that each control sequence a device is known to print is removed and the text on both sides of it is kept.
	/// </summary>
	/// <param name="sequence">The sequence without its escape character.</param>
	[Theory]
	[InlineData("[A")]
	[InlineData("[3A")]
	[InlineData("[2B")]
	[InlineData("[12C")]
	[InlineData("[1D")]
	[InlineData("[3D")]
	[InlineData("[12D")]
	[InlineData("[1;1H")]
	[InlineData("[10;20H")]
	[InlineData("[J")]
	[InlineData("[2J")]
	[InlineData("[K")]
	[InlineData("[2K")]
	[InlineData("[1M")]
	[InlineData("[c")]
	[InlineData("[?7h")]
	[InlineData("[?25h")]
	[InlineData("[?2004h")]
	[InlineData("[?1l")]
	[InlineData("[?7l")]
	[InlineData("[?12l")]
	[InlineData("[?25l")]
	[InlineData("[?1049l")]
	[InlineData("[?2004l")]
	[InlineData("[m")]
	[InlineData("[0m")]
	[InlineData("[1m")]
	[InlineData("[4m")]
	[InlineData("[7m")]
	[InlineData("[00m")]
	[InlineData("[31m")]
	[InlineData("[91m")]
	[InlineData("[100m")]
	[InlineData("[1;32m")]
	[InlineData("[6n")]
	[InlineData("[5;20r")]
	public void RemoveEscapeSequences_WithAKnownSequence_RemovesItAndKeepsTheSurroundingText(string sequence)
	{
		// Arrange
		string text = "a" + ESC + sequence + "b";

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal("ab", result);
	}

	/// <summary>
	/// Verifies that text without an escape character is returned as it is, including line ends and other control characters.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("plain text")]
	[InlineData("a\r\nb\rc\nd")]
	[InlineData("tab\there bell\a del\u007f")]
	public void RemoveEscapeSequences_WithoutAnEscapeCharacter_ReturnsTheTextUnchanged(string text)
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n");

		// Assert
		Assert.Equal(text, result);
	}

	/// <summary>
	/// Verifies that for random printable text with known sequences between the pieces, removal leaves the pieces in their order and nothing else.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithKnownSequencesBetweenRandomTextPieces_LeavesThePiecesInOrder()
	{
		// Arrange
		string[] sequences = ["[A", "[3A", "[12C", "[1;1H", "[2J", "[K", "[1M", "[c", "[?25h", "[?2004l", "[0m", "[1;32m", "[6n", "[5;20r", "[12D"];
		const string ALPHABET = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:;#$%()<>-_=+/\\|~!?'\"";
		Random random = new(20260101);

		for (int round = 0; round < 200; round++)
		{
			StringBuilder input = new();
			StringBuilder expected = new();
			int pieces = random.Next(1, 8);
			for (int piece = 0; piece < pieces; piece++)
			{
				int length = random.Next(0, 12);
				for (int i = 0; i < length; i++)
				{
					char c = ALPHABET[random.Next(ALPHABET.Length)];
					input.Append(c);
					expected.Append(c);
				}

				input.Append(ESC_CHAR).Append(sequences[random.Next(sequences.Length)]);
			}

			// Act
			string result = TerminalText.RemoveEscapeSequences(input.ToString(), "\n");

			// Assert
			Assert.Equal(expected.ToString(), result);
		}
	}

	/// <summary>
	/// Verifies that long text without any expansion is returned whatever the limit says: the limit guards expansion, and the engine bounds the plain text elsewhere.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithLongPlainTextAndASmallLimit_ReturnsTheText()
	{
		// Arrange
		string text = new('x', 1_000_000);

		// Act
		string result = TerminalText.RemoveEscapeSequences(text, "\n", 10);

		// Assert
		Assert.Equal(text, result);
	}

	/// <summary>
	/// Verifies that the arguments are checked: no text and no return string are refused, with the name of the parameter.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithoutTextOrWithoutAReturnString_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException noText = Assert.Throws<ArgumentNullException>(() => TerminalText.RemoveEscapeSequences(null!, "\n"));
		ArgumentNullException noReturn = Assert.Throws<ArgumentNullException>(() => TerminalText.RemoveEscapeSequences("a", null!));

		// Assert
		Assert.Equal("text", noText.ParamName);
		Assert.Equal("enterSequence", noReturn.ParamName);
	}

	/// <summary>
	/// Verifies that the backspace helpers refuse no text.
	/// </summary>
	[Fact]
	public void BackspaceHelpersAndLastLine_WithoutText_ThrowArgumentNullException()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => TerminalText.RemoveBackspaces(null!));
		_ = Assert.Throws<ArgumentNullException>(() => TerminalText.ContainsBackspace(null!));
		_ = Assert.Throws<ArgumentNullException>(() => TerminalText.LastLine(null!));
	}

	/// <summary>
	/// Verifies that only the backspace is taken out: it does not erase the character before it, and the other control characters stay.
	/// </summary>
	[Fact]
	public void RemoveBackspaces_WithOtherControlCharacters_KeepsThem()
	{
		// Act
		string result = TerminalText.RemoveBackspaces("a\ab\tc\u007fd\be");

		// Assert
		Assert.Equal("a\ab\tc\u007fde", result);
	}

	/// <summary>
	/// Verifies that only a line feed ends a line for the last-line helper: a carriage return does not.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The last line.</param>
	[Theory]
	[InlineData("a\rb", "a\rb")]
	[InlineData("a\r\nb", "b")]
	[InlineData("a\r\n", "")]
	public void LastLine_CountsOnlyALineFeedAsALineEnd(string text, string expected)
	{
		// Act
		string result = TerminalText.LastLine(text);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that the next-line escape leaves the return string, so the text of the two lines stays apart.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithANextLineEscape_LeavesTheReturnString()
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences("a" + ESC + "Eb" + ESC + "E", "\r\n");

		// Assert
		Assert.Equal("a\r\nb\r\n", result);
	}

	/// <summary>
	/// Verifies that an insert-line sequence leaves one return string for each line it inserts: one without a count or with zero.
	/// </summary>
	/// <param name="sequence">The sequence without its escape character.</param>
	/// <param name="lines">The number of line breaks it leaves.</param>
	[Theory]
	[InlineData("[L", 1)]
	[InlineData("[0L", 1)]
	[InlineData("[1L", 1)]
	[InlineData("[3L", 3)]
	[InlineData("[3;9L", 3)]
	[InlineData("[64L", 64)]
	public void RemoveEscapeSequences_WithAnInsertLineSequence_LeavesOneReturnStringPerLine(string sequence, int lines)
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences("a" + ESC + sequence + "b", "\n");

		// Assert
		Assert.Equal("a" + new string('\n', lines) + "b", result);
	}

	/// <summary>
	/// Verifies that a sequence which only ends like an insert-line sequence, with a private parameter or an intermediate character, is removed as any other sequence.
	/// </summary>
	/// <param name="sequence">The sequence without its escape character.</param>
	[Theory]
	[InlineData("[?3L")]
	[InlineData("[3 L")]
	public void RemoveEscapeSequences_WithAnotherFunctionThatEndsLikeInsertLine_RemovesIt(string sequence)
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences("a" + ESC + sequence + "b", "\n");

		// Assert
		Assert.Equal("ab", result);
	}

	/// <summary>
	/// Verifies that a count far beyond any number type ends at the output limit.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithAHugeInsertLineCount_ThrowsAtTheLimit()
	{
		// Arrange
		string input = "a" + ESC + "[" + new string('9', 40) + "L";

		// Act
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(() => TerminalText.RemoveEscapeSequences(input, "\n", 500));

		// Assert
		Assert.Equal(500, exception.Limit);
	}

	/// <summary>
	/// Verifies that a huge count stays bounded where no output limit applies: no more lines are inserted than the terminal of a session has rows.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WithAHugeInsertLineCountAndNoLimit_InsertsNoMoreLinesThanTheTerminalHasRows()
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences(ESC + "[2000000000L", "\n");

		// Assert
		Assert.Equal(new TerminalSpec().PtyRows, result.Length);
	}

	/// <summary>
	/// Verifies the edge of the limit for an expanded text: it counts the whole cleaned text with the full length of the return string.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WhenTheExpandedTextHasExactlyTheLimitLength_ReturnsItAndOneLessThrows()
	{
		// Arrange
		string input = "ab" + ESC + "[3L" + "c" + ESC + "[31m";

		// Act
		string result = TerminalText.RemoveEscapeSequences(input, "\r\n", 9);
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(() => TerminalText.RemoveEscapeSequences(input, "\r\n", 8));

		// Assert
		Assert.Equal("ab\r\n\r\n\r\nc", result);
		Assert.Equal(8, exception.Limit);
	}
}
