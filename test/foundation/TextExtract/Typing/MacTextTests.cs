// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the reader and writer of the <c>mac</c> type (section 5.1 of the TextExtract specification): six pairs separated by one kind of <c>:</c> or <c>-</c>, or three
/// groups of four separated by <c>.</c>, and in format version 3 also by <c>-</c>; hexadecimal digits of either case, canonical text in
/// lower case with colons.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MacTextTests
{
	/// <summary>Addresses with their 48-bit value and their canonical text.</summary>
	public static TheoryData<string, ulong, string> Addresses => new()
	{
		{ "00:00:00:00:00:00", 0UL, "00:00:00:00:00:00" },
		{ "FF-FF-FF-FF-FF-FF", 0xFFFF_FFFF_FFFFUL, "ff:ff:ff:ff:ff:ff" },
		{ "ffff.ffff.ffff", 0xFFFF_FFFF_FFFFUL, "ff:ff:ff:ff:ff:ff" },
		{ "0102.0304.0506", 0x0102_0304_0506UL, "01:02:03:04:05:06" },
		{ "01-23-45-67-89-aB", 0x0123_4567_89ABUL, "01:23:45:67:89:ab" },
		{ "Ab:Cd:Ef:01:23:45", 0xABCD_EF01_2345UL, "ab:cd:ef:01:23:45" },
	};

	/// <summary>Texts that are not addresses of the type: a wrong length, a mixed or a wrong separator, a character that is not a hexadecimal digit, a foreign digit, white space.</summary>
	public static TheoryData<string> Invalid => new()
	{
		"",
		"aa:bb:cc:dd:ee:f",
		"aa:bb:cc:dd:ee:ff:",
		"aa:bb:cc:dd:ee:ffa",
		"aa.bb.cc.dd.ee.ff",
		"aa bb cc dd ee ff",
		"aa_bb_cc_dd_ee_ff",
		"aa:bb:cc-dd:ee:ff",
		"aa-bb-cc:dd-ee-ff",
		"aa:bb:cc:dd:ee-ff",
		"aabb-ccdd-eeff",
		"aabb:ccdd:eeff",
		"aabb.ccdd.eef",
		"aabb.ccdd.eeff0",
		"aabb.ccdd:eeff",
		"aabb..ccdd.eef",
		".abb.ccdd.eeff",
		"aabbc.cdd.eeff",
		"aa:bb:cc:dd:ee:g0",
		"gg:bb:cc:dd:ee:ff",
		"aabb.ccdd.eegf",
		"aa:bb:cc:dd:ee:f\0",
		"aa:bb:cc:dd:ee:\uFF11\uFF11",
		"aabb.ccdd.\u0661\u0662\u0663\u0664",
		" aa:bb:cc:dd:ee:ff",
		"aa:bb:cc:dd:ee:ff ",
		"0x:aa:bb:cc:dd:ee",
		"+a:bb:cc:dd:ee:ff",
	};

	/// <summary>The groups of four with <c>-</c> and their neighbours: the text, whether version 2 and version 3 accept it, and the canonical text.</summary>
	public static TheoryData<string, bool, bool, string> GroupedSpellings => new()
	{
		{ "aabb-ccdd-eeff", false, true, "aa:bb:cc:dd:ee:ff" },
		{ "00A0-C9FF-01Bc", false, true, "00:a0:c9:ff:01:bc" },
		{ "aabb.ccdd.eeff", true, true, "aa:bb:cc:dd:ee:ff" },
		{ "aabb-ccdd.eeff", false, false, "" },
		{ "aabb.ccdd-eeff", false, false, "" },
		{ "aabb-ccdd:eeff", false, false, "" },
		{ "aa-bb-ccdd-eeff", false, false, "" },
		{ "aabb-ccdd-eef", false, false, "" },
		{ "aabbccdd-eeff", false, false, "" },
		{ "aabb-ccdd-eeff-0011", false, false, "" },
		{ "aabb_ccdd_eeff", false, false, "" },
		{ "aabb ccdd eeff", false, false, "" },
		{ "aabb-ccdd-eefg", false, false, "" },
	};

	/// <summary>Version 3 accepts three groups of four with <c>-</c> as well; version 2 reads exactly what it did.</summary>
	/// <param name="text">The text.</param>
	/// <param name="inVersion2">Whether version 2 accepts it.</param>
	/// <param name="inVersion3">Whether version 3 accepts it.</param>
	/// <param name="canonical">The canonical text where it is accepted.</param>
	[Theory]
	[MemberData(nameof(GroupedSpellings))]
	public void TryParse_GroupedSpelling_FollowsTheVersion(string text, bool inVersion2, bool inVersion3, string canonical)
	{
		// Arrange
		Span<char> buffer = stackalloc char[MacText.CANONICAL_LENGTH];

		// Act
		bool older = MacText.TryParse(text, 2, out ulong olderBits);
		bool newer = MacText.TryParse(text, 3, out ulong bits);

		// Assert
		Assert.Equal(inVersion2, older);
		Assert.Equal(inVersion3, newer);
		if (newer)
		{
			Assert.Equal(canonical, new string(buffer[..MacText.Format(bits, buffer)]));
		}

		if (older)
		{
			Assert.Equal(bits, olderBits);
		}
	}

	/// <summary>Every address of version 2 reads to the same bits in version 3.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The value.</param>
	/// <param name="canonical">The canonical text, not used here.</param>
	[Theory]
	[MemberData(nameof(Addresses))]
	public void TryParse_ValidAddressUnderVersion3_ReturnsTheSameBits(string text, ulong expected, string canonical)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(canonical);

		// Act & Assert
		Assert.True(MacText.TryParse(text, 3, out ulong value));
		Assert.Equal(expected, value);
	}

	/// <summary>Of the invalid texts of version 2 only the groups of four with <c>-</c> become valid in version 3.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidTextUnderVersion3_IsRefusedUnlessItIsTheNewForm(string text)
	{
		// Arrange & Act
		bool parsed = MacText.TryParse(text, 3, out _);

		// Assert
		Assert.Equal(text == "aabb-ccdd-eeff", parsed);
	}

	/// <summary>An address reads to its 48 bits, with the first byte highest.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The value.</param>
	/// <param name="canonical">The canonical text, not used here.</param>
	[Theory]
	[MemberData(nameof(Addresses))]
	public void TryParse_ValidAddress_ReturnsTheBits(string text, ulong expected, string canonical)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(canonical);

		// Act
		bool parsed = MacText.TryParse(text, 2, out ulong value);

		// Assert
		Assert.True(parsed);
		Assert.Equal(expected, value);
	}

	/// <summary>The canonical text is lower case with colons whatever the form that was read.</summary>
	/// <param name="text">The text, not used here.</param>
	/// <param name="value">The value.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(Addresses))]
	public void Format_Value_WritesLowerCaseWithColons(string text, ulong value, string canonical)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		Span<char> buffer = stackalloc char[MacText.CANONICAL_LENGTH];

		// Act
		int length = MacText.Format(value, buffer);

		// Assert
		Assert.Equal(canonical, new string(buffer[..length]));
	}

	/// <summary>A text outside the two forms is refused and the value is zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = MacText.TryParse(text, 2, out ulong value);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, value);
	}
}
