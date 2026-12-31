// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Model;

/// <summary>
/// Tests of the standard tags.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StandardTagTests
{
	/// <summary>The duration tag gives the value of the literal.</summary>
	/// <param name="tagged">The tagged spelling.</param>
	/// <param name="literal">The literal spelling.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-001")]
	[Trait("Category", "Pending")]
	[InlineData("@duration(\"90min\")", "1h30min")]
	[InlineData("@duration(\"0.5min\")", "30s")]
	public void Read_ShouldReadADurationTagAsADuration(string tagged, string literal)
	{
		// Act
		LodeNode first = LodeInput.Read(tagged).AssertRead();
		LodeNode second = LodeInput.Read(literal).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(second), LodeNotation.Of(first));
		Assert.True(first.Equals(second));
	}

	/// <summary>The datetime, date and time tags give the values of the literals.</summary>
	/// <param name="tagged">The tagged spelling.</param>
	/// <param name="literal">The literal spelling.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-002")]
	[Trait("Category", "Pending")]
	[InlineData("@datetime(\"2026-12-12T09:30:00.500+00:00\")", "2026-12-12T09:30:00.5Z")]
	[InlineData("@date(\"2026-12-12\")", "2026-12-12")]
	[InlineData("@time(\"09:30:00.000\")", "09:30:00")]
	public void Read_ShouldReadTimeRelatedTags(string tagged, string literal)
	{
		// Act
		LodeNode first = LodeInput.Read(tagged).AssertRead();
		LodeNode second = LodeInput.Read(literal).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(second), LodeNotation.Of(first));
		Assert.True(first.Equals(second));
	}

	/// <summary>The decimal tag gives a Number in normalized text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-003")]
	[Trait("Category", "Pending")]
	[InlineData("[@decimal(\"19.90\"), @decimal(\"1E+3\"), @decimal(\"1\"), @decimal(\"-0.5\")]", "[n:19.90, n:1e3, n:1, n:-0.5]")]
	public void Read_ShouldReadADecimalTagAsANumber(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The tagged decimal equals the literal.</summary>
	/// <param name="tagged">The tagged spelling.</param>
	/// <param name="literal">The literal spelling.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-003")]
	[Trait("Category", "Pending")]
	[InlineData("@decimal(\"19.90\")", "19.90")]
	public void Read_ShouldEqualADecimalTagToItsLiteral(string tagged, string literal)
	{
		// Act
		LodeNode first = LodeInput.Read(tagged).AssertRead();
		LodeNode second = LodeInput.Read(literal).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(second), LodeNotation.Of(first));
		Assert.True(first.Equals(second));
	}

	/// <summary>Both spellings are one Uuid.</summary>
	/// <param name="tagged">The tagged spelling.</param>
	/// <param name="literal">The literal spelling.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-004")]
	[Trait("Category", "Pending")]
	[InlineData("@uuid(\"6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11\")", "@uuid(\"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11\")")]
	public void Read_ShouldIgnoreTheCaseOfAUuid(string tagged, string literal)
	{
		// Act
		LodeNode first = LodeInput.Read(tagged).AssertRead();
		LodeNode second = LodeInput.Read(literal).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(second), LodeNotation.Of(first));
		Assert.True(first.Equals(second));
	}

	/// <summary>Addresses are compared as addresses, not as text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-005")]
	[Trait("Category", "Pending")]
	[InlineData("[@ip(\"10.0.0.1\"), @ip(\"2001:DB8:0:0:0:0:0:1\"), @ip(\"2001:db8::1\"), @ip(\"::ffff:10.0.0.1\")]", "[ip:10.0.0.1, ip:2001:db8::1, ip:2001:db8::1, ip:::ffff:10.0.0.1]")]
	public void Read_ShouldReadIpAddresses(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A mapped IPv6 address is not the IPv4 address.</summary>
	[Fact]
	[Trait("Case", "TC-STDTAG-005")]
	[Trait("Category", "Pending")]
	public void Read_ShouldNotEqualAMappedAddressToItsIpv4Address()
	{
		// Act
		IReadOnlyList<LodeNode> values = Assert.IsType<LodeList>(LodeInput.Read("[@ip(\"10.0.0.1\"), @ip(\"::ffff:10.0.0.1\")]").AssertRead()).Items;

		// Assert
		Assert.False(values[0].Equals(values[1]));
	}

	/// <summary>A URI is compared by its text, which is not normalized.</summary>
	[Fact]
	[Trait("Case", "TC-STDTAG-006")]
	[Trait("Category", "Pending")]
	public void Read_ShouldKeepTheTextOfAUri()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("[@uri(\"HTTP://Example.com/a\"), @uri(\"http://example.com/a\"), @uri(\"../x?y#z\")]");

		// Assert
		outcome.AssertData("[uri:HTTP://Example.com/a, uri:http://example.com/a, uri:../x?y#z]");
		IReadOnlyList<LodeNode> values = Assert.IsType<LodeList>(outcome.AssertRead()).Items;
		Assert.False(values[0].Equals(values[1]));
	}

	/// <summary>The literals and tags give the same octet.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-007")]
	[Trait("Category", "Pending")]
	[InlineData("[b\"Cg==\", @b64(\"Cg==\"), x\"0a\", @hex(\"0A\")]", "[bytes:0A, bytes:0A, bytes:0A, bytes:0A]")]
	public void Read_ShouldReadEveryBytesSpellingAsOneValue(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The float tag gives the non-finite values.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-008")]
	[Trait("Category", "Pending")]
	[InlineData("[@f64(\"nan\"), @f64(\"inf\"), @f64(\"-inf\")]", "[f:NaN, f:Infinity, f:-Infinity]")]
	public void Read_ShouldReadNonFiniteFloats(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A standard tag takes one string.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-009")]
	[Trait("Category", "Pending")]
	[InlineData("a: @duration", 1, 4)]
	[InlineData("a: @duration()", 1, 4)]
	[InlineData("a: @duration(5)", 1, 4)]
	[InlineData("a: @uuid(null)", 1, 4)]
	[InlineData("a: @ip([\"x\"])", 1, 4)]
	public void Read_ShouldRefuseAStandardTagWithoutAStringArgument(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0303", line, column);
	}

	/// <summary>The argument is checked and reported at its position.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-STDTAG-010")]
	[Trait("Category", "Pending")]
	[InlineData("a: @duration(\"5m\")", 1, 14)]
	[InlineData("a: @datetime(\"2026-12-12 09:30:00Z\")", 1, 14)]
	[InlineData("a: @date(\"2026-02-30\")", 1, 10)]
	[InlineData("a: @time(\"09:30\")", 1, 10)]
	[InlineData("a: @decimal(\"abc\")", 1, 13)]
	[InlineData("a: @uuid(\"6f1c2c4e0a3b4c559d521d1f0f6c9a11\")", 1, 10)]
	[InlineData("a: @ip(\"010.0.0.1\")", 1, 8)]
	[InlineData("a: @ip(\"fe80::1%1\")", 1, 8)]
	[InlineData("a: @ip(\"10.0.0.0/8\")", 1, 8)]
	[InlineData("a: @uri(\"a b\")", 1, 9)]
	[InlineData("a: @hex(\"abc\")", 1, 9)]
	[InlineData("a: @b64(\"Cg\")", 1, 9)]
	[InlineData("a: @b64(\"Cg ==\")", 1, 9)]
	[InlineData("a: @f64(\"NaN\")", 1, 9)]
	[InlineData("a: @duration(\"9999999999d\")", 1, 14)]
	public void Read_ShouldRefuseAStandardTagArgumentWithAWrongFormat(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0304", line, column);
	}
}
