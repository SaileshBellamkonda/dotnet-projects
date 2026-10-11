// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the readers and the writer of the <c>cidr4</c> and <c>cidr6</c> types of format version 3: an address, a <c>/</c> and a
/// prefix length without a leading zero, host bits kept, the canonical text and the value as a cell gives it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines.")]
public sealed class PrefixTextTests
{
	/// <summary>The valid <c>cidr4</c> texts of the specification with the address and the length.</summary>
	public static TheoryData<string, string, int> ValidIPv4 => new()
	{
		{ "10.0.0.0/8", "10.0.0.0", 8 },
		{ "192.0.2.0/24", "192.0.2.0", 24 },
		{ "192.0.2.17/24", "192.0.2.17", 24 },
		{ "0.0.0.0/0", "0.0.0.0", 0 },
		{ "255.255.255.255/32", "255.255.255.255", 32 },
	};

	/// <summary>The invalid <c>cidr4</c> texts of the specification, and a few beside them.</summary>
	public static TheoryData<string> InvalidIPv4 => new()
	{
		"10.0.0.0",
		"10.0.0.0/",
		"/8",
		"10/8",
		"10.0.0/8",
		"10.0.0.0/33",
		"10.0.0.0/08",
		"10.0.0.0/00",
		"10.0.0.0/+8",
		"10.0.0.0/-1",
		"10.0.0.0 /8",
		"10.0.0.0/ 8",
		"10.0.0.0/8 ",
		"10.0.0.0/8/8",
		"010.0.0.0/8",
		"10.0.0.256/24",
		"10.0.0.0/255.0.0.0",
		"10.0.0.0 255.0.0.0",
		"::/0",
		string.Empty,
		"/",
		"10.0.0.0/1000000000000000000",
		"10.0.0.0/\u0668",
	};

	/// <summary>The valid <c>cidr6</c> texts of the specification with their canonical text, address and length.</summary>
	public static TheoryData<string, string, string, int> ValidIPv6 => new()
	{
		{ "::/0", "::/0", "::", 0 },
		{ "::1/128", "::1/128", "::1", 128 },
		{ "2001:DB8::/32", "2001:db8::/32", "2001:db8::", 32 },
		{ "2001:0db8:0000:0000:0000:0000:0000:0001/64", "2001:db8::1/64", "2001:db8::1", 64 },
		{ "::ffff:192.0.2.1/128", "::ffff:192.0.2.1/128", "::ffff:192.0.2.1", 128 },
		{ "64:ff9b::192.0.2.33/96", "64:ff9b::c000:221/96", "64:ff9b::c000:221", 96 },
		{ "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff/128", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff/128", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", 128 },
	};

	/// <summary>The invalid <c>cidr6</c> texts of the specification, and a few beside them.</summary>
	public static TheoryData<string> InvalidIPv6 => new()
	{
		"2001:db8::",
		"2001:db8::/",
		"2001:db8::/129",
		"2001:db8::/064",
		"fe80::1%eth0/64",
		"[2001:db8::]/32",
		"2001:db8:::/32",
		"12001:db8::/32",
		"10.0.0.0/8",
		"2001:db8::/64 ",
		string.Empty,
		"/64",
		"::/",
		"::/-0",
	};

	/// <summary>An IPv4 prefix reads to its address and length, host bits kept.</summary>
	/// <param name="text">The text.</param>
	/// <param name="address">The address.</param>
	/// <param name="length">The length.</param>
	[Theory]
	[MemberData(nameof(ValidIPv4))]
	public void TryParseIPv4_ValidText_GivesTheAddressAndTheLength(string text, string address, int length)
	{
		// Arrange
		IPAddress expected = IPAddress.Parse(address);

		// Act
		bool parsed = PrefixText.TryParseIPv4(text, out uint bits, out int prefixLength);

		// Assert
		Assert.True(parsed);
		Assert.Equal(expected, new IPAddress([(byte)(bits >> 24), (byte)(bits >> 16), (byte)(bits >> 8), (byte)bits]));
		Assert.Equal(length, prefixLength);
	}

