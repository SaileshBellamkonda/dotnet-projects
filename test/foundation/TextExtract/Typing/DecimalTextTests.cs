// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the reader and writer of the <c>decimal</c> type of format version 3: the accepted forms, the exact fit in a
/// <see cref="decimal"/> without rounding, the canonical text without scale, and the value as a cell gives it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines.")]
public sealed class DecimalTextTests
{
	/// <summary>The valid texts of the specification with their canonical text.</summary>
	public static TheoryData<string, string> Valid => new()
	{
		{ "0", "0" },
		{ "5", "5" },
		{ "-7.92", "-7.92" },
		{ "+3.14", "3.14" },
		{ "007.500", "7.5" },
		{ "1.50", "1.5" },
		{ "12.0", "12" },
		{ "100", "100" },
		{ "-0", "0" },
		{ "-0.000", "0" },
		{ "79228162514264337593543950335", "79228162514264337593543950335" },
		{ "-79228162514264337593543950335", "-79228162514264337593543950335" },
		{ "0.0000000000000000000000000001", "0.0000000000000000000000000001" },
		{ "7.9228162514264337593543950335", "7.9228162514264337593543950335" },
		{ "1.00000000000000000000000000000000", "1" },
		{ "-0.0000000000000000000000000001", "-0.0000000000000000000000000001" },
		{ "0000000000000000000000000000000000000000001", "1" },
		{ "1.2300000000000000000000000000000000000000000", "1.23" },
		{ "79228162514264337593543950335.000000000000000000000000000000000", "79228162514264337593543950335" },
	};

	/// <summary>The texts the specification refuses, and a few beside them.</summary>
	public static TheoryData<string> Invalid => new()
	{
		"79228162514264337593543950336",
		"0.00000000000000000000000000001",
		"8.0000000000000000000000000001",
		".5",
		"5.",
		".",
		"+",
		"-",
		"--1",
		"+-1",
		"1e3",
		"1E3",
		"0x1A",
		"NaN",
		"Infinity",
		"N/A",
		"1,5",
		"1,000.5",
		"1 000",
		"1.2.3",
		"45.5%",
		" 1",
		"1 ",
		"\u0661",
		string.Empty,
		"1.\u0661",
		"792281625142643375935439503350",
		"340282366920938463463374607431768211456",
		"100000000000000000000000000000000000000000000000000",
	};

	/// <summary>A valid text reads, and its canonical text is the number without a scale of its own.</summary>
	/// <param name="text">The text.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(Valid))]
	public void TryParse_ValidText_GivesTheCanonicalNumber(string text, string canonical)
	{
		// Arrange
		Span<char> buffer = stackalloc char[DecimalText.MAX_LENGTH];

		// Act
		bool parsed = DecimalText.TryParse(text, out decimal value);
		int written = DecimalText.Format(value, buffer);

		// Assert
		Assert.True(parsed);
		Assert.Equal(canonical, new string(buffer[..written]));
	}

	/// <summary>The values at the ends of the range are those of the type, and the smallest fraction has the largest scale.</summary>
	[Fact]
	public void TryParse_EndsOfTheRange_GiveTheValuesOfTheType()
	{
		// Arrange & Act
		bool top = DecimalText.TryParse("79228162514264337593543950335", out decimal maximum);
		bool bottom = DecimalText.TryParse("-79228162514264337593543950335", out decimal minimum);
		bool tiny = DecimalText.TryParse("0.0000000000000000000000000001", out decimal smallest);
		bool scaled = DecimalText.TryParse("7.9228162514264337593543950335", out decimal exact);

		// Assert
		Assert.True(top && bottom && tiny && scaled);
		Assert.Equal(decimal.MaxValue, maximum);
		Assert.Equal(decimal.MinValue, minimum);
		Assert.Equal(new decimal(1, 0, 0, false, 28), smallest);
		Assert.Equal(new decimal(-1, -1, -1, false, 28), exact);
		Assert.Equal(28, exact.Scale);
	}

