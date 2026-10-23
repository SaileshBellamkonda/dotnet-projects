// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the line-end normalization of <see cref="TerminalText.ReplaceLineEnds"/> for the inputs where the choice between two readings decides the result: line ends that overlap, a lone
/// carriage return, a separator that is not a line feed, and a platform that names its own line ends.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalTextLineEndTests
{
	private static Regex Sequences(string pattern) => new(pattern, RegexOptions.None, TimeSpan.FromSeconds(5));

	/// <summary>
	/// Verifies that the sequences a platform names replace the built-in ones completely, and that the carriage returns they leave become line breaks.
	/// </summary>
	/// <param name="pattern">The platform expression.</param>
	/// <param name="input">The raw text.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData(@"\r\n", "a\r\r\nb", "a\n\nb")]
	[InlineData(@"\r\n", "a\n\rb", "a\n\nb")]
	[InlineData(@"\r\n", "a\rb", "a\nb")]
	[InlineData(@"\r*\n\r?", "a\r\r\nb", "a\nb")]
	[InlineData(@"\r*\n\r?", "a\n\rb", "a\nb")]
	[InlineData(@"\r*\n\r?", "a\r\n\rb", "a\nb")]
	[InlineData(@"\r*\n\r?", "a\rb", "a\nb")]
	[InlineData(@"\r*\n\r?", "a\n\r\nb", "a\n\nb")]
	public void ReplaceLineEnds_WithThePatternOfAPlatform_AppliesItInsteadOfTheBuiltInSet(string pattern, string input, string expected)
	{
		// Act
		string result = TerminalText.ReplaceLineEnds(input, "\n", Sequences(pattern));

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that the arguments are checked: no text and no separator are refused, with the name of the parameter.
	/// </summary>
	[Fact]
	public void ReplaceLineEnds_WithoutTextOrWithoutASeparator_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException noText = Assert.Throws<ArgumentNullException>(() => TerminalText.ReplaceLineEnds(null!, "\n"));
		ArgumentNullException noSeparator = Assert.Throws<ArgumentNullException>(() => TerminalText.ReplaceLineEnds("a", null!));

		// Assert
		Assert.Equal("text", noText.ParamName);
		Assert.Equal("outputNewLine", noSeparator.ParamName);
	}

	/// <summary>
	/// Verifies that each form of one line end becomes one separator: the captured CR LF and CR CR LF, more returns than that, and a line feed on its own.
	/// </summary>
	/// <param name="input">The raw text.</param>
	[Theory]
	[InlineData("a\r\nb")]
	[InlineData("a\r\r\nb")]
	[InlineData("a\r\r\r\r\nb")]
	[InlineData("a\nb")]
	public void ReplaceLineEnds_WithOneLineEnd_ReturnsOneSeparator(string input)
	{
		// Act
		string result = TerminalText.ReplaceLineEnds(input, "\n");

		// Assert
		Assert.Equal("a\nb", result);
	}

	/// <summary>
	/// Verifies that two line feeds are two line ends, and that a return after a line end breaks the line once more, as the recorded results of a device that sends one have it.
	/// </summary>
	/// <param name="input">The raw text.</param>
	[Theory]
	[InlineData("a\n\nb")]
	[InlineData("a\r\n\r\nb")]
	[InlineData("a\r\n\rb")]
	[InlineData("a\n\rb")]
	public void ReplaceLineEnds_WithTwoLineBreaks_KeepsBoth(string input)
	{
		// Act
		string result = TerminalText.ReplaceLineEnds(input, "\n");

		// Assert
		Assert.Equal("a\n\nb", result);
	}

	/// <summary>
	/// Verifies that each return which belongs to no line end starts a new line, so that a repainted prompt is not glued to the text it covers.
	/// </summary>
	[Fact]
	public void ReplaceLineEnds_WithReturnsThatEndNoLine_BreaksTheLineAtEach()
	{
		// Act
		string result = TerminalText.ReplaceLineEnds("10%\r20%\r\r30%", "\n");

		// Assert
		Assert.Equal("10%\n20%\n\n30%", result);
	}

	/// <summary>
	/// Verifies that a separator other than a line feed replaces the line ends and each return that no line end takes, and that a return the separator holds is not replaced again.
	/// </summary>
	/// <param name="separator">The line separator.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("|", "a|b|c\td||e|")]
	[InlineData("\r\n", "a\r\nb\r\nc\td\r\n\r\ne\r\n")]
	public void ReplaceLineEnds_WithAnotherSeparator_ReplacesTheLineEndsAndTheReturnsTheyLeave(string separator, string expected)
	{
		// Act
		string result = TerminalText.ReplaceLineEnds("a\r\nb\rc\td\n\re\r", separator);

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a match of the platform expression that is empty changes nothing.
	/// </summary>
	[Fact]
	public void ReplaceLineEnds_WithAPatternThatAlsoMatchesNothing_IgnoresTheEmptyMatches()
	{
		// Act
		string result = TerminalText.ReplaceLineEnds("ab\ncd", "|", Sequences(@"\n?"));

		// Assert
		Assert.Equal("ab|cd", result);
	}
}
