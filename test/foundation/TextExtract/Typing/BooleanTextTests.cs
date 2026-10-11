// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the Boolean words of the <c>bool</c> type (section 5.1 of the TextExtract specification): eight words in ASCII letters of either case, nothing folded from
/// other scripts, nothing trimmed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BooleanTextTests
{
	private static readonly string[] TRUE_WORDS = ["true", "yes", "on", "enabled"];

	private static readonly string[] FALSE_WORDS = ["false", "no", "off", "disabled"];

	private static readonly (string[] Words, bool Value)[] WORD_SETS = [(TRUE_WORDS, true), (FALSE_WORDS, false)];

	/// <summary>Every word with every letter in upper case, with alternating case, and with the first letter only in upper case reads to its value.</summary>
	[Fact]
	public void TryParse_EveryWordInEveryCaseShape_ReturnsItsValue()
	{
		foreach ((string[] words, bool expected) in WORD_SETS)
		{
			foreach (string word in words)
			{
				string alternating = string.Concat(word.Select(static (c, index) => index % 2 == 0 ? char.ToUpperInvariant(c) : c));
				string[] shapes = [word, word.ToUpperInvariant(), alternating, char.ToUpperInvariant(word[0]) + word[1..]];
				foreach (string shape in shapes)
				{
					// Act
					bool parsed = BooleanText.TryParse(shape, out bool value);

					// Assert
					Assert.True(parsed, shape);
					Assert.Equal(expected, value);
				}
			}
		}
	}

	/// <summary>A letter of another script that a culture-aware or ordinal-ignore-case comparison could fold to an ASCII letter does not match, and a character that differs from a letter only in bit 5 does not either.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("ye\u017F")]
	[InlineData("d\u0131sabled")]
	[InlineData("o\u212A")]
	[InlineData("tru\u00E9")]
	[InlineData("tr\u00FCe")]
	[InlineData("TRU@")]
	[InlineData("yE[")]
	[InlineData("\u0000n")]
	[InlineData("tru\u0000")]
	[InlineData("on\u0000")]
	public void TryParse_LookAlikeCharacters_ReturnsFalse(string text)
	{
		// Arrange & Act
		bool parsed = BooleanText.TryParse(text, out bool value);

		// Assert
		Assert.False(parsed);
		Assert.False(value);
	}

	/// <summary>The empty text, a number, a word with white space and a word cut or extended by one letter are refused.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("1")]
	[InlineData("0")]
	[InlineData(" on")]
	[InlineData("on ")]
	[InlineData("yes\n")]
	[InlineData("tru")]
	[InlineData("truee")]
	[InlineData("fals")]
	[InlineData("falsee")]
	[InlineData("enable")]
	[InlineData("enabledd")]
	[InlineData("disable")]
	[InlineData("o")]
	[InlineData("offf")]
	public void TryParse_NotAWord_ReturnsFalse(string text)
	{
		// Arrange & Act
		bool parsed = BooleanText.TryParse(text, out bool value);

		// Assert
		Assert.False(parsed);
		Assert.False(value);
	}

	/// <summary>The canonical text of a value is one of two constant strings, so a typed cell allocates none.</summary>
	[Fact]
	public void Format_Values_ReturnsTheConstantStrings()
	{
		// Arrange & Act
		string yes = BooleanText.Format(true);
		string no = BooleanText.Format(false);

		// Assert
		Assert.Same(BooleanText.TRUE_TEXT, yes);
		Assert.Same(BooleanText.FALSE_TEXT, no);
		Assert.Equal("true", yes);
		Assert.Equal("false", no);
	}
}