	/// <summary>The value has the smallest scale that holds it, and zero is not negative.</summary>
	/// <param name="text">The text.</param>
	/// <param name="scale">The scale of the value.</param>
	[Theory]
	[InlineData("1.50", 1)]
	[InlineData("12.000", 0)]
	[InlineData("100", 0)]
	[InlineData("-0.000", 0)]
	[InlineData("0.010", 2)]
	public void TryParse_AnyFraction_KeepsTheSmallestScale(string text, int scale)
	{
		// Arrange & Act
		Assert.True(DecimalText.TryParse(text, out decimal value));

		// Assert
		Assert.Equal(scale, value.Scale);
	}

	/// <summary>A negative zero is the zero without a sign.</summary>
	[Fact]
	public void TryParse_NegativeZero_IsNotNegative()
	{
		// Arrange & Act
		Assert.True(DecimalText.TryParse("-0.00", out decimal value));

		// Assert: the sign bit of a negative zero would be set.
		Assert.False(decimal.IsNegative(value));
	}

	/// <summary>A text that is not a number of the type, or that would need rounding, is refused with the value zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = DecimalText.TryParse(text, out decimal value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0m, value);
	}

	/// <summary>The text of a captured decimal cell is kept, and its canonical text and value come from it.</summary>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(Valid))]
	public void Extract_DecimalField_GivesTheTextTheCanonicalTextAndTheValue(string text, string canonical)
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 3\nfield D `\\S+` as decimal\nstate S\n  match `{{D}}$` then emit\n");

		// Act
		FieldValue cell = Assert.Single(template.Extract(text + "\n", ExtractOptions.Default with { StrictTypes = true }).Records)["D"];

		// Assert
		Assert.Equal(FieldType.Decimal, cell.Type);
		Assert.Equal(text, cell.Text);
		Assert.Equal(canonical, cell.Canonical);
		Assert.True(cell.TryGetDecimal(out decimal value));
		Assert.Equal(decimal.Parse(canonical, CultureInfo.InvariantCulture), value);
		Assert.Equal(canonical, value.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>The accessors of other types answer no for a decimal cell, and the decimal accessor answers no for other cells.</summary>
	[Fact]
	public void Accessors_OfADecimalCell_AnswerOnlyForDecimal()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 3\nfield D `\\S+` as decimal\nfield I `\\S+` as int\nstate S\n  match `{{D}} {{I}}$` then emit\n");
		ExtractRecord record = Assert.Single(template.Extract("5 5\n").Records);

		// Act & Assert
		Assert.False(record["D"].TryGetInt64(out long signed));
		Assert.Equal(0L, signed);
		Assert.False(record["D"].TryGetUInt64(out _));
		Assert.False(record["D"].TryGetAddress(out _));
		Assert.False(record["D"].TryGetPrefix(out _, out _));
		Assert.False(record["I"].TryGetDecimal(out decimal other));
		Assert.Equal(0m, other);
		Assert.False(FieldValue.FromText("5").TryGetDecimal(out _));
	}

	/// <summary>The type is read without culture: another culture of the thread changes neither the text accepted nor the canonical text.</summary>
	[Fact]
	public void TryParse_UnderAnotherCulture_GivesTheSameResult()
	{
		// Arrange
		CultureInfo previous = CultureInfo.CurrentCulture;
		CultureInfo comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		comma.NumberFormat.NumberDecimalSeparator = ",";
		comma.NumberFormat.NegativeSign = "~";
		Span<char> buffer = stackalloc char[DecimalText.MAX_LENGTH];
		try
		{
			CultureInfo.CurrentCulture = comma;

			// Act
			bool parsed = DecimalText.TryParse("-1.5", out decimal value);
			int written = DecimalText.Format(value, buffer);

			// Assert
			Assert.True(parsed);
			Assert.False(DecimalText.TryParse("1,5", out _));
			Assert.Equal("-1.5", new string(buffer[..written]));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}
}
