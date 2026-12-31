// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of duration, date, time and bytes literals.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LiteralTests
{
	/// <summary>Each unit and their sums are ticks.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-001")]
	[Trait("Category", "Pending")]
	[InlineData("[1d, 1h30min, 250ms, 0.5min, -2s, 0s, 1d2h3min4s5ms]", "[ticks:864000000000, ticks:54000000000, ticks:2500000, ticks:300000000, ticks:-20000000, ticks:0, ticks:937840050000]")]
	public void Read_ShouldReadDurationUnits(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Units appear once, from the largest, and m is no unit.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-002")]
	[Trait("Category", "Pending")]
	[InlineData("a: 30s1h", 1, 4)]
	[InlineData("a: 1h1h", 1, 4)]
	[InlineData("a: 1h30", 1, 4)]
	[InlineData("a: -1.5m", 1, 4)]
	[InlineData("a: 5m", 1, 4)]
	[InlineData("a: 1m", 1, 4)]
	[InlineData("a: 5s1h", 1, 4)]
	public void Read_ShouldRefuseADurationWithWrongSyntax(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0113", line, column);
	}

	/// <summary>A duration smaller than a tick is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-003")]
	[Trait("Category", "Pending")]
	[InlineData("a: 0.00001ms", 1, 4)]
	public void Read_ShouldRefuseADurationThatIsNotWholeTicks(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0114", line, column);
	}

	/// <summary>A ten thousandth of a millisecond is one tick.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-003")]
	[Trait("Category", "Pending")]
	[InlineData("a: 0.0001ms", "{a: ticks:1}")]
	public void Read_ShouldReadADurationOfOneTick(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The range is that of a 64 bit tick count.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-004")]
	[Trait("Category", "Pending")]
	[InlineData("a: 922337203685.4775807s", "{a: ticks:9223372036854775807}")]
	[InlineData("a: -922337203685.4775808s", "{a: ticks:-9223372036854775808}")]
	public void Read_ShouldReadTheLargestAndSmallestDurations(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A duration beyond the tick range is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-004")]
	[Trait("Category", "Pending")]
	[InlineData("a: 922337203685.4775808s", 1, 4)]
	[InlineData("a: 99999999999d", 1, 4)]
	public void Read_ShouldRefuseADurationOutOfRange(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0113", line, column);
	}

	/// <summary>Dates and times keep their fields and seven fraction digits.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-005")]
	[Trait("Category", "Pending")]
	[InlineData("[2026-12-12, 0001-01-01, 9999-12-31, 2024-02-29, 09:30:00, 23:59:59.1234567]", "[date:2026-12-12, date:0001-01-01, date:9999-12-31, date:2024-02-29, time:09:30:00.0000000, time:23:59:59.1234567]")]
	public void Read_ShouldReadDateAndTimeLiterals(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A timestamp keeps its offset and fraction.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-006")]
	[Trait("Category", "Pending")]
	[InlineData("[2026-12-12T09:30:00Z, 2026-12-12T09:30:00.500+02:00, 2026-12-12T09:30:00-14:00]", "[ts:2026-12-12T09:30:00.0000000+00:00, ts:2026-12-12T09:30:00.5000000+02:00, ts:2026-12-12T09:30:00.0000000-14:00]")]
	public void Read_ShouldReadTimestampLiterals(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A date, time or timestamp has one form.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-007")]
	[Trait("Category", "Pending")]
	[InlineData("a: 2026-12-12T09:30Z", 1, 4)]
	[InlineData("a: 2026-12-12T09:30:00", 1, 4)]
	[InlineData("a: 2026-12-12t09:30:00z", 1, 4)]
	[InlineData("a: 09:30", 1, 4)]
	[InlineData("a: 09:30:00.12345678", 1, 4)]
	[InlineData("a: 2026-12-12T09:30:00+14:01", 1, 4)]
	[InlineData("a: 2026-1-2", 1, 4)]
	public void Read_ShouldRefuseAnInvalidDateOrTimeForm(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0115", line, column);
	}

	/// <summary>A date or time of a valid form has to exist.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-008")]
	[Trait("Category", "Pending")]
	[InlineData("a: 2026-02-30", 1, 4)]
	[InlineData("a: 2025-02-29", 1, 4)]
	[InlineData("a: 2026-13-01", 1, 4)]
	[InlineData("a: 0000-01-01", 1, 4)]
	[InlineData("a: 24:00:00", 1, 4)]
	[InlineData("a: 09:30:60", 1, 4)]
	public void Read_ShouldRefuseADateOrTimeThatDoesNotExist(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0116", line, column);
	}

	/// <summary>Base64 and hexadecimal literals are Bytes.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIT-009")]
	[Trait("Category", "Pending")]
	[InlineData("[b\"SGVsbG8=\", x\"cafe01\", x\"CAFE01\", b\"\", x\"\"]", "[bytes:48656C6C6F, bytes:CAFE01, bytes:CAFE01, bytes:, bytes:]")]
	public void Read_ShouldReadBytesLiterals(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Base64 is padded and of the standard alphabet, without whitespace or escapes.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-010")]
	[Trait("Category", "Pending")]
	[InlineData("a: b\"abc\"", 1, 4)]
	[InlineData("a: b\"ab c=\"", 1, 4)]
	[InlineData("a: b\"ab=c\"", 1, 4)]
	[InlineData("a: b\"a-b_\"", 1, 4)]
	[InlineData("a: b\"\\n\"", 1, 4)]
	public void Read_ShouldRefuseInvalidBase64(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0117", line, column);
	}

	/// <summary>Hexadecimal bytes are pairs of digits.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIT-011")]
	[Trait("Category", "Pending")]
	[InlineData("a: x\"abc\"", 1, 4)]
	[InlineData("a: x\"zz\"", 1, 4)]
	[InlineData("a: x\"ca fe\"", 1, 4)]
	public void Read_ShouldRefuseInvalidHexadecimalBytes(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0118", line, column);
	}
}
