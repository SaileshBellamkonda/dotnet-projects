// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Compliance;

public partial class EmailMaskRedactorTests
{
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
}
