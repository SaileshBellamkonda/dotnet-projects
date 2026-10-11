// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <see cref="CharacterSet"/>, the coarse set of characters that the backtracking check compares: the classes that must
/// stay apart (<c>\s</c> and <c>\S</c>, <c>\d</c> and <c>\D</c>, <c>\w</c> and <c>\W</c>) also above ASCII, and the operations.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CharacterSetTests
{
	private const int LETTER_ABOVE_ASCII = 0x00E9;
	private const int DIGIT_ABOVE_ASCII = 0x0663;
	private const int SPACE_ABOVE_ASCII = 0x00A0;
	private const int SYMBOL_ABOVE_ASCII = 0x20AC;
	private const int OTHER_LETTER_ABOVE_ASCII = 0x00EB;

	private static CharacterSet Everything => CharacterSet.Dot.Union(CharacterSet.Of('\n'));

	/// <summary>A class and its complement share no character and together hold every character.</summary>
	/// <param name="name">The name of the class.</param>
	[Theory]
	[InlineData("digit")]
	[InlineData("word")]
	[InlineData("space")]
	public void Class_AndItsComplement_ArePartsOfEveryCharacter(string name)
	{
		// Arrange
		CharacterSet set = name switch
		{
			"digit" => CharacterSet.Digit,
			"word" => CharacterSet.Word,
			_ => CharacterSet.Space,
		};
		CharacterSet complement = set.Complement();

		// Act & Assert
		Assert.False(set.Intersects(complement));
		Assert.Equal(Everything, set.Union(complement));
		Assert.Equal(set, complement.Complement());
		Assert.NotEqual(CharacterSet.Empty, set);
	}

	/// <summary>The classes hold the characters of their category, ASCII and above.</summary>
	[Fact]
	public void Classes_HoldTheCharactersOfTheirCategory()
	{
		// Arrange
		CharacterSet letter = CharacterSet.Of((char)LETTER_ABOVE_ASCII);
		CharacterSet digit = CharacterSet.Of((char)DIGIT_ABOVE_ASCII);
		CharacterSet space = CharacterSet.Of((char)SPACE_ABOVE_ASCII);
		CharacterSet symbol = CharacterSet.Of((char)SYMBOL_ABOVE_ASCII);

		// Act & Assert
		Assert.True(CharacterSet.Word.Intersects(letter));
		Assert.True(CharacterSet.Word.Intersects(digit));
		Assert.False(CharacterSet.Word.Intersects(space));
		Assert.False(CharacterSet.Word.Intersects(symbol));
		Assert.True(CharacterSet.Digit.Intersects(digit));
		Assert.False(CharacterSet.Digit.Intersects(letter));
		Assert.True(CharacterSet.Space.Intersects(space));
		Assert.False(CharacterSet.Space.Intersects(symbol));
		Assert.True(CharacterSet.Space.Complement().Intersects(symbol));
		Assert.True(CharacterSet.Word.Complement().Intersects(symbol));
		Assert.True(CharacterSet.Digit.Intersects(CharacterSet.Of('7')));
		Assert.False(CharacterSet.Digit.Intersects(CharacterSet.Of('x')));
		Assert.True(CharacterSet.Word.Intersects(CharacterSet.Of('_')));
		Assert.False(CharacterSet.Word.Intersects(CharacterSet.Of('-')));
		Assert.True(CharacterSet.Space.Intersects(CharacterSet.Of('\t')));
		Assert.True(CharacterSet.Space.Intersects(CharacterSet.Of('\n')));
		Assert.False(CharacterSet.Space.Intersects(CharacterSet.Of('x')));
	}

	/// <summary>The dot holds every character except the line feed.</summary>
	[Fact]
	public void Dot_HoldsEveryCharacterExceptTheLineFeed()
	{
		// Arrange & Act & Assert
		Assert.False(CharacterSet.Dot.Intersects(CharacterSet.Of('\n')));
		Assert.True(CharacterSet.Dot.Intersects(CharacterSet.Of('\r')));
		Assert.True(CharacterSet.Dot.Intersects(CharacterSet.Of('a')));
		Assert.True(CharacterSet.Dot.Intersects(CharacterSet.Space));
		Assert.True(CharacterSet.Dot.Intersects(CharacterSet.Of((char)SYMBOL_ABOVE_ASCII)));
		Assert.Equal(Everything, CharacterSet.Dot.Union(CharacterSet.Of('\n')));
	}

	/// <summary>A range holds its ASCII characters and the probes above ASCII that fall into it; a reversed range is empty.</summary>
	[Fact]
	public void Range_HoldsTheCharactersBetweenItsEnds()
	{
		// Arrange
		CharacterSet lower = CharacterSet.Range('a', 'f');

		// Act & Assert
		Assert.True(lower.Intersects(CharacterSet.Of('a')));
		Assert.True(lower.Intersects(CharacterSet.Of('f')));
		Assert.False(lower.Intersects(CharacterSet.Of('g')));
		Assert.False(lower.Intersects(CharacterSet.Of('A')));
		Assert.True(CharacterSet.Range('0', '9').Intersects(CharacterSet.Digit));
		Assert.Equal(CharacterSet.Empty, CharacterSet.Range('z', 'a'));
		Assert.Equal(CharacterSet.Empty, CharacterSet.Range((char)0x100, (char)0x200));
		Assert.True(CharacterSet.Range((char)0x00C0, (char)0x00FF).Intersects(CharacterSet.Of((char)LETTER_ABOVE_ASCII)));
		Assert.Equal(Everything, CharacterSet.Range('\0', (char)0xFFFF));
	}

	/// <summary>Two different literal characters above ASCII share nothing, and one character shares its set with itself.</summary>
	[Fact]
	public void Of_DifferentCharactersAboveAscii_ShareNothing()
	{
		// Arrange
		CharacterSet letter = CharacterSet.Of((char)LETTER_ABOVE_ASCII);
		CharacterSet otherLetter = CharacterSet.Of((char)OTHER_LETTER_ABOVE_ASCII);

		// Act & Assert
		Assert.False(letter.Intersects(otherLetter));
		Assert.True(letter.Intersects(CharacterSet.Of((char)LETTER_ABOVE_ASCII)));
		Assert.False(CharacterSet.Of((char)DIGIT_ABOVE_ASCII).Intersects(letter));
		Assert.True(CharacterSet.Word.Intersects(otherLetter));
		Assert.False(CharacterSet.Word.Complement().Intersects(otherLetter));
	}

	/// <summary>A character read as case-insensitive holds both its cases, ASCII or above; a character without a case holds only itself.</summary>
	[Fact]
	public void OfIgnoringCase_Character_HoldsBothCases()
	{
		// Arrange
		CharacterSet lower = CharacterSet.OfIgnoringCase('a');
		CharacterSet accented = CharacterSet.OfIgnoringCase((char)LETTER_ABOVE_ASCII);

		// Act & Assert
		Assert.Equal(CharacterSet.Of('a').Union(CharacterSet.Of('A')), lower);
		Assert.Equal(lower, CharacterSet.OfIgnoringCase('A'));
		Assert.True(accented.Intersects(CharacterSet.Of((char)(LETTER_ABOVE_ASCII - 0x20))));
		Assert.False(accented.Intersects(CharacterSet.Of((char)OTHER_LETTER_ABOVE_ASCII)));
		Assert.Equal(CharacterSet.Of('7'), CharacterSet.OfIgnoringCase('7'));
		Assert.Equal(CharacterSet.Of('-'), CharacterSet.OfIgnoringCase('-'));
	}

	/// <summary>Folding a set adds the other case of each ASCII letter in it and leaves everything else alone.</summary>
	[Fact]
	public void FoldCase_Set_AddsTheOtherCaseOfEachAsciiLetter()
	{
		// Arrange
		CharacterSet folded = CharacterSet.Range('a', 'c').Union(CharacterSet.Of('X')).Union(CharacterSet.Of('5')).FoldCase();

		// Act & Assert
		Assert.Equal(CharacterSet.Range('a', 'c').Union(CharacterSet.Range('A', 'C')).Union(CharacterSet.Of('X')).Union(CharacterSet.Of('x')).Union(CharacterSet.Of('5')), folded);
		Assert.Equal(CharacterSet.Digit, CharacterSet.Digit.FoldCase());
		Assert.Equal(CharacterSet.Word, CharacterSet.Word.FoldCase());
		Assert.Equal(CharacterSet.Empty, CharacterSet.Empty.FoldCase());
	}

	/// <summary>The empty set holds nothing and shares nothing; a set with a character is not empty.</summary>
	[Fact]
	public void Empty_HoldsNothing()
	{
		// Arrange & Act & Assert
		Assert.False(CharacterSet.Empty.Intersects(Everything));
		Assert.NotEqual(CharacterSet.Empty, CharacterSet.Of('a'));
		Assert.NotEqual(CharacterSet.Empty, CharacterSet.Of((char)LETTER_ABOVE_ASCII));
		Assert.Equal(CharacterSet.Of('a'), CharacterSet.Empty.Union(CharacterSet.Of('a')));
	}
}
