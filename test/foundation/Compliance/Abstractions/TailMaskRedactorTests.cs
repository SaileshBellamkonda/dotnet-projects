// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="TailMaskRedactor"/>: only the last four characters stay visible.
/// </summary>
/// <remarks>
/// <para>
/// The first group of vectors pins the masks the adapters rely on (phone numbers
/// of the Plivo, Sinch, Telnyx, Vonage and Twilio adapters, Slack and Teams channel ids, webhook URLs and Azure Notification
/// Hubs recipient ids), which all use the same algorithm.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Vectors for the masks the adapters rely on</item>
///   <item>Short values, the five-character boundary and E.164 numbers</item>
///   <item>Output length and <see cref="Redactor.GetRedactedLength(ReadOnlySpan{char})"/></item>
///   <item>Span overloads: written length, longer and shorter destinations</item>
///   <item>Generic overload for non-string values</item>
///   <item>Surrogate pairs: masked per UTF-16 code unit</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class TailMaskRedactorTests
{
	private const string E164_NUMBER = "+12025551234";

	#region Vectors ported from the legacy adapters

	/// <summary>
	/// Verifies every vector the adapters rely on: a value longer than four characters keeps only its last
	/// four, a value of four or fewer is masked completely.
	/// </summary>
	/// <param name="value">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("+12025551234", "********1234")] // Plivo, Sinch, Telnyx, Vonage: phone number longer than four characters
	[InlineData("123", "***")] // Plivo, Sinch, Telnyx, Vonage: phone number of four characters or fewer
	[InlineData("C1234567890", "*******7890")] // Slack: channel id longer than four characters
	[InlineData("C123", "****")] // Slack: channel id of exactly four characters
	[InlineData("oncall-alerts", "*********erts")] // Teams: channel id longer than four characters
	[InlineData("ops1", "****")] // Teams: channel id of exactly four characters
	[InlineData("https://example.com/webhook/T000/B000/XXXX", "**************************************XXXX")] // Webhook: URL longer than four characters
	[InlineData("http", "****")] // Webhook: URL of exactly four characters
	[InlineData("user-1234567890", "***********7890")] // Azure Notification Hubs: recipient id longer than four characters
	[InlineData("u1", "**")] // Azure Notification Hubs: recipient id of fewer than four characters
	public void Redact_WithTheLegacyVectors_ReturnsTheLegacyMask(string value, string expected)
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	#endregion

	#region Short values and boundaries

	/// <summary>
	/// Verifies that values of four characters or fewer, the empty string included, are masked completely.
	/// </summary>
	/// <param name="value">The short value.</param>
	/// <param name="expected">The expected mask.</param>
	[Theory]
	[InlineData("", "")] // Empty
	[InlineData("a", "*")] // One character
	[InlineData("ab", "**")] // Two characters
	[InlineData("abc", "***")] // Three characters
	[InlineData("abcd", "****")] // Exactly four characters
	public void Redact_WithAValueOfFourCharactersOrFewer_MasksEverything(string value, string expected)
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that a value of exactly five characters hides one character and shows four, the smallest value that leaks anything.
	/// </summary>
	[Fact]
	public void Redact_WithAValueOfExactlyFiveCharacters_ShowsTheLastFour()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact("abcde");

		// Assert
		Assert.Equal("*bcde", redacted);
	}

	/// <summary>
	/// Verifies E.164 numbers of several lengths: the plus sign is masked with the rest and the last four digits stay.
	/// </summary>
	/// <param name="number">The E.164 number.</param>
	/// <param name="expected">The expected redacted number.</param>
	[Theory]
	[InlineData("+12025551234", "********1234")] // US, 12 characters
	[InlineData("+14155550123", "********0123")] // US, 12 characters
	[InlineData("+442071838750", "*********8750")] // UK, 13 characters
	[InlineData("+819012345678", "*********5678")] // Japan, 13 characters
	[InlineData("+6591234567", "*******4567")] // Singapore, 11 characters
	[InlineData("+4915112345678", "**********5678")] // Germany, 14 characters
	public void Redact_WithAnE164Number_KeepsOnlyTheLastFourDigits(string number, string expected)
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(number);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that a value that contains the mask character itself is treated like any other value.
	/// </summary>
	[Fact]
	public void Redact_WithAValueContainingAsterisks_MasksByPosition()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact("ab**cdef");

		// Assert
		Assert.Equal("****cdef", redacted);
	}

	#endregion

	#region Null input

	/// <summary>
	/// Documents the null contract inherited from the base <see cref="Redactor"/>: a null string is redacted to an empty string
	/// and does not throw; callers that must keep a null value null go through
	/// <see cref="RedactorProviderExtensions.Redact(IRedactorProvider, DataClassification, string?)"/>.
	/// </summary>
	[Fact]
	public void Redact_WithANullString_ReturnsAnEmptyString()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact((string?)null!);

		// Assert
		Assert.Equal(string.Empty, redacted);
	}

	#endregion

	#region Output length

	/// <summary>
	/// Verifies that the redacted value is exactly as long as the input and that <see cref="Redactor.GetRedactedLength(string)"/> reports
	/// that length, for lengths around the four-character boundary and well beyond it.
	/// </summary>
	/// <param name="length">The length of the input.</param>
	[Theory]
	[InlineData(0)] // Empty
	[InlineData(1)] // One character
	[InlineData(3)] // Below the boundary
	[InlineData(4)] // At the boundary
	[InlineData(5)] // Above the boundary
	[InlineData(12)] // E.164 number
	[InlineData(255)] // Long identifier
	[InlineData(4096)] // Very long value
	public void Redact_WithAnyLength_ProducesAnOutputOfTheSameLength(int length)
	{
		// Arrange
		TailMaskRedactor redactor = new();
		string value = new('x', length);

		// Act
		string redacted = redactor.Redact(value);
		int redactedLength = redactor.GetRedactedLength(value);

		// Assert
		Assert.Equal(length, redacted.Length);
		Assert.Equal(length, redactedLength);
	}

	/// <summary>
	/// Verifies that the span form of <see cref="Redactor.GetRedactedLength(ReadOnlySpan{char})"/> agrees with the input length.
	/// </summary>
	[Fact]
	public void GetRedactedLength_WithASpan_ReturnsTheInputLength()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		int length = redactor.GetRedactedLength(E164_NUMBER.AsSpan());

		// Assert
		Assert.Equal(E164_NUMBER.Length, length);
	}

	#endregion

	#region Span overloads

	/// <summary>
	/// Verifies that the span overload writes the masked value into the destination and returns the number of characters written.
	/// </summary>
	[Fact]
	public void Redact_WithSpans_ReturnsTheWrittenLengthAndFillsTheDestination()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		char[] destination = new char[E164_NUMBER.Length];

		// Act
		int written = redactor.Redact(E164_NUMBER.AsSpan(), destination);

		// Assert
		Assert.Equal(E164_NUMBER.Length, written);
		Assert.Equal("********1234", new string(destination, 0, written));
	}

	/// <summary>
	/// Verifies that a destination longer than the source gets only the first characters written and keeps the rest untouched.
	/// </summary>
	[Fact]
	public void Redact_WithALongerDestination_LeavesTheTailUntouched()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		char[] destination = new char[20];
		Array.Fill(destination, '#');

		// Act
		int written = redactor.Redact(E164_NUMBER.AsSpan(), destination);

		// Assert
		Assert.Equal(12, written);
		Assert.Equal("********1234", new string(destination, 0, written));
		Assert.All(destination[written..], character => Assert.Equal('#', character));
	}

	/// <summary>
	/// Verifies that a destination exactly as long as the source is enough.
	/// </summary>
	[Fact]
	public void Redact_WithADestinationOfTheSameLength_Succeeds()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		char[] destination = new char[5];

		// Act
		int written = redactor.Redact("abcde".AsSpan(), destination);

		// Assert
		Assert.Equal(5, written);
		Assert.Equal("*bcde", new string(destination));
	}

	/// <summary>
	/// Verifies that a destination shorter than the source throws <see cref="ArgumentException"/> and writes nothing.
	/// </summary>
	[Fact]
	public void Redact_WithAShorterDestination_ThrowsArgumentException()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		char[] destination = new char[E164_NUMBER.Length - 1];
		Array.Fill(destination, '#');

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => redactor.Redact(E164_NUMBER.AsSpan(), destination));

		// Assert
		Assert.Equal("destination", exception.ParamName);
		Assert.All(destination, character => Assert.Equal('#', character));
	}

	/// <summary>
	/// Verifies that an empty source needs no room and writes nothing.
	/// </summary>
	[Fact]
	public void Redact_WithAnEmptySourceAndAnEmptyDestination_ReturnsZero()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		int written = redactor.Redact(ReadOnlySpan<char>.Empty, Span<char>.Empty);

		// Assert
		Assert.Equal(0, written);
	}

	/// <summary>
	/// Verifies that the string-source overload that writes into a span returns the number of characters written.
	/// </summary>
	[Fact]
	public void Redact_WithAStringAndADestination_ReturnsTheWrittenLength()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		char[] destination = new char[16];

		// Act
		int written = redactor.Redact(E164_NUMBER, destination);

		// Assert
		Assert.Equal(12, written);
		Assert.Equal("********1234", new string(destination, 0, written));
	}

	/// <summary>
	/// Verifies that the span-returning overload produces the same text as the string one.
	/// </summary>
	[Fact]
	public void Redact_WithASpanSource_ReturnsTheSameTextAsTheStringOverload()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string fromSpan = redactor.Redact(E164_NUMBER.AsSpan());
		string fromString = redactor.Redact(E164_NUMBER);

		// Assert
		Assert.Equal(fromString, fromSpan);
	}

	#endregion

	#region Generic overload

	/// <summary>
	/// Verifies that an integer is formatted first and the text is then masked.
	/// </summary>
	[Fact]
	public void Redact_WithAnInteger_MasksItsFormattedText()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(1234567, null, CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal("***4567", redacted);
	}

	/// <summary>
	/// Verifies that a <see cref="Guid"/> is formatted with the requested format before it is masked.
	/// </summary>
	[Fact]
	public void Redact_WithAGuidAndAFormat_MasksTheFormattedText()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		Guid value = new("12345678-1234-1234-1234-1234567890ab");

		// Act
		string redacted = redactor.Redact(value, "N", CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal("****************************90ab", redacted);
		Assert.Equal(32, redacted.Length);
	}

	/// <summary>
	/// Verifies that the default format of a <see cref="Guid"/> yields the 36-character dashed text, masked.
	/// </summary>
	[Fact]
	public void Redact_WithAGuidAndNoFormat_MasksTheDashedText()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		Guid value = new("12345678-1234-1234-1234-1234567890ab");

		// Act
		string redacted = redactor.Redact(value, null, CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal(36, redacted.Length);
		Assert.EndsWith("90ab", redacted, StringComparison.Ordinal);
		Assert.Equal(new string('*', 32), redacted[..32]);
	}

	/// <summary>
	/// Verifies that the format provider decides how the value is written before it is masked: a German provider writes a decimal comma.
	/// </summary>
	[Fact]
	public void Redact_WithADecimalAndAGermanProvider_MasksTheTextWithACommaSeparator()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(1234.5m, null, CultureInfo.GetCultureInfo("de-DE"));

		// Assert
		Assert.Equal("**34,5", redacted);
	}

	/// <summary>
	/// Verifies that a numeric format string is applied before masking.
	/// </summary>
	[Fact]
	public void Redact_WithADecimalAndAFormatString_MasksTheFormattedText()
	{
		// Arrange
		TailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(1234.5m, "N2", CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal("****4.50", redacted);
	}

	#endregion

	#region Surrogate pairs

	/// <summary>
	/// Documents that characters are counted and masked as UTF-16 code units: a mask boundary that
	/// falls inside a surrogate pair leaves a lone low surrogate in the output. The length is preserved.
	/// </summary>
	[Fact]
	public void Redact_WithAMaskBoundaryInsideASurrogatePair_LeavesTheLowSurrogate()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		const string VALUE = "x😀abc"; // x, U+1F600 as a surrogate pair, a, b, c: six code units

		// Act
		string redacted = redactor.Redact(VALUE);

		// Assert
		Assert.Equal(6, redacted.Length);
		Assert.Equal("**\uDE00abc", redacted);
	}

	/// <summary>
	/// Verifies that complete surrogate pairs inside the visible tail survive intact and the masked head is counted in code units.
	/// </summary>
	[Fact]
	public void Redact_WithSurrogatePairsInTheTail_KeepsTheLastTwoPairsWhole()
	{
		// Arrange
		TailMaskRedactor redactor = new();
		const string VALUE = "😀😀😀😀😀"; // five U+1F600, ten code units

		// Act
		string redacted = redactor.Redact(VALUE);

		// Assert
		Assert.Equal(10, redacted.Length);
		Assert.Equal("******😀😀", redacted);
	}

	#endregion
}
