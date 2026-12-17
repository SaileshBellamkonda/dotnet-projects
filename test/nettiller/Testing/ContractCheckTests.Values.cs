// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Testing;

public sealed partial class ContractCheckTests
{
	#region Text and bytes

	/// <summary>
	/// Verifies that <see cref="ContractCheck.EqualText"/> reports the index where two texts first differ, both lengths and an excerpt of each, and that an equal pair passes.
	/// </summary>
	[Theory]
	[InlineData("abcdef", "abXdef", "t: the texts differ at index 2 (expected length 6, actual length 6): expected \"abcdef\" but was \"abXdef\".")]
	[InlineData("ab", "abc", "t: the texts differ at index 2 (expected length 2, actual length 3): expected \"ab\" but was \"abc\".")]
	[InlineData("abc", "ab", "t: the texts differ at index 2 (expected length 3, actual length 2): expected \"abc\" but was \"ab\".")]
	[InlineData("same", "same", null)]
	public void EqualText_WithTwoTexts_ReportsWhereTheyFirstDiffer(string expected, string actual, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.EqualText(expected, actual, "t")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	/// <summary>
	/// Verifies that a text in a message has its control characters escaped: carriage return, line feed, tab, escape, and any other character below the space as four hexadecimal digits.
	/// </summary>
	[Fact]
	public void EqualText_WithControlCharacters_EscapesThemInTheMessage()
	{
		// Arrange
		string controls = "a\r\n\t\u001b\u0001";

		// Act
		ContractViolationException escaped = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(controls, "a", "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 1 (expected length 6, actual length 1): expected \"a\\r\\n\\t\\e\\u0001\" but was \"a\".", escaped.Message);
	}

	/// <summary>
	/// Verifies that an excerpt starts ten characters before the first difference.
	/// </summary>
	[Fact]
	public void EqualText_WithALongCommonPrefix_StartsTheExcerptTenCharactersBeforeTheFirstDifference()
	{
		// Arrange
		string expected = new string('x', 100) + "!";
		string actual = new string('x', 100) + "?";

		// Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(expected, actual, "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 100 (expected length 101, actual length 101): expected \"" + new string('x', 10) + "!\" but was \"" + new string('x', 10) + "?\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that an excerpt holds at most eighty characters, however much text follows the first difference.
	/// </summary>
	[Fact]
	public void EqualText_WithALongTextAfterTheFirstDifference_CutsTheExcerptAtEightyCharacters()
	{
		// Arrange
		string expected = "aaaaa" + new string('b', 100);
		string actual = "aaaaa" + new string('c', 100);

		// Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.EqualText(expected, actual, "t"));

		// Assert
		Assert.Equal("t: the texts differ at index 5 (expected length 105, actual length 105): expected \"aaaaa" + new string('b', 75) + "\" but was \"aaaaa" + new string('c', 75) + "\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that a value of exactly eighty characters is described whole, and that one of more than eighty is cut after the eightieth and followed by three dots.
	/// </summary>
	[Theory]
	[InlineData(80, 80, "")]
	[InlineData(81, 80, "...")]
	[InlineData(90, 80, "...")]
	public void Describe_OfATextOfAGivenLength_CutsItOnlyAfterEightyCharacters(int length, int kept, string suffix)
	{
		// Arrange
		string text = new('y', length);

		// Act
		string described = ContractCheck.Describe(text);

		// Assert
		Assert.Equal("\"" + new string('y', kept) + suffix + "\"", described);
	}

	/// <summary>
	/// Verifies how <see cref="ContractCheck.Describe"/> writes a missing value, a number (culture independent) and an object whose text is missing, which is named by its type.
	/// </summary>
	[Fact]
	public void Describe_OfNullNumbersAndObjects_UsesTheInvariantCultureAndTheTypeName()
	{
		// Arrange
		CultureInfo before = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

		try
		{
			// Act
			string missing = ContractCheck.Describe(null);
			string number = ContractCheck.Describe(1.5);
			string other = ContractCheck.Describe(new object());
			string withoutText = ContractCheck.Describe(new WithoutText());

			// Assert
			Assert.Equal("null", missing);
			Assert.Equal("1.5", number);
			Assert.Equal("System.Object", other);
			Assert.Equal("WithoutText", withoutText);
		}
		finally
		{
			CultureInfo.CurrentCulture = before;
		}
	}

	/// <summary>Gets the rows of the byte sequence theory: the two sequences and the message that the comparison gives, or <see langword="null"/> when they are equal.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<byte[], byte[], string?> ByteRows() => new()
	{
		{ [1, 2, 3], [1, 9, 3], "b: the bytes differ at index 1 (expected length 3, actual length 3)." },
		{ [1, 2], [1, 2, 3], "b: the bytes differ at index 2 (expected length 2, actual length 3)." },
		{ [1, 2, 3], [1, 2, 3], null },
	};

	/// <summary>
	/// Verifies that <see cref="ContractCheck.EqualBytes"/> reports the first index that differs and both lengths, and passes for equal sequences.
	/// </summary>
	[Theory]
	[MemberData(nameof(ByteRows))]
	public void EqualBytes_WithTwoSequences_ReportsWhereTheyFirstDiffer(byte[] expected, byte[] actual, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.EqualBytes(expected, actual, "b")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	#endregion

	#region Null and time

	/// <summary>
	/// Verifies that <see cref="ContractCheck.NotNull{T}"/> returns the value it was given.
	/// </summary>
	[Fact]
	public void NotNull_WithAValue_ReturnsIt()
	{
		// Arrange
		string value = "kept";

		// Act
		string returned = ContractCheck.NotNull(value, "the value");

		// Assert
		Assert.Same(value, returned);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.NotNull{T}"/> throws, with the subject, for a missing value.
	/// </summary>
	[Fact]
	public void NotNull_WithNull_ThrowsWithTheSubject()
	{
		// Arrange / Act
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.NotNull<string>(null, "the transcript"));

		// Assert
		Assert.Equal("the transcript: expected a value but was null.", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Null"/> passes for a missing value and describes the value it found otherwise.
	/// </summary>
	[Fact]
	public void Null_WithAValueAndWithNull_ThrowsOrPasses()
	{
		// Arrange / Act
		ContractCheck.Null(null, "the fence");
		ContractViolationException thrown = Assert.Throws<ContractViolationException>(() => ContractCheck.Null("left over", "the fence"));

		// Assert
		Assert.Equal("the fence: expected null but was \"left over\".", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Within"/> allows only a time that is shorter than the bound: a time equal to the bound is a violation, and the message gives both in milliseconds.
	/// </summary>
	[Theory]
	[InlineData(99, 100, null)]
	[InlineData(100, 100, "call: took 100 ms, the contract allows less than 100 ms.")]
	[InlineData(150, 100, "call: took 150 ms, the contract allows less than 100 ms.")]
	public void Within_WithATimeAndABound_AllowsOnlyLessThanTheBound(int elapsedMilliseconds, int boundMilliseconds, string? message)
	{
		// Arrange / Act
		ContractViolationException? thrown = Record.Exception(() => ContractCheck.Within(TimeSpan.FromMilliseconds(elapsedMilliseconds), TimeSpan.FromMilliseconds(boundMilliseconds), "call")) as ContractViolationException;

		// Assert
		Assert.Equal(message, thrown?.Message);
	}

	#endregion
}
