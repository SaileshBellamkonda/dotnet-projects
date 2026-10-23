// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the text clean-up every chunk of device output goes through: line feeds, escape sequences, backspaces, and the single-line rule for commands.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalTextCleanupTests
{
	/// <summary>
	/// Verifies that the sequences devices send around a prompt are removed and the text is kept.
	/// </summary>
	/// <param name="input">The raw text.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("\u001b[?2004hprompt$ ", "prompt$ ")]
	[InlineData("\u001b[?2004lout\u001b[?2004h", "out")]
	[InlineData("\u001b[31mred\u001b[0m", "red")]
	[InlineData("\u001b[1;32mbold green\u001b[m", "bold green")]
	[InlineData("\u001b[2Kline\u001b[K", "line")]
	[InlineData("\u001b[10;20Hx", "x")]
	[InlineData("\u001b[6n", "")]
	[InlineData("\u001b[?25lhidden\u001b[?25h", "hidden")]
	[InlineData("a\u001b[3Db", "ab")]
	[InlineData("plain", "plain")]
	public void RemoveEscapeSequences_WithCommonSequences_RemovesThemAndKeepsTheText(string input, string expected)
	{
		// Act
		string result = TerminalText.RemoveEscapeSequences(input, "\n");

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that the expanded length is checked against the limit before the expanded text is built.
	/// </summary>
	[Fact]
	public void RemoveEscapeSequences_WhenTheExpansionWouldPassTheLimit_ThrowsBeforeBuildingTheText()
	{
		// Arrange
		string input = string.Concat(Enumerable.Repeat("\u001b[64L", 100));

		// Act
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(() => TerminalText.RemoveEscapeSequences(input, "\n", 1000));

		// Assert
		Assert.Equal(1000, exception.Limit);
	}

	/// <summary>
	/// Verifies the backspace helpers.
	/// </summary>
	[Fact]
	public void RemoveBackspaces_RemovesEveryBackspaceAndContainsBackspaceFindsThem()
	{
		// Act and Assert
		Assert.Equal("show clock", TerminalText.RemoveBackspaces("sho\bw clock\b"));
		Assert.True(TerminalText.ContainsBackspace("a\bb"));
		Assert.False(TerminalText.ContainsBackspace("ab"));
	}

	/// <summary>
	/// Verifies the last line helper.
	/// </summary>
	/// <param name="input">The text.</param>
	/// <param name="expected">The unfinished last line.</param>
	[Theory]
	[InlineData("one\ntwo\nrouter#", "router#")]
	[InlineData("router#", "router#")]
	[InlineData("one\n", "")]
	public void LastLine_ReturnsTheTextAfterTheLastLineBreak(string input, string expected)
	{
		// Act
		string result = TerminalText.LastLine(input);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies which texts are one line of printable text: a tab and a trailing line break pass, every other control character does not.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether it is a single line.</param>
	[Theory]
	[InlineData("show version", true)]
	[InlineData("show version\n", true)]
	[InlineData("show version\r\n", true)]
	[InlineData("ntp\tserver", true)]
	[InlineData("a\nb", false)]
	[InlineData("a\rb", false)]
	[InlineData("a\0b", false)]
	[InlineData("a\u001bb", false)]
	[InlineData("a\u0003b", false)]
	[InlineData("a\u007fb", false)]
	[InlineData("a\u0085b", false)]
	[InlineData("", true)]
	public void IsSingleLine_AcceptsATabAndATrailingLineBreakAndNothingElseThatIsAControlCharacter(string text, bool expected)
	{
		// Act
		bool result = CommandText.IsSingleLine(text);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a refused command is reported without quoting it.
	/// </summary>
	[Fact]
	public void ThrowIfNotSingleLine_WithAControlCharacter_ThrowsWithoutQuotingTheCommand()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => CommandText.ThrowIfNotSingleLine("enable secret topsecret\u0003", "command"));

		// Assert
		Assert.Equal("command", exception.ParamName);
		Assert.DoesNotContain("topsecret", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that configuration input is judged line by line and the failure names the number of the line.
	/// </summary>
	[Fact]
	public void ThrowIfInvalidConfigInput_WithABadLineAfterGoodOnes_NamesTheLineNumberAndNotTheLine()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(
			() => CommandText.ThrowIfInvalidConfigInput(["hostname a", "password topsecret\nsecond", "end"], new ConfigOptions()));

		// Assert
		Assert.Contains("number 2", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("topsecret", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null line and a bad configuration mode command are refused too.
	/// </summary>
	[Fact]
	public void ThrowIfInvalidConfigInput_WithANullLineOrABadModeCommand_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(() => CommandText.ThrowIfInvalidConfigInput(["a", null!], new ConfigOptions()));
		Assert.Throws<ArgumentException>(() => CommandText.ThrowIfInvalidConfigInput(["a"], new ConfigOptions { ConfigModeCommand = "conf\nt" }));
	}
}
