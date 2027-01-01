// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of numbers, durations, dates, times and bytes in the lexer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LexerLiteralTests
{
	/// <summary>Signs, separators, hexadecimal and binary forms are integers.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-028")]
	[InlineData("42 -7 +5 1_000 0xFF 0b1010 -0 123456789012345678901234567890 -0xFF 0xF_F 0b1", "int:42 _int:-7 _int:5 _int:1000 _int:255 _int:10 _int:0 _int:123456789012345678901234567890 _int:-255 _int:255 _int:1")]
	public void Next_ShouldReadEveryIntegerForm(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A binary integer has any number of bits, each with its place.</summary>
	[Fact]
	[Trait("Case", "TC-LEX-028")]
	public void Next_ShouldReadALongBinaryInteger()
	{
		// Arrange
		string text = "0b" + new string('1', 9) + new string('0', 190) + "1 -0b1_" + new string('0', 64);

		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		BigInteger first = (((BigInteger.One << 9) - 1) << 191) + 1;
		BigInteger second = -(BigInteger.One << 64);
		Assert.Equal("int:" + first.ToString(CultureInfo.InvariantCulture) + " _int:" + second.ToString(CultureInfo.InvariantCulture), tokens);
	}

	/// <summary>A number keeps its digits in normalized text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-029")]
	[InlineData("19.90 1E+3 +6.02e23 -0.0 1_0.5_0 1e-3", "num:19.90 _num:1e3 _num:6.02e23 _num:-0.0 _num:10.50 _num:1e-3")]
	[InlineData("1..5", "int:1 .. int:5")]
	public void Next_ShouldKeepTheDigitsOfANumber(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A literal that starts like a number and is none is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-030")]
	[InlineData("1abc", "!GBLD0112@1:1")]
	[InlineData("1ed", "!GBLD0112@1:1")]
	[InlineData("1e+d", "!GBLD0112@1:1")]
	[InlineData("1.5Es", "!GBLD0112@1:1")]
	[InlineData("007", "!GBLD0112@1:1")]
	[InlineData("1__0", "!GBLD0112@1:1")]
	[InlineData("1_", "!GBLD0112@1:1")]
	[InlineData("0X1F", "!GBLD0112@1:1")]
	[InlineData("5-", "!GBLD0112@1:1")]
	[InlineData("0x", "!GBLD0112@1:1")]
	[InlineData("0x_1", "!GBLD0112@1:1")]
	[InlineData("0b2", "!GBLD0112@1:1")]
	[InlineData("0xG", "!GBLD0112@1:1")]
	[InlineData("1.5.5", "!GBLD0112@1:1")]
	[InlineData("1e", "!GBLD0112@1:1")]
	[InlineData("0b1d", "!GBLD0112@1:1")]
	public void Next_ShouldRefuseAnInvalidNumber(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Dates, times and reserved words are one token each.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-031")]
	[InlineData("[2026-12-12, 10:00:00]", "[ date:2026-12-12 , _time:10:00:00.0000000 ]")]
	[InlineData("nullx", "id:nullx")]
	public void Next_ShouldTakeTheLongestToken(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Each unit and their sums are ticks.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-001")]
	[InlineData("1d 1h30min 250ms 0.5min -2s 0s 1_000ms", "ticks:864000000000 _ticks:54000000000 _ticks:2500000 _ticks:300000000 _ticks:-20000000 _ticks:0 _ticks:10000000")]
	public void Next_ShouldReadADurationLiteral(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A literal that ends in a unit and is no duration has the duration code.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-002")]
	[InlineData("30s1h", "!GBLD0113@1:1")]
	[InlineData("1h1h", "!GBLD0113@1:1")]
	[InlineData("1h30", "!GBLD0113@1:1")]
	[InlineData("-1.5m", "!GBLD0113@1:1")]
	[InlineData("5m", "!GBLD0113@1:1")]
	[InlineData("1m", "!GBLD0113@1:1")]
	[InlineData("5s1h", "!GBLD0113@1:1")]
	[InlineData("01s", "!GBLD0113@1:1")]
	[InlineData("00s", "!GBLD0113@1:1")]
	[InlineData("+5s", "!GBLD0113@1:1")]
	[InlineData("1e5s", "!GBLD0113@1:1")]
	[InlineData("1s1h", "!GBLD0113@1:1")]
	public void Next_ShouldRefuseADurationWithWrongSyntax(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A duration smaller than a tick is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-003")]
	[InlineData("0.00001ms", "!GBLD0114@1:1")]
	[InlineData("0.0001ms", "ticks:1")]
	public void Next_ShouldRefuseAPartOfATick(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>The range is that of a 64 bit tick count.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-004")]
	[InlineData("922337203685.4775808s", "!GBLD0113@1:1")]
	[InlineData("99999999999d", "!GBLD0113@1:1")]
	public void Next_ShouldRefuseADurationOutOfRange(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Dates and times keep their fields.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-005")]
	[InlineData("2024-02-29 23:59:59.1234567", "date:2024-02-29 _time:23:59:59.1234567")]
	public void Next_ShouldReadDateAndTimeLiterals(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A timestamp keeps its offset and fraction.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-006")]
	[InlineData("2026-12-12T09:30:00.500+02:00 2026-12-12T09:30:00-14:00 2026-12-12T09:30:00Z", "ts:2026-12-12T09:30:00.5000000+02:00 _ts:2026-12-12T09:30:00.0000000-14:00 _ts:2026-12-12T09:30:00.0000000+00:00")]
	public void Next_ShouldReadATimestampLiteral(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A date, time or timestamp has one form.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-007")]
	[InlineData("2026-12-12T09:30Z", "!GBLD0115@1:1")]
	[InlineData("2026-12-12T09:30:00", "!GBLD0115@1:1")]
	[InlineData("2026-12-12t09:30:00z", "!GBLD0115@1:1")]
	[InlineData("09:30", "!GBLD0115@1:1")]
	[InlineData("09:30:00.12345678", "!GBLD0115@1:1")]
	[InlineData("2026-12-12T09:30:00+14:01", "!GBLD0115@1:1")]
	[InlineData("2026-1-2", "!GBLD0115@1:1")]
	[InlineData("+2026-12-12", "!GBLD0115@1:1")]
	[InlineData("2026-12-12x", "!GBLD0115@1:1")]
	[InlineData("10:00:00x", "!GBLD0115@1:1")]
	[InlineData("2026-12-12T09:30:00Zabcdefghijklmnopqrstuvwxyz", "!GBLD0115@1:1")]
	public void Next_ShouldRefuseAWrongDateOrTimeForm(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A date or time of a valid form has to exist.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-008")]
	[InlineData("2026-02-30", "!GBLD0116@1:1")]
	[InlineData("2025-02-29", "!GBLD0116@1:1")]
	[InlineData("2026-13-01", "!GBLD0116@1:1")]
	[InlineData("0000-01-01", "!GBLD0116@1:1")]
	[InlineData("24:00:00", "!GBLD0116@1:1")]
	[InlineData("09:30:60", "!GBLD0116@1:1")]
	[InlineData("0001-01-01T00:00:00+01:00", "!GBLD0116@1:1")]
	public void Next_ShouldRefuseADateOrTimeThatDoesNotExist(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Base64 and hexadecimal literals are bytes.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-009")]
	[InlineData("b\"SGVsbG8=\" x\"cafe01\" x\"CAFE01\" b\"\" x\"\"", "bytes:48656C6C6F _bytes:CAFE01 _bytes:CAFE01 _bytes: _bytes:")]
	public void Next_ShouldReadBytesLiterals(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Base64 is padded and without whitespace or escapes.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-010")]
	[InlineData("b\"abc\"", "!GBLD0117@1:1")]
	[InlineData("b\"ab c=\"", "!GBLD0117@1:1")]
	[InlineData("b\"ab=c\"", "!GBLD0117@1:1")]
	[InlineData("b\"a-b_\"", "!GBLD0117@1:1")]
	[InlineData("b\"\\n\"", "!GBLD0117@1:1")]
	[InlineData("b\"\u00e9\"", "!GBLD0117@1:1")]
	[InlineData("b\"ab", "!GBLD0102@1:2")]
	[InlineData("b\"ab\n\"", "!GBLD0102@1:2")]
	public void Next_ShouldRefuseInvalidBase64(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Hexadecimal bytes are pairs of digits.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIT-011")]
	[InlineData("x\"abc\"", "!GBLD0118@1:1")]
	[InlineData("x\"zz\"", "!GBLD0118@1:1")]
	[InlineData("x\"ca fe\"", "!GBLD0118@1:1")]
	public void Next_ShouldRefuseInvalidHexadecimalBytes(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}
}