	/// <summary>A text that is not an IPv4 prefix is refused and leaves zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(InvalidIPv4))]
	public void TryParseIPv4_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = PrefixText.TryParseIPv4(text, out uint bits, out int prefixLength);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0u, bits);
		Assert.Equal(0, prefixLength);
	}

	/// <summary>An IPv6 prefix reads to its address and length, and writes the canonical text.</summary>
	/// <param name="text">The text.</param>
	/// <param name="canonical">The canonical text.</param>
	/// <param name="address">The address.</param>
	/// <param name="length">The length.</param>
	[Theory]
	[MemberData(nameof(ValidIPv6))]
	public void TryParseIPv6_ValidText_GivesTheCanonicalPrefix(string text, string canonical, string address, int length)
	{
		// Arrange
		Span<char> buffer = stackalloc char[PrefixText.MAX_LENGTH];
		Span<byte> bytes = stackalloc byte[16];

		// Act
		bool parsed = PrefixText.TryParseIPv6(text, out ulong high, out ulong low, out int prefixLength);
		int written = PrefixText.Format(high, low, prefixLength, buffer);
		for (int i = 0; i < 8; i++)
		{
			bytes[i] = (byte)(high >> (56 - (8 * i)));
			bytes[8 + i] = (byte)(low >> (56 - (8 * i)));
		}

		// Assert
		Assert.True(parsed);
		Assert.Equal(canonical, new string(buffer[..written]));
		Assert.Equal(IPAddress.Parse(address), new IPAddress(bytes));
		Assert.Equal(length, prefixLength);
	}

	/// <summary>A text that is not an IPv6 prefix is refused and leaves zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(InvalidIPv6))]
	public void TryParseIPv6_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = PrefixText.TryParseIPv6(text, out ulong high, out ulong low, out int prefixLength);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, high);
		Assert.Equal(0UL, low);
		Assert.Equal(0, prefixLength);
	}

	/// <summary>The longest canonical text, 43 characters, is written in full.</summary>
	[Fact]
	public void Extract_LongestIPv6Prefix_WritesFortyThreeCharacters()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 3\nfield P `\\S+` as cidr6\nstate S\n  match `{{P}}$` then emit\n");

		// Act
		FieldValue cell = Assert.Single(template.Extract("FFFF:FFFF:FFFF:FFFF:FFFF:FFFF:FFFF:FFFF/128\n").Records)["P"];

		// Assert
		Assert.Equal(FieldType.Cidr6, cell.Type);
		Assert.Equal("ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff/128", cell.Canonical);
		Assert.Equal(43, cell.Canonical.Length);
	}

	/// <summary>A prefix cell gives its address and its length; the address accessor stays false so that a length is not dropped.</summary>
	[Fact]
	public void Accessors_OfPrefixCells_GiveTheAddressAndTheLength()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 3\nfield A `\\S+` as cidr4\nfield B `\\S+` as cidr6\nfield C `\\S+` as ipv4\nstate S\n  match `{{A}} {{B}} {{C}}$` then emit\n");
		ExtractRecord record = Assert.Single(template.Extract("192.0.2.17/24 ::ffff:192.0.2.1/96 192.0.2.1\n", ExtractOptions.Default with { StrictTypes = true }).Records);

		// Act
		bool four = record["A"].TryGetPrefix(out IPAddress? first, out int firstLength);
		bool six = record["B"].TryGetPrefix(out IPAddress? second, out int secondLength);

		// Assert
		Assert.True(four);
		Assert.True(six);
		Assert.Equal(AddressFamily.InterNetwork, first!.AddressFamily);
		Assert.Equal(IPAddress.Parse("192.0.2.17"), first);
		Assert.Equal(24, firstLength);
		Assert.Equal(AddressFamily.InterNetworkV6, second!.AddressFamily);
		Assert.True(second.IsIPv4MappedToIPv6);
		Assert.Equal(96, secondLength);
		Assert.False(record["A"].TryGetAddress(out IPAddress? none));
		Assert.Null(none);
		Assert.False(record["B"].TryGetAddress(out _));
		Assert.False(record["C"].TryGetPrefix(out IPAddress? address, out int length));
		Assert.Null(address);
		Assert.Equal(0, length);
		Assert.False(FieldValue.FromText("10.0.0.0/8").TryGetPrefix(out _, out _));
		Assert.False(record["A"].TryGetInt64(out _));
		Assert.False(record["A"].TryGetUInt64(out _));
		Assert.False(record["A"].TryGetDecimal(out _));
	}

	/// <summary>The prefix of an IPv4 address is its own canonical text, so the cell keeps the captured string.</summary>
	[Fact]
	public void Convert_IPv4Prefix_ReusesTheString()
	{
		// Arrange
		string captured = new("10.1.2.3/24".AsSpan());

		// Act
		TypedCell? cell = TypeConversion.Convert(FieldType.Cidr4, captured, 3);

		// Assert
		Assert.NotNull(cell);
		Assert.Same(captured, cell.Canonical);
		Assert.Equal(24, cell.PrefixLength);
	}

	/// <summary>Every IPv4 row of the table reaches a cell whose canonical text is the captured text, with the address and the length.</summary>
	/// <param name="text">The captured text.</param>
	/// <param name="address">The address.</param>
	/// <param name="length">The length.</param>
	[Theory]
	[MemberData(nameof(ValidIPv4))]
	public void Extract_IPv4PrefixField_GivesTheCanonicalTextAndThePrefix(string text, string address, int length)
	{
		AssertPrefixCell("cidr4", text, text, address, length);
	}

	/// <summary>Every IPv6 row of the table reaches a cell with the canonical text, the address and the length.</summary>
	/// <param name="text">The captured text.</param>
	/// <param name="canonical">The canonical text.</param>
	/// <param name="address">The address.</param>
	/// <param name="length">The length.</param>
	[Theory]
	[MemberData(nameof(ValidIPv6))]
	public void Extract_IPv6PrefixField_GivesTheCanonicalTextAndThePrefix(string text, string canonical, string address, int length)
	{
		AssertPrefixCell("cidr6", text, canonical, address, length);
	}

	private static void AssertPrefixCell(string type, string text, string canonical, string address, int length)
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 3\nfield P `\\S+` as " + type + "\nstate S\n  match `{{P}}$` then emit\n");

		// Act
		FieldValue cell = Assert.Single(template.Extract(text + "\n", ExtractOptions.Default with { StrictTypes = true }).Records)["P"];

		// Assert
		Assert.Equal(canonical, cell.Canonical);
		Assert.True(cell.TryGetPrefix(out IPAddress? value, out int prefixLength));
		Assert.Equal(IPAddress.Parse(address), value);
		Assert.Equal(length, prefixLength);
	}
}
