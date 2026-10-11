// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Vectors;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the dispatcher that turns the captured text of a cell into its typed form (section 5 of the TextExtract specification): the text is converted as a whole, the
/// empty text and the type <see cref="FieldType.Text"/> have no typed form, and the canonical string is the captured string when the two
/// are equal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TypeConversionTests
{
	/// <summary>The eleven types that have a typed form.</summary>
	public static TheoryData<FieldType> TypedTypes => new()
	{
		FieldType.Int,
		FieldType.UInt,
		FieldType.Bool,
		FieldType.IPv4,
		FieldType.IPv6,
		FieldType.Mac,
		FieldType.Duration,
		FieldType.Bytes,
		FieldType.Decimal,
		FieldType.Cidr4,
		FieldType.Cidr6,
	};

	/// <summary>One valid text per type, with the canonical text and the raw bits and the high half the cell must carry.</summary>
	public static TheoryData<FieldType, string, string, ulong, ulong> Cells => new()
	{
		{ FieldType.Int, "-007", "-7", unchecked((ulong)-7L), 0UL },
		{ FieldType.UInt, "007", "7", 7UL, 0UL },
		{ FieldType.Bytes, "2 KiB", "2048", 2048UL, 0UL },
		{ FieldType.Bool, "Enabled", "true", 1UL, 0UL },
		{ FieldType.Bool, "OFF", "false", 0UL, 0UL },
		{ FieldType.IPv4, "192.0.2.1", "192.0.2.1", 0xC0000201UL, 0UL },
		{ FieldType.IPv6, "2001:DB8::1", "2001:db8::1", 1UL, 0x2001_0DB8_0000_0000UL },
		{ FieldType.Mac, "AABB.CCDD.EEFF", "aa:bb:cc:dd:ee:ff", 0xAABB_CCDD_EEFFUL, 0UL },
		{ FieldType.Duration, "1w2d", "9.00:00:00", 9 * TimeSpan.TicksPerDay, 0UL },
		{ FieldType.Decimal, "007.500", "7.5", 75UL, 0x0001_0000_0000_0000UL },
		{ FieldType.Cidr4, "192.0.2.1/24", "192.0.2.1/24", 0xC0000201UL, 0UL },
		{ FieldType.Cidr6, "2001:DB8::1/64", "2001:db8::1/64", 1UL, 0x2001_0DB8_0000_0000UL },
	};

	/// <summary>A valid text gives a cell with the type, the captured text, the canonical text and the bits.</summary>
	/// <param name="type">The type.</param>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text.</param>
	/// <param name="low">The raw value, or the last 64 bits of an address.</param>
	/// <param name="high">The first 64 bits of an IPv6 address, and zero otherwise.</param>
	[Theory]
	[MemberData(nameof(Cells))]
	public void Convert_ValidText_GivesTheCell(FieldType type, string text, string canonical, ulong low, ulong high)
	{
		// Arrange & Act
		TypedCell? cell = TypeConversion.Convert(type, text, 3);

		// Assert
		Assert.NotNull(cell);
		Assert.Equal(type, cell.Type);
		Assert.Same(text, cell.Text);
		Assert.Equal(canonical, cell.Canonical);
		Assert.Equal(low, cell.Low);
		Assert.Equal(high, cell.High);
	}

	/// <summary>The empty text is never converted, whatever the type.</summary>
	/// <param name="type">The type.</param>
	[Theory]
	[MemberData(nameof(TypedTypes))]
	public void Convert_EmptyText_GivesNoCell(FieldType type)
	{
		// Arrange & Act
		TypedCell? cell = TypeConversion.Convert(type, string.Empty, 3);

		// Assert
		Assert.Null(cell);
	}

	/// <summary>The type <see cref="FieldType.Text"/> and a value outside the enumeration have no typed form, even for a text that looks typed.</summary>
	/// <param name="type">The type.</param>
	[Theory]
	[InlineData(FieldType.Text)]
	[InlineData((FieldType)99)]
	[InlineData((FieldType)(-1))]
	public void Convert_TypeWithoutTypedForm_GivesNoCell(FieldType type)
	{
		// Arrange & Act
		TypedCell? cell = TypeConversion.Convert(type, "7", 3);

		// Assert
		Assert.Null(cell);
	}

	/// <summary>A text that is not valid for the type gives no cell, whatever the neighbours of the text.</summary>
	/// <param name="type">The type.</param>
	[Theory]
	[MemberData(nameof(TypedTypes))]
	public void Convert_TextThatIsNotValid_GivesNoCell(FieldType type)
	{
		// Arrange & Act
		TypedCell? cell = TypeConversion.Convert(type, "not valid at all", 3);

		// Assert
		Assert.Null(cell);
	}

	/// <summary>When the canonical text equals the captured text the cell keeps the captured string, so the cell allocates no second string.</summary>
	/// <param name="type">The type.</param>
	/// <param name="text">A text that is its own canonical text.</param>
	[Theory]
	[InlineData(FieldType.Int, "-12")]
	[InlineData(FieldType.UInt, "12")]
	[InlineData(FieldType.Bytes, "4096")]
	[InlineData(FieldType.IPv4, "10.1.2.3")]
	[InlineData(FieldType.IPv6, "fe80::1")]
	[InlineData(FieldType.IPv6, "::ffff:10.1.2.3")]
	[InlineData(FieldType.Mac, "00:11:22:33:44:55")]
	[InlineData(FieldType.Duration, "01:30:00")]
	[InlineData(FieldType.Decimal, "-7.5")]
	[InlineData(FieldType.Cidr4, "10.1.2.3/8")]
	[InlineData(FieldType.Cidr6, "fe80::1/64")]
	public void Convert_TextThatIsItsOwnCanonicalText_ReusesTheString(FieldType type, string text)
	{
		// Arrange
		string captured = new(text.AsSpan());

		// Act
		TypedCell? cell = TypeConversion.Convert(type, captured, 3);

		// Assert
		Assert.NotNull(cell);
		Assert.Same(captured, cell.Canonical);
	}

	/// <summary>The canonical text of a Boolean is one of two constants, so a Boolean cell allocates no canonical string at all.</summary>
	[Fact]
	public void Convert_Boolean_UsesTheConstantCanonicalText()
	{
		// Arrange & Act
		TypedCell? yes = TypeConversion.Convert(FieldType.Bool, "YES", 3);
		TypedCell? off = TypeConversion.Convert(FieldType.Bool, "off", 3);

		// Assert
		Assert.NotNull(yes);
		Assert.NotNull(off);
		Assert.Same(BooleanText.TRUE_TEXT, yes.Canonical);
		Assert.Same(BooleanText.FALSE_TEXT, off.Canonical);
	}

	/// <summary>A prefix cell keeps its length beside the address; every other cell has none.</summary>
	/// <param name="type">The type.</param>
	/// <param name="text">The captured text.</param>
	/// <param name="length">The prefix length of the cell.</param>
	[Theory]
	[InlineData(FieldType.Cidr4, "10.0.0.0/8", 8)]
	[InlineData(FieldType.Cidr4, "10.0.0.0/0", 0)]
	[InlineData(FieldType.Cidr6, "::/128", 128)]
	[InlineData(FieldType.IPv4, "10.0.0.0", 0)]
	[InlineData(FieldType.Int, "5", 0)]
	public void Convert_AnyCell_KeepsThePrefixLength(FieldType type, string text, int length)
	{
		// Arrange & Act
		TypedCell? cell = TypeConversion.Convert(type, text, 3);

		// Assert
		Assert.NotNull(cell);
		Assert.Equal(length, cell.PrefixLength);
	}

	/// <summary>Every sample of version 2 reads the same in version 3, but for the one spelling of a byte count that version 3 adds.</summary>
	[Fact]
	public void Convert_EverySampleOfVersion2_IsReadTheSameByVersion3()
	{
		// Arrange
		Dictionary<string, FieldType> types = new(StringComparer.Ordinal)
		{
			["int"] = FieldType.Int,
			["uint"] = FieldType.UInt,
			["bool"] = FieldType.Bool,
			["ipv4"] = FieldType.IPv4,
			["ipv6"] = FieldType.IPv6,
			["mac"] = FieldType.Mac,
			["duration"] = FieldType.Duration,
			["bytes"] = FieldType.Bytes,
		};
		List<string> nowValid = [];

		// Act
		foreach (TheoryDataRow<string, string, string> sample in FormatVersion2TypedSampleTests.ValidSamples)
		{
			(string word, string text, string canonical) = sample.Data;
			Assert.Equal(canonical, TypeConversion.Convert(types[word], text, 3)?.Canonical);
		}

		foreach (TheoryDataRow<string, string> sample in FormatVersion2TypedSampleTests.InvalidSamples)
		{
			(string word, string text) = sample.Data;
			if (TypeConversion.Convert(types[word], text, 3) is not null)
			{
				nowValid.Add(word + " " + text);
			}
		}

		// Assert
		Assert.Equal(["bytes 1.5G"], nowValid);
	}

	/// <summary>The cell builds an address of the family of its type, a new object on each call, without the scope of an interface.</summary>
	[Fact]
	public void ToAddress_AddressCells_GiveANewAddressOfTheMatchingFamily()
	{
		// Arrange
		TypedCell v4 = TypeConversion.Convert(FieldType.IPv4, "192.0.2.1", 2)!;
		TypedCell mapped = TypeConversion.Convert(FieldType.IPv6, "::ffff:192.0.2.1", 2)!;

		// Act
		System.Net.IPAddress first = v4.ToAddress();
		System.Net.IPAddress second = v4.ToAddress();
		System.Net.IPAddress six = mapped.ToAddress();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first, second);
		Assert.Equal(System.Net.Sockets.AddressFamily.InterNetwork, first.AddressFamily);
		Assert.Equal([192, 0, 2, 1], first.GetAddressBytes());
		Assert.Equal(System.Net.Sockets.AddressFamily.InterNetworkV6, six.AddressFamily);
		Assert.True(six.IsIPv4MappedToIPv6);
		Assert.Equal(0, six.ScopeId);
	}
}
