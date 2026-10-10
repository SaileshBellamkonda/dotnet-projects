// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests for <see cref="EmailMaskRedactor"/>: the first character of the local part and the whole domain stay visible.
/// </summary>
/// <remarks>
/// <para>
/// The first group of vectors pins the masks the Gmail, Outlook and Smtp adapters rely on, which all use the same
/// algorithm.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Vectors for the masks the email adapters rely on</item>
///   <item>Edge cases: no <c>@</c>, <c>@</c> first, a one-character local part, several <c>@</c>, empty and very long values</item>
///   <item>Output length and <see cref="Redactor.GetRedactedLength(ReadOnlySpan{char})"/></item>
///   <item>Span overloads: written length, longer and shorter destinations</item>
///   <item>Generic overload</item>
///   <item>Non-ASCII and surrogate characters</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class EmailMaskRedactorTests
{
	private const string ADDRESS = "jsmith@example.com";

	#region Vectors ported from the legacy adapters

	/// <summary>
	/// Verifies the vectors the email adapters rely on: an ordinary address keeps its first character and domain,
	/// a value without an <c>@</c> is masked completely.
	/// </summary>
	/// <param name="value">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("jsmith@example.com", "j*****@example.com")] // Gmail, Outlook, Smtp: ordinary address
	[InlineData("notanemail", "**********")] // Gmail, Outlook, Smtp: no at sign
	public void Redact_WithTheLegacyVectors_ReturnsTheLegacyMask(string value, string expected)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies a range of ordinary addresses.
	/// </summary>
	/// <param name="value">The address.</param>
	/// <param name="expected">The expected redacted address.</param>
	[Theory]
	[InlineData("jane.doe@example.com", "j*******@example.com")] // Dot in the local part
	[InlineData("first.last+tag@example.com", "f*************@example.com")] // Plus addressing
	[InlineData("user+tag@sub.example.co.uk", "u*******@sub.example.co.uk")] // Subdomains and a country-code TLD
	[InlineData("ab@c.d", "a*@c.d")] // Two-character local part, one-character domain labels
	public void Redact_WithAnOrdinaryAddress_KeepsTheFirstCharacterAndTheDomain(string value, string expected)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	#endregion

	#region Edge cases

	/// <summary>
	/// Verifies that a value without an <c>@</c> is not a usable address and is masked completely.
	/// </summary>
	/// <param name="value">The value without an at sign.</param>
	/// <param name="expected">The expected mask.</param>
	[Theory]
	[InlineData("plain", "*****")] // Plain word
	[InlineData("not-an-address", "**************")] // Hyphens and letters
	[InlineData("a", "*")] // One character
	public void Redact_WithoutAnAtSign_MasksEverything(string value, string expected)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that a value that starts with the <c>@</c>, that is an empty local part, is masked completely, domain included.
	/// </summary>
	/// <param name="value">The value that starts with an at sign.</param>
	/// <param name="expected">The expected mask.</param>
	[Theory]
	[InlineData("@example.com", "************")] // Empty local part
	[InlineData("@", "*")] // The at sign alone
	[InlineData("@x", "**")] // At sign and one character
	public void Redact_WithTheAtSignFirst_MasksEverything(string value, string expected)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that a one-character local part leaves the whole address visible, because the first character is the whole local part.
	/// </summary>
	/// <param name="value">The address with a one-character local part.</param>
	[Theory]
	[InlineData("a@b")] // Shortest possible
	[InlineData("x@y")] // Another letter
	[InlineData("a@example.com")] // With a longer domain
	public void Redact_WithAOneCharacterLocalPart_LeavesTheAddressUnchanged(string value)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(value, redacted);
	}

	/// <summary>
	/// Verifies that the first <c>@</c> splits the value: everything from it on, later at signs included, stays visible.
	/// </summary>
	/// <param name="value">The value with several at signs.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("a@b@c", "a@b@c")] // One-character local part, second at sign in the domain
	[InlineData("john@doe@example.com", "j***@doe@example.com")] // Second at sign in the domain
	[InlineData("jo@@x", "j*@@x")] // Two consecutive at signs
	public void Redact_WithSeveralAtSigns_SplitsAtTheFirstOne(string value, string expected)
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies that an address that ends with the <c>@</c>, that is an empty domain, still masks the local part.
	/// </summary>
	[Fact]
	public void Redact_WithAnEmptyDomain_MasksTheLocalPart()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact("user@");

		// Assert
		Assert.Equal("u***@", redacted);
	}

	/// <summary>
	/// Verifies that the empty string stays empty.
	/// </summary>
	[Fact]
	public void Redact_WithAnEmptyString_ReturnsAnEmptyString()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(string.Empty);

		// Assert
		Assert.Equal(string.Empty, redacted);
	}

	/// <summary>
	/// Verifies that a very long local part is masked in full without losing the first character or the domain.
	/// </summary>
	[Fact]
	public void Redact_WithAVeryLongLocalPart_MasksItInFull()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		string value = new string('a', 10_000) + "@example.com";

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(value.Length, redacted.Length);
		Assert.Equal('a', redacted[0]);
		Assert.Equal(new string('*', 9_999), redacted[1..10_000]);
		Assert.EndsWith("@example.com", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a very long value without an <c>@</c> is masked completely.
	/// </summary>
	[Fact]
	public void Redact_WithAVeryLongValueWithoutAnAtSign_MasksEverything()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		string value = new('z', 10_000);

		// Act
		string redacted = redactor.Redact(value);

		// Assert
		Assert.Equal(new string('*', 10_000), redacted);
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
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact((string?)null!);

		// Assert
		Assert.Equal(string.Empty, redacted);
	}

	#endregion

	#region Output length

	/// <summary>
	/// Verifies that the redacted value is exactly as long as the input and that <see cref="Redactor.GetRedactedLength(string)"/>
	/// reports that length.
	/// </summary>
	/// <param name="value">The value to redact.</param>
	[Theory]
	[InlineData("")] // Empty
	[InlineData("a")] // One character
	[InlineData("@")] // At sign alone
	[InlineData("a@b")] // Shortest address
	[InlineData("jsmith@example.com")] // Ordinary address
	[InlineData("no-at-sign-here")] // No at sign
	[InlineData("john@doe@example.com")] // Several at signs
	public void Redact_WithAnyValue_ProducesAnOutputOfTheSameLength(string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(value);
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact(value);
		int redactedLength = redactor.GetRedactedLength(value);

		// Assert
		Assert.Equal(value.Length, redacted.Length);
		Assert.Equal(value.Length, redactedLength);
	}

	/// <summary>
	/// Verifies that the span form of <see cref="Redactor.GetRedactedLength(ReadOnlySpan{char})"/> agrees with the input length.
	/// </summary>
	[Fact]
	public void GetRedactedLength_WithASpan_ReturnsTheInputLength()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		int length = redactor.GetRedactedLength(ADDRESS.AsSpan());

		// Assert
		Assert.Equal(ADDRESS.Length, length);
	}

	#endregion

	#region Span overloads

	/// <summary>
	/// Verifies that the span overload writes the masked address into the destination and returns the number of characters written.
	/// </summary>
	[Fact]
	public void Redact_WithSpans_ReturnsTheWrittenLengthAndFillsTheDestination()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		char[] destination = new char[ADDRESS.Length];

		// Act
		int written = redactor.Redact(ADDRESS.AsSpan(), destination);

		// Assert
		Assert.Equal(ADDRESS.Length, written);
		Assert.Equal("j*****@example.com", new string(destination, 0, written));
	}

	/// <summary>
	/// Verifies that a destination longer than the source gets only the first characters written and keeps the rest untouched.
	/// </summary>
	[Fact]
	public void Redact_WithALongerDestination_LeavesTheTailUntouched()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		char[] destination = new char[30];
		Array.Fill(destination, '#');

		// Act
		int written = redactor.Redact(ADDRESS.AsSpan(), destination);

		// Assert
		Assert.Equal(18, written);
		Assert.Equal("j*****@example.com", new string(destination, 0, written));
		Assert.All(destination[written..], character => Assert.Equal('#', character));
	}

	/// <summary>
	/// Verifies that a value without an <c>@</c> written through the span overload also leaves the tail of a longer destination untouched.
	/// </summary>
	[Fact]
	public void Redact_WithALongerDestinationAndNoAtSign_LeavesTheTailUntouched()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		char[] destination = new char[12];
		Array.Fill(destination, '#');

		// Act
		int written = redactor.Redact("notanemail".AsSpan(), destination);

		// Assert
		Assert.Equal(10, written);
		Assert.Equal("**********##", new string(destination));
	}

	/// <summary>
	/// Verifies that a destination shorter than the source throws <see cref="ArgumentException"/> and writes nothing.
	/// </summary>
	[Fact]
	public void Redact_WithAShorterDestination_ThrowsArgumentException()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		char[] destination = new char[ADDRESS.Length - 1];
		Array.Fill(destination, '#');

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => redactor.Redact(ADDRESS.AsSpan(), destination));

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
		EmailMaskRedactor redactor = new();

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
		EmailMaskRedactor redactor = new();
		char[] destination = new char[24];

		// Act
		int written = redactor.Redact(ADDRESS, destination);

		// Assert
		Assert.Equal(18, written);
		Assert.Equal("j*****@example.com", new string(destination, 0, written));
	}

	/// <summary>
	/// Verifies that the span-returning overload produces the same text as the string one.
	/// </summary>
	[Fact]
	public void Redact_WithASpanSource_ReturnsTheSameTextAsTheStringOverload()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string fromSpan = redactor.Redact(ADDRESS.AsSpan());
		string fromString = redactor.Redact(ADDRESS);

		// Assert
		Assert.Equal(fromString, fromSpan);
	}

	#endregion

	#region Generic overload

	/// <summary>
	/// Verifies that a string value passed through the generic overload is masked like the string overload would.
	/// </summary>
	[Fact]
	public void Redact_WithAStringThroughTheGenericOverload_MasksIt()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact<string>(ADDRESS, null, CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal("j*****@example.com", redacted);
	}

	/// <summary>
	/// Verifies that a value that is not a string is converted with its <c>ToString</c> first and the text is then masked.
	/// </summary>
	[Fact]
	public void Redact_WithAValueOfAnotherType_MasksItsText()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		AddressValue value = new(ADDRESS);

		// Act
		string redacted = redactor.Redact(value, null, CultureInfo.InvariantCulture);

		// Assert
		Assert.Equal("j*****@example.com", redacted);
	}

	#endregion

	#region Non-ASCII and surrogate characters

	/// <summary>
	/// Verifies that a non-ASCII first character is kept as it is.
	/// </summary>
	[Fact]
	public void Redact_WithANonAsciiFirstCharacter_KeepsIt()
	{
		// Arrange
		EmailMaskRedactor redactor = new();

		// Act
		string redacted = redactor.Redact("émile@example.com");

		// Assert
		Assert.Equal("é****@example.com", redacted);
	}

	/// <summary>
	/// Documents that characters are counted as UTF-16 code units: when the local part starts with a surrogate pair, only the high
	/// surrogate is kept and the low one is masked. The length is preserved.
	/// </summary>
	[Fact]
	public void Redact_WithALocalPartStartingWithASurrogatePair_KeepsOnlyTheHighSurrogate()
	{
		// Arrange
		EmailMaskRedactor redactor = new();
		const string VALUE = "😀x@y.com"; // U+1F600 as a surrogate pair, then x

		// Act
		string redacted = redactor.Redact(VALUE);

		// Assert
		Assert.Equal(VALUE.Length, redacted.Length);
		Assert.Equal("\uD83D**@y.com", redacted);
	}

	#endregion
}
