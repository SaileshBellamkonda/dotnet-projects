// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the integer reader and writer behind the <c>int</c> and <c>uint</c> types (section 5.1 of the TextExtract specification): only ASCII digits and, for the
/// signed type, one leading sign are accepted, the text is never trimmed, and no culture or number style can widen the shape.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The texts are generated from a fixed seed so that a failure reproduces; nothing here is security related.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IntegerTextTests
{
	/// <summary>Texts that a general number parser could accept (other scripts, full-width digits, a trailing null, white space, separators) and that the type must refuse.</summary>
	public static TheoryData<string> ForeignShapes => new()
	{
		"\u0663",
		"\uFF11",
		"1\uFF11",
		"5\0",
		"\05",
		"\t5",
		"5\n",
		"5\r",
		"\u00A05",
		"1_000",
		"1 000",
		"(5)",
		"5-",
		"5+",
		"1e0",
		"0b1",
		"\u2212" + "5",
		"+ 5",
		"- 5",
		"++5",
		"-+5",
		"",
	};

	/// <summary>Signed texts with their values, the boundaries of the 64-bit range included, with zeros in front.</summary>
	public static TheoryData<string, long> SignedSamples => new()
	{
		{ "0", 0 },
		{ "-0", 0 },
		{ "+0", 0 },
		{ "00000000000000000000009", 9 },
		{ "-00000000000000000000009", -9 },
		{ "9223372036854775807", long.MaxValue },
		{ "+9223372036854775807", long.MaxValue },
		{ "009223372036854775807", long.MaxValue },
		{ "-9223372036854775808", long.MinValue },
		{ "-09223372036854775808", long.MinValue },
		{ "-9223372036854775807", long.MinValue + 1 },
		{ "1234567890", 1_234_567_890 },
	};

	/// <summary>A signed text reads to its value.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The value.</param>
	[Theory]
	[MemberData(nameof(SignedSamples))]
	public void TryParseInt64_ValidText_ReturnsTheValue(string text, long expected)
	{
		// Arrange & Act
		bool parsed = IntegerText.TryParseInt64(text, out long value);

		// Assert
		Assert.True(parsed);
		Assert.Equal(expected, value);
	}

	/// <summary>A shape outside the digits and the sign is refused for the signed type.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(ForeignShapes))]
	public void TryParseInt64_ForeignShape_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = IntegerText.TryParseInt64(text, out long value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0, value);
	}

	/// <summary>A shape outside the digits is refused for the unsigned type, the sign signs included.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(ForeignShapes))]
	public void TryParseUInt64_ForeignShape_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = IntegerText.TryParseUInt64(text, out ulong value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, value);
	}

	/// <summary>One more than the greatest value, and a text far beyond 64 bits, is refused rather than wrapped.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("9223372036854775808")]
	[InlineData("-9223372036854775809")]
	[InlineData("92233720368547758070")]
	[InlineData("18446744073709551616")]
	[InlineData("99999999999999999999999999999999")]
	[InlineData("-99999999999999999999999999999999")]
	public void TryParseInt64_BeyondTheRange_ReturnsFalse(string text)
	{
		// Arrange & Act
		bool parsed = IntegerText.TryParseInt64(text, out long value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0, value);
	}

	/// <summary>The unsigned type holds the whole 64-bit range, and refuses one more.</summary>
	[Fact]
	public void TryParseUInt64_AroundTheGreatestValue_AcceptsItAndRefusesTheNext()
	{
		// Arrange & Act
		bool greatest = IntegerText.TryParseUInt64("18446744073709551615", out ulong value);
		bool next = IntegerText.TryParseUInt64("18446744073709551616", out ulong beyond);
		bool padded = IntegerText.TryParseUInt64("000018446744073709551615", out ulong paddedValue);
		bool tooLong = IntegerText.TryParseUInt64("184467440737095516150", out ulong tooLongValue);

		// Assert
		Assert.True(greatest);
		Assert.Equal(ulong.MaxValue, value);
		Assert.False(next);
		Assert.Equal(0UL, beyond);
		Assert.True(padded);
		Assert.Equal(ulong.MaxValue, paddedValue);
		Assert.False(tooLong);
		Assert.Equal(0UL, tooLongValue);
	}

	/// <summary>The readers agree with an independent model on random texts of the digit-and-sign alphabet: accepted exactly when the text is an optional sign and digits and the value is in range.</summary>
	[Fact]
	public void TryParse_RandomTexts_AgreeWithBigIntegerModel()
	{
		// Arrange
		Random random = new(20_240_607);
		const string ALPHABET = "0123456789+- ";

		for (int round = 0; round < 20_000; round++)
		{
			int length = random.Next(0, 24);
			char[] chars = new char[length];
			for (int i = 0; i < length; i++)
			{
				chars[i] = i == 0 || random.Next(8) == 0 ? ALPHABET[random.Next(ALPHABET.Length)] : ALPHABET[random.Next(10)];
			}

			string text = new(chars);

			// Act
			bool signed = IntegerText.TryParseInt64(text, out long signedValue);
			bool unsigned = IntegerText.TryParseUInt64(text, out ulong unsignedValue);

			// Assert
			bool hasSign = text.Length > 0 && text[0] is '+' or '-';
			string digits = hasSign ? text[1..] : text;
			bool digitsOnly = digits.Length > 0 && digits.All(static c => c is >= '0' and <= '9');
			BigInteger? model = digitsOnly ? BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : null;
			Assert.Equal(model is { } m && m >= long.MinValue && m <= long.MaxValue, signed);
			if (signed)
			{
				Assert.Equal((long)model!.Value, signedValue);
			}

			Assert.Equal(!hasSign && model is { } u && u <= ulong.MaxValue, unsigned);
			if (unsigned)
			{
				Assert.Equal((ulong)model!.Value, unsignedValue);
			}
		}
	}

	/// <summary>The digits reader refuses the empty text and any character that is not an ASCII digit, and keeps zero for the output.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("-1")]
	[InlineData("1.0")]
	[InlineData("a")]
	public void TryParseDigits_NotOnlyDigits_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = IntegerText.TryParseDigits(text, out ulong value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, value);
	}

	/// <summary>The writers give the plain decimal text with a minus sign only for a negative value.</summary>
	[Fact]
	public void Format_Values_WritesPlainDecimalText()
	{
		// Arrange
		Span<char> buffer = stackalloc char[20];

		// Act
		string zero = new(buffer[..IntegerText.Format(0L, buffer)]);
		string negative = new(buffer[..IntegerText.Format(-7L, buffer)]);
		string smallest = new(buffer[..IntegerText.Format(long.MinValue, buffer)]);
		string greatest = new(buffer[..IntegerText.Format(ulong.MaxValue, buffer)]);

		// Assert
		Assert.Equal("0", zero);
		Assert.Equal("-7", negative);
		Assert.Equal("-9223372036854775808", smallest);
		Assert.Equal("18446744073709551615", greatest);
	}
}
