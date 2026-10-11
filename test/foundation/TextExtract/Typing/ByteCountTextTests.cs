// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the reader of the <c>bytes</c> type (section 5.1 of the TextExtract specification): digits and an optional unit in exactly the case of the type, one optional space,
/// powers of 1024, and the product that must fit an unsigned 64-bit integer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ByteCountTextTests
{
	private static readonly string[][] UNITS =
	[
		["B"],
		["K", "KB", "KiB"],
		["M", "MB", "MiB"],
		["G", "GB", "GiB"],
		["T", "TB", "TiB"],
	];

	private static readonly string[] SEPARATORS = [string.Empty, " "];

	/// <summary>Every unit, with and without the space, multiplies by its power of 1024.</summary>
	[Fact]
	public void TryParse_EveryUnit_MultipliesByThePowerOf1024()
	{
		for (int power = 0; power < UNITS.Length; power++)
		{
			ulong factor = 1UL << (10 * power);
			foreach (string unit in UNITS[power])
			{
				foreach (string separator in SEPARATORS)
				{
					// Act
					bool parsed = ByteCountText.TryParse("3" + separator + unit, 2, out ulong value);

					// Assert
					Assert.True(parsed, "3" + separator + unit);
					Assert.Equal(3 * factor, value);
				}
			}
		}
	}

	/// <summary>The unit is compared in exactly the case of the type: another case, a mix, or a unit that the type does not know is refused.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("1b")]
	[InlineData("1k")]
	[InlineData("1kb")]
	[InlineData("1Kb")]
	[InlineData("1kB")]
	[InlineData("1KIB")]
	[InlineData("1Kib")]
	[InlineData("1kiB")]
	[InlineData("1m")]
	[InlineData("1mb")]
	[InlineData("1Mib")]
	[InlineData("1g")]
	[InlineData("1gb")]
	[InlineData("1tb")]
	[InlineData("1tib")]
	[InlineData("1P")]
	[InlineData("1PB")]
	[InlineData("1E")]
	[InlineData("1Bi")]
	[InlineData("1BiB")]
	[InlineData("1iB")]
	[InlineData("1KiBB")]
	[InlineData("1 B B")]
	[InlineData("1 KB ")]
	[InlineData("1KB ")]
	[InlineData("1  KB")]
	[InlineData("1\tKB")]
	[InlineData("1\u00A0KB")]
	[InlineData("1\0KB")]
	[InlineData("1KB\0")]
	[InlineData("1.0")]
	[InlineData("1.KB")]
	[InlineData(".5KB")]
	[InlineData("1,5KB")]
	[InlineData("1e3")]
	[InlineData("0x10")]
	[InlineData("\uFF11KB")]
	[InlineData("1\uFF11")]
	[InlineData("1\u212A")]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("KB")]
	[InlineData(" KB")]
	[InlineData("-0")]
	[InlineData("-0KB")]
	[InlineData("+0")]
	public void TryParse_UnitOfAnotherShape_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = ByteCountText.TryParse(text, 2, out ulong value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, value);
	}

	/// <summary>The greatest count of every unit that fits 64 bits is accepted and the next one is refused.</summary>
	[Fact]
	public void TryParse_AroundThe64BitBoundary_AcceptsTheGreatestAndRefusesTheNext()
	{
		for (int power = 0; power < UNITS.Length; power++)
		{
			ulong greatest = ulong.MaxValue >> (10 * power);
			string unit = UNITS[power][^1];

			// Act
			bool fits = ByteCountText.TryParse(greatest.ToString(CultureInfo.InvariantCulture) + unit, 2, out ulong value);
			bool beyond = power == 0
				? ByteCountText.TryParse("18446744073709551616" + unit, 2, out _)
				: ByteCountText.TryParse((greatest + 1).ToString(CultureInfo.InvariantCulture) + unit, 2, out _);

			// Assert
			Assert.True(fits, unit);
			Assert.Equal(greatest << (10 * power), value);
			Assert.False(beyond, unit);
		}
	}

	/// <summary>The fractions of version 3 with the number of bytes: the fraction of the unit is rounded down.</summary>
	public static TheoryData<string, ulong> Fractions => new()
	{
		{ "1.5G", 1_610_612_736UL },
		{ "1.5 GB", 1_610_612_736UL },
		{ "5.3KiB", 5427UL },
		{ "36.7MiB", 38_482_739UL },
		{ "192.0MiB", 201_326_592UL },
		{ "0.001K", 1UL },
		{ "0.999K", 1022UL },
		{ "1.5T", 1_649_267_441_664UL },
		{ "16777215.999T", 18_446_744_072_610_039_988UL },
		{ "1.5K", 1536UL },
		{ "1.50K", 1536UL },
		{ "1.500K", 1536UL },
		{ "0.0K", 0UL },
		{ "2.25M", 2_359_296UL },
	};

	/// <summary>Texts with a fraction that no version reads, beside those of the specification.</summary>
	[Theory]
	[InlineData("16777216.0T")]
	[InlineData("1.5")]
	[InlineData("1.5B")]
	[InlineData("1.5 B")]
	[InlineData("1.0")]
	[InlineData(".5K")]
	[InlineData("1.K")]
	[InlineData("1.5000K")]
	[InlineData("1,5K")]
	[InlineData("1.5k")]
	[InlineData("1.5  K")]
	[InlineData("-1.5K")]
	[InlineData("1..5K")]
	[InlineData("1.5.5K")]
	[InlineData("1. K")]
	[InlineData("1.5 ")]
	[InlineData("1 .5K")]
	[InlineData("1.\u0665K")]
	public void TryParse_InvalidFraction_IsRefusedByBothVersions(string text)
	{
		// Arrange & Act
		bool older = ByteCountText.TryParse(text, 2, out ulong olderValue);
		bool newer = ByteCountText.TryParse(text, 3, out ulong value);

		// Assert
		Assert.False(older);
		Assert.False(newer);
		Assert.Equal(0UL, olderValue);
		Assert.Equal(0UL, value);
	}

	/// <summary>A fraction before a multiplying unit is read by version 3 only, rounded down to whole bytes.</summary>
	/// <param name="text">The text.</param>
	/// <param name="bytes">The number of bytes.</param>
	[Theory]
	[MemberData(nameof(Fractions))]
	public void TryParse_Fraction_IsReadByVersion3Only(string text, ulong bytes)
	{
		// Arrange & Act
		bool older = ByteCountText.TryParse(text, 2, out ulong olderValue);
		bool newer = ByteCountText.TryParse(text, 3, out ulong value);

		// Assert
		Assert.False(older);
		Assert.Equal(0UL, olderValue);
		Assert.True(newer);
		Assert.Equal(bytes, value);
	}

	/// <summary>A count without a fraction reads the same in version 3, around the 64-bit boundary of every unit too.</summary>
	[Fact]
	public void TryParse_WholeCountsUnderVersion3_ReadAsInVersion2()
	{
		for (int power = 0; power < UNITS.Length; power++)
		{
			ulong greatest = ulong.MaxValue >> (10 * power);
			foreach (string unit in UNITS[power])
			{
				string text = greatest.ToString(CultureInfo.InvariantCulture) + unit;

				// Act
				bool older = ByteCountText.TryParse(text, 2, out ulong olderValue);
				bool newer = ByteCountText.TryParse(text, 3, out ulong value);

				// Assert
				Assert.True(older, text);
				Assert.True(newer, text);
				Assert.Equal(olderValue, value);
			}
		}
	}

	/// <summary>Leading zeros are digits: they do not change the value and they do not count against the 64-bit range.</summary>
	[Fact]
	public void TryParse_LeadingZeros_AreIgnored()
	{
		// Arrange & Act
		bool parsed = ByteCountText.TryParse("0000000000000000000000000010 KiB", 2, out ulong value);

		// Assert
		Assert.True(parsed);
		Assert.Equal(10240UL, value);
	}
}
