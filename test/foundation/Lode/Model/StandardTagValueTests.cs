// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// Tests of <see cref="StandardTags"/>, without the reader.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StandardTagValueTests
{
	/// <summary>Two spellings of one length are one value.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	/// <param name="other">The argument of the same value.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-001")]
	[InlineData("duration", "90min", "1h30min")]
	[InlineData("duration", "0.5min", "30s")]
	public void TryCreate_ShouldNormalizeADuration(string tag, string argument, string other)
	{
		// Act
		LodeNode first = Value(tag, argument);
		LodeNode second = Value(tag, other);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>A zero offset and a zero fraction have one value.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	/// <param name="other">The argument of the same value.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-002")]
	[InlineData("datetime", "2026-12-12T09:30:00.500+00:00", "2026-12-12T09:30:00.5Z")]
	[InlineData("time", "09:30:00.000", "09:30:00")]
	[InlineData("date", "2026-12-12", "2026-12-12")]
	[InlineData("datetime", "2026-12-12T09:30:00-00:00", "2026-12-12T09:30:00Z")]
	public void TryCreate_ShouldNormalizeTimeRelatedValues(string tag, string argument, string other)
	{
		// Act
		LodeNode first = Value(tag, argument);
		LodeNode second = Value(tag, other);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>The decimal tag keeps the digits and normalizes the spelling.</summary>
	/// <param name="argument">Its argument.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-003")]
	[InlineData("19.90", "19.90")]
	[InlineData("1E+3", "1e3")]
	[InlineData("1", "1")]
	[InlineData("-0.5", "-0.5")]
	[InlineData("+1_0.5_0", "10.50")]
	[InlineData("1e-007", "1e-7")]
	[InlineData("1e00", "1e0")]
	[InlineData("5e-00", "5e0")]
	public void TryCreate_ShouldNormalizeADecimal(string argument, string expected)
	{
		// Act
		LodeNode value = Value("decimal", argument);

		// Assert
		Assert.Equal(expected, Assert.IsType<LodeNumber>(value).Text);
	}

	/// <summary>Both spellings are one Uuid.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	/// <param name="other">The argument of the same value.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-004")]
	[InlineData("uuid", "6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11", "6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11")]
	public void TryCreate_ShouldIgnoreTheCaseOfAUuid(string tag, string argument, string other)
	{
		// Act
		LodeNode first = Value(tag, argument);
		LodeNode second = Value(tag, other);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>Two IPv6 spellings are one address.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	/// <param name="other">The argument of the same value.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-005")]
	[InlineData("ip", "2001:DB8:0:0:0:0:0:1", "2001:db8::1")]
	public void TryCreate_ShouldCompareAddressesAsAddresses(string tag, string argument, string other)
	{
		// Act
		LodeNode first = Value(tag, argument);
		LodeNode second = Value(tag, other);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>A mapped IPv6 address is not the IPv4 address.</summary>
	[Fact]
	[Trait("Case", "TC-STDTAG-005")]
	public void TryCreate_ShouldNotEqualAMappedAddressToItsIpv4Address()
	{
		// Act
		LodeNode mapped = Value("ip", "::ffff:10.0.0.1");
		LodeNode plain = Value("ip", "10.0.0.1");

		// Assert
		Assert.NotEqual(plain, mapped);
	}

	/// <summary>A URI reference is not normalized.</summary>
	/// <param name="argument">Its argument.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-006")]
	[InlineData("HTTP://Example.com/a")]
	[InlineData("http://example.com/a")]
	[InlineData("../x?y#z")]
	[InlineData("")]
	[InlineData("//user@[2001:db8::1]:8080/a%20b")]
	[InlineData("mailto:a@example.com")]
	[InlineData("http://[v1.a:b]/")]
	[InlineData("urn:isbn:0")]
	[InlineData("?q")]
	[InlineData("#f")]
	public void TryCreate_ShouldKeepTheTextOfAUri(string argument)
	{
		// Act
		LodeNode value = Value("uri", argument);

		// Assert
		Assert.Equal(argument, Assert.IsType<LodeUri>(value).Text);
	}

	/// <summary>Both cases are one Bytes value.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	/// <param name="other">The argument of the same value.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-007")]
	[InlineData("hex", "0A", "0a")]
	public void TryCreate_ShouldReadHexadecimalInEitherCase(string tag, string argument, string other)
	{
		// Act
		LodeNode first = Value(tag, argument);
		LodeNode second = Value(tag, other);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>The base64 and hexadecimal tags give the same octet.</summary>
	[Fact]
	[Trait("Case", "TC-STDTAG-007")]
	public void TryCreate_ShouldReadEveryBytesTagAsOneValue()
	{
		// Act
		LodeNode base64 = Value("b64", "Cg==");
		LodeNode hexadecimal = Value("hex", "0A");

		// Assert
		Assert.Equal(new LodeBytes([0x0A]), base64);
		Assert.Equal(base64, hexadecimal);
		Assert.Equal(base64, Value("b64", "Ch=="));
	}

	/// <summary>The float tag gives the non-finite values.</summary>
	/// <param name="argument">Its argument.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-008")]
	[InlineData("nan", "NaN")]
	[InlineData("inf", "Infinity")]
	[InlineData("-inf", "-Infinity")]
	public void TryCreate_ShouldReadNonFiniteFloats(string argument, string expected)
	{
		// Act
		LodeNode value = Value("f64", argument);

		// Assert
		Assert.Equal(expected, Assert.IsType<LodeFloat>(value).Value.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>An argument that does not have the format gives no value.</summary>
	/// <param name="tag">The standard tag.</param>
	/// <param name="argument">Its argument.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-010")]
	[InlineData("duration", "5m")]
	[InlineData("datetime", "2026-12-12 09:30:00Z")]
	[InlineData("date", "2026-02-30")]
	[InlineData("time", "09:30")]
	[InlineData("decimal", "abc")]
	[InlineData("uuid", "6f1c2c4e0a3b4c559d521d1f0f6c9a11")]
	[InlineData("ip", "010.0.0.1")]
	[InlineData("ip", "fe80::1%1")]
	[InlineData("ip", "10.0.0.0/8")]
	[InlineData("uri", "a b")]
	[InlineData("hex", "abc")]
	[InlineData("b64", "Cg")]
	[InlineData("b64", "Cg ==")]
	[InlineData("f64", "NaN")]
	[InlineData("duration", "9999999999d")]
	[InlineData("decimal", "01")]
	[InlineData("decimal", "1.")]
	[InlineData("decimal", ".5")]
	[InlineData("decimal", "1__0")]
	[InlineData("decimal", "1_")]
	[InlineData("decimal", "0x1")]
	[InlineData("decimal", "0b1")]
	[InlineData("decimal", "1e")]
	[InlineData("decimal", "")]
	[InlineData("uuid", "{6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11}")]
	[InlineData("ip", "1.2.3")]
	[InlineData("ip", "1.2.3.256")]
	[InlineData("ip", "[::1]")]
	[InlineData("ip", "00000::1")]
	[InlineData("ip", "::ffff:010.0.0.1")]
	[InlineData("ip", "1:2:3:4:5:6:7:8:9")]
	[InlineData("uri", "a%2")]
	[InlineData("uri", "1:a")]
	[InlineData("uri", "http://[::1")]
	[InlineData("uri", "http://h:8a/")]
	[InlineData("uri", "a#b#c")]
	[InlineData("uri", "\u00e9")]
	[InlineData("b64", "Cg==Cg==")]
	[InlineData("b64", "====")]
	[InlineData("hex", "0x")]
	[InlineData("time", "24:00:00")]
	[InlineData("datetime", "0001-01-01T00:00:00+01:00")]
	public void TryCreate_ShouldRefuseAWrongFormat(string tag, string argument)
	{
		// Act
		bool created = StandardTags.TryCreate(tag, argument, out LodeNode? value);

		// Assert
		Assert.False(created);
		Assert.Null(value);
	}

	/// <summary>A long argument is refused by its length or in one pass.</summary>
	/// <param name="tag">The standard tag.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-010")]
	[InlineData("duration")]
	[InlineData("datetime")]
	[InlineData("date")]
	[InlineData("time")]
	[InlineData("decimal")]
	[InlineData("uuid")]
	[InlineData("ip")]
	[InlineData("uri")]
	[InlineData("hex")]
	[InlineData("b64")]
	[InlineData("f64")]
	public void TryCreate_ShouldRefuseAHugeArgumentOfAFixedLengthFormat(string tag)
	{
		// Arrange
		string argument = new(' ', 4 * 1024 * 1024);

		// Act
		bool created = StandardTags.TryCreate(tag, argument, out LodeNode? _);

		// Assert
		Assert.False(created);
	}

	/// <summary>Each unit and their sums are ticks.</summary>
	/// <param name="text">The text.</param>
	/// <param name="ticks">The expected ticks.</param>
	[Theory]
	[Trait("Case", "TC-LIT-001")]
	[InlineData("1d", 864000000000L)]
	[InlineData("1h30min", 54000000000L)]
	[InlineData("250ms", 2500000L)]
	[InlineData("0.5min", 300000000L)]
	[InlineData("-2s", -20000000L)]
	[InlineData("0s", 0L)]
	[InlineData("1d2h3min4s5ms", 937840050000L)]
	[InlineData("1_000ms", 10000000L)]
	[InlineData("0.000_1ms", 1L)]
	[InlineData("1_0.5_0s", 105000000L)]
	public void ParseDuration_ShouldReadEveryUnit(string text, long ticks)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseDuration(text, out TimeSpan value);

		// Assert
		Assert.Equal((LiteralStatus.Valid, ticks), (outcome, value.Ticks));
	}

	/// <summary>Units appear once, from the largest, and m is no unit.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-002")]
	[InlineData("30s1h", 1)]
	[InlineData("1h1h", 1)]
	[InlineData("1h30", 1)]
	[InlineData("-1.5m", 1)]
	[InlineData("5m", 1)]
	[InlineData("1m", 1)]
	[InlineData("5s1h", 1)]
	[InlineData("", 1)]
	[InlineData("-", 1)]
	[InlineData(".5s", 1)]
	[InlineData("1.s", 1)]
	[InlineData("01h", 1)]
	[InlineData("00s", 1)]
	[InlineData("0_1s", 1)]
	[InlineData("1h05min", 1)]
	[InlineData("1__0s", 1)]
	[InlineData("1_s", 1)]
	[InlineData("_1s", 1)]
	[InlineData("1._5s", 1)]
	[InlineData("1.5_s", 1)]
	[InlineData("1_.5s", 1)]
	public void ParseDuration_ShouldTellAWrongForm(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseDuration(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	/// <summary>A part of a tick is not rounded.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-003")]
	[InlineData("0.00001ms", 3)]
	[InlineData("0.0001ms", 0)]
	[InlineData("0.000000000000001d", 3)]
	[InlineData("0.00000000000000000000000000000000000000001d", 3)]
	[InlineData("1.0000000000000000000000000000000000000000d", 0)]
	public void ParseDuration_ShouldTellAFractionOfATick(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseDuration(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	/// <summary>The range is that of a 64 bit tick count.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-004")]
	[InlineData("922337203685.4775807s", 0)]
	[InlineData("-922337203685.4775808s", 0)]
	[InlineData("922337203685.4775808s", 4)]
	[InlineData("99999999999d", 4)]
	[InlineData("99999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999d", 4)]
	public void ParseDuration_ShouldTellAValueOutOfRange(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseDuration(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	/// <summary>A timestamp has one form.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-007")]
	[InlineData("2026-12-12T09:30Z", 1)]
	[InlineData("2026-12-12T09:30:00", 1)]
	[InlineData("2026-12-12t09:30:00z", 1)]
	[InlineData("2026-12-12T09:30:00+14:01", 1)]
	[InlineData("2026-12-12T09:30:00.12345678Z", 1)]
	[InlineData("0001-01-01T00:00:00+01:00", 2)]
	[InlineData("9999-12-31T23:59:59-01:00", 2)]
	public void ParseTimestamp_ShouldTellAWrongForm(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseTimestamp(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	/// <summary>A date of a valid form has to exist.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-008")]
	[InlineData("2026-02-30", 2)]
	[InlineData("2025-02-29", 2)]
	[InlineData("2026-13-01", 2)]
	[InlineData("0000-01-01", 2)]
	public void ParseDate_ShouldTellADateThatDoesNotExist(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseDate(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	/// <summary>A time of a valid form has to exist.</summary>
	/// <param name="text">The text.</param>
	/// <param name="status">The expected outcome.</param>
	[Theory]
	[Trait("Case", "TC-LIT-008")]
	[InlineData("24:00:00", 2)]
	[InlineData("09:30:60", 2)]
	[InlineData("23:59:59.1234567", 0)]
	public void ParseTime_ShouldTellATimeThatDoesNotExist(string text, int status)
	{
		// Act
		LiteralStatus outcome = StandardTags.ParseTime(text, out _);

		// Assert
		Assert.Equal((LiteralStatus)status, outcome);
	}

	private static LodeNode Value(string tag, string argument)
	{
		Assert.True(StandardTags.TryCreate(tag, argument, out LodeNode? value));
		return value;
	}
}
