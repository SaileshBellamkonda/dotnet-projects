// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the closed table of type words that follow <c>as</c> (sections 2.4, 2.5.1 and 5.1): the eight lower-case words of version 2
/// and the three that version 3 adds, nothing else, and the way back from a type to its word.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FieldTypeWordsTests
{
	/// <summary>The eleven type words with the type each names.</summary>
	public static TheoryData<string, FieldType> Words => new()
	{
		{ "int", FieldType.Int },
		{ "uint", FieldType.UInt },
		{ "bool", FieldType.Bool },
		{ "ipv4", FieldType.IPv4 },
		{ "ipv6", FieldType.IPv6 },
		{ "mac", FieldType.Mac },
		{ "duration", FieldType.Duration },
		{ "bytes", FieldType.Bytes },
		{ "decimal", FieldType.Decimal },
		{ "cidr4", FieldType.Cidr4 },
		{ "cidr6", FieldType.Cidr6 },
	};

	/// <summary>Each of the eleven words names its type in version 3.</summary>
	/// <param name="word">The type word.</param>
	/// <param name="expected">The type it names.</param>
	[Theory]
	[MemberData(nameof(Words))]
	public void TryParse_TypeWord_ReturnsTheType(string word, FieldType expected)
	{
		// Arrange & Act
		bool found = FieldTypeWords.TryParse(word, 3, out FieldType type);

		// Assert
		Assert.True(found);
		Assert.Equal(expected, type);
	}

	/// <summary>The words of version 3 are not words of the older versions, and the older words are words of every version.</summary>
	/// <param name="word">The word.</param>
	/// <param name="inOlderVersion">Whether version 2 knows it.</param>
	[Theory]
	[InlineData("decimal", false)]
	[InlineData("cidr4", false)]
	[InlineData("cidr6", false)]
	[InlineData("bytes", true)]
	[InlineData("mac", true)]
	public void TryParse_TypeWordUnderVersion2_KnowsOnlyTheOlderWords(string word, bool inOlderVersion)
	{
		// Arrange & Act
		bool found = FieldTypeWords.TryParse(word, 2, out FieldType type);

		// Assert
		Assert.Equal(inOlderVersion, found);
		Assert.Equal(inOlderVersion, type != FieldType.Text);
	}

	/// <summary>A word outside the table is not a type: spelling in another case, a different name, a neighbour of a type word, or the name of the default type.</summary>
	/// <param name="word">The word.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Int")]
	[InlineData("INT")]
	[InlineData("UInt")]
	[InlineData("IPv4")]
	[InlineData("MAC")]
	[InlineData("integer")]
	[InlineData("int8")]
	[InlineData("int ")]
	[InlineData(" int")]
	[InlineData("ipv")]
	[InlineData("ipv5")]
	[InlineData("boolean")]
	[InlineData("time")]
	[InlineData("byte")]
	[InlineData("Bytes")]
	[InlineData("text")]
	[InlineData("string")]
	[InlineData("as")]
	[InlineData("carry")]
	[InlineData("Decimal")]
	[InlineData("cidr")]
	[InlineData("cidr8")]
	[InlineData("float")]
	public void TryParse_WordOutsideTheTable_ReturnsFalseAndText(string word)
	{
		// Arrange & Act
		bool found = FieldTypeWords.TryParse(word, 3, out FieldType type);

		// Assert
		Assert.False(found);
		Assert.Equal(FieldType.Text, type);
	}

	/// <summary>The word of a type is the lower-case word that names it, and reading it back gives the same type.</summary>
	/// <param name="word">The type word.</param>
	/// <param name="type">The type it names.</param>
	[Theory]
	[MemberData(nameof(Words))]
	public void GetWord_Type_ReturnsTheWordThatNamesIt(string word, FieldType type)
	{
		// Arrange & Act
		string actual = FieldTypeWords.GetWord(type);

		// Assert
		Assert.Equal(word, actual);
		Assert.True(FieldTypeWords.TryParse(actual, 3, out FieldType back));
		Assert.Equal(type, back);
	}

	/// <summary>The text type has no word: a field is a text field by not having an <c>as</c> option, and so does a value outside the enumeration.</summary>
	[Fact]
	public void GetWord_TextAndUndefinedValue_ReturnTheEmptyText()
	{
		// Arrange & Act
		string text = FieldTypeWords.GetWord(FieldType.Text);
		string undefined = FieldTypeWords.GetWord((FieldType)99);

		// Assert
		Assert.Equal(string.Empty, text);
		Assert.Equal(string.Empty, undefined);
	}

	/// <summary>Every member of the enumeration but <c>Text</c> has a word, so the table and the enumeration cannot drift apart.</summary>
	[Fact]
	public void Words_CoverEveryTypeButText()
	{
		// Arrange
		Assert.Equal([9, 10, 11], [(int)FieldType.Decimal, (int)FieldType.Cidr4, (int)FieldType.Cidr6]);
		FieldType[] typed = [.. Enum.GetValues<FieldType>().Where(static type => type != FieldType.Text)];

		// Act
		string[] words = [.. typed.Select(static type => FieldTypeWords.GetWord(type))];

		// Assert
		Assert.Equal(11, typed.Length);
		Assert.All(words, static word => Assert.NotEmpty(word));
		Assert.Equal(words.Length, words.Distinct(StringComparer.Ordinal).Count());
	}
}
