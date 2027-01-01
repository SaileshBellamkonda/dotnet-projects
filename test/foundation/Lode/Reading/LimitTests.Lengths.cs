// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

public sealed partial class LimitTests
{
	/// <summary>A length equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-009")]
	[InlineData("a: \"abcd\"", "{a: \"abcd\"}")]
	public void Read_ShouldReadAStringOfTheLargestLength(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxStringBytes = 4 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The length is in UTF-8 bytes of the value.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-009")]
	[InlineData("a: \"abcde\"", 1, 4)]
	[InlineData("a: \"\u00e9\u00e9\u00e9\"", 1, 4)]
	[InlineData("a: x\"0102030405\"", 1, 4)]
	[InlineData("a: r#\"abcde\"#", 1, 4)]
	[InlineData("a: \"\\u{1F600}x\"", 1, 4)]
	[InlineData("a: @uri(\"abcde\")", 1, 9)]
	public void Read_ShouldRefuseAStringOrBytesValueThatIsTooLong(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxStringBytes = 4 } });

		// Assert
		outcome.AssertError("GBLD0013", line, column);
	}

	/// <summary>The length is checked before the string is allocated.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-010")]
	public void Read_ShouldRefuseAHugeStringBeforeBuildingIt()
	{
		// Arrange
		byte[] utf8 = new byte[5 + (5 * 1024 * 1024)];
		utf8.AsSpan().Fill((byte)'x');
		"a: \""u8.CopyTo(utf8);
		utf8[^1] = (byte)'"';

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		outcome.AssertError("GBLD0013", 1, 4);
		Assert.InRange(allocated, 0, (1024 * 1024) - 1);
	}

	/// <summary>A length equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-011")]
	[InlineData("abc: 1", "{abc: 1}")]
	public void Read_ShouldReadAKeyOfTheLargestLength(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxKeyBytes = 3 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Keys, labels, key segments and tag names are bounded.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-011")]
	[InlineData("abcd: 1", 1, 1)]
	[InlineData("\"\u00e9\u00e9\": 1", 1, 1)]
	[InlineData("a \"abcd\" { }", 1, 3)]
	[InlineData("a.abcd: 1", 1, 3)]
	[InlineData("a: @abcd", 1, 4)]
	public void Read_ShouldRefuseAKeyLabelOrTagNameThatIsTooLong(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxKeyBytes = 3 } });

		// Assert
		outcome.AssertError("GBLD0014", line, column);
	}

	/// <summary>A length equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-012")]
	[InlineData("a: 1234", "{a: 1234}")]
	public void Read_ShouldReadANumberOfTheLargestLength(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNumberChars = 4 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Signs, separators and units all count.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-012")]
	[InlineData("a: 12345", 1, 4)]
	[InlineData("a: -1234", 1, 4)]
	[InlineData("a: 1_000", 1, 4)]
	[InlineData("a: 1.234", 1, 4)]
	[InlineData("a: 1h30min", 1, 4)]
	[InlineData("a: @decimal(\"12345\")", 1, 13)]
	[InlineData("a: @duration(\"1000s\")", 1, 14)]
	public void Read_ShouldRefuseANumberOrDurationThatIsTooLong(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNumberChars = 4 } });

		// Assert
		outcome.AssertError("GBLD0015", line, column);
	}

	/// <summary>The length is checked before the number is built.</summary>
	/// <param name="prefix">The text before the digits.</param>
	/// <param name="suffix">The text after the digits.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-013")]
	[InlineData("a: ", "", 4)]
	[InlineData("a: @decimal(\"", "\")", 13)]
	public void Read_ShouldRefuseAHugeNumberBeforeParsingIt(string prefix, string suffix, int column)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(prefix + new string('9', 1_000_000) + suffix);

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		outcome.AssertError("GBLD0015", 1, column);
		Assert.InRange(allocated, 0, (1024 * 1024) - 1);
	}
}
