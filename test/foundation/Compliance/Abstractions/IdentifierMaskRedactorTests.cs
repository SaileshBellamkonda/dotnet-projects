// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Tests <see cref="IdentifierMaskRedactor"/>: a tail of at most four characters and at most a quarter of the value stays visible.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class IdentifierMaskRedactorTests
{
	[Theory]
	[InlineData("", "")] // Empty
	[InlineData("a", "*")] // One character
	[InlineData("abc", "***")] // Fewer than four characters
	[InlineData("abcd", "***d")] // Four characters: a quarter is one
	[InlineData("abcde", "****e")] // Five characters
	[InlineData("abcdefg", "******g")] // A quarter of seven rounds down to one
	[InlineData("abcdefgh", "******gh")] // Eight characters: two
	[InlineData("C1234567890", "*********90")] // A Slack channel id: two
	[InlineData("user-1234567890", "************890")] // A push recipient id: three
	[InlineData("abcdefghijklmnop", "************mnop")] // Sixteen characters: four
	[InlineData("abcdefghijklmnopqrstuvwxyz", "**********************wxyz")] // Longer values still show only four
	public void Redact_KeepsAtMostAQuarterOfTheValueAndNeverMoreThanFourCharacters(string value, string expected)
	{
		// Arrange
		IdentifierMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	[Fact]
	public void Redact_WithADestinationShorterThanTheSource_Throws()
	{
		// Arrange
		IdentifierMaskRedactor redactor = new();
		char[] destination = new char[3];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => redactor.Redact("abcdef".AsSpan(), destination));

		// Assert
		Assert.Equal("destination", exception.ParamName);
	}

	[Fact]
	public void GetRedactedLength_ReturnsTheInputLength()
	{
		// Arrange
		IdentifierMaskRedactor redactor = new();

		// Act
		int length = redactor.GetRedactedLength("C1234567890");

		// Assert
		Assert.Equal(11, length);
	}
}
