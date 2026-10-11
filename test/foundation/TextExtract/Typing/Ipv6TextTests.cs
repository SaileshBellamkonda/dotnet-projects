// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the reader and the canonical writer of the <c>ipv6</c> type (section 5.1 of the TextExtract specification): the forms of RFC 4291 section 2.2, the text of
/// RFC 5952, and the one exception for the block <c>::ffff:0:0/96</c>.
/// </summary>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The texts are generated from a fixed seed so that a failure reproduces; nothing here is security related.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Ipv6TextTests
{
	/// <summary>Texts with their canonical text, beyond the table of the specification: IPv4 tails in every place, runs of equal length, runs at both ends, and the block of mapped addresses.</summary>
	public static TheoryData<string, string> Canonicals => new()
	{
		{ "::1.2.3.4", "::102:304" },
		{ "::0.0.0.0", "::" },
		{ "1::1.2.3.4", "1::102:304" },
		{ "1:2:3:4:5:6:1.2.3.4", "1:2:3:4:5:6:102:304" },
		{ "::ffff:1.2.3.4", "::ffff:1.2.3.4" },
		{ "::FFFF:1.2.3.4", "::ffff:1.2.3.4" },
		{ "0:0:0:0:0:ffff:1.2.3.4", "::ffff:1.2.3.4" },
		{ "0:0:0:0:0:ffff:0:0", "::ffff:0.0.0.0" },
		{ "::ffff:ffff:ffff", "::ffff:255.255.255.255" },
		{ "::fffe:1.2.3.4", "::fffe:102:304" },
		{ "0:0:0:1:ffff:0:0:0", "::1:ffff:0:0:0" },
		{ "1:0:0:2:0:0:3:4", "1::2:0:0:3:4" },
		{ "1:0:0:2:0:0:0:4", "1:0:0:2::4" },
		{ "0:0:1:0:0:0:2:3", "0:0:1::2:3" },
		{ "0:0:0:1:0:0:0:2", "::1:0:0:0:2" },
		{ "1:0:2:3:4:5:6:7", "1:0:2:3:4:5:6:7" },
		{ "1:2:3:4:5:6:7:0", "1:2:3:4:5:6:7:0" },
		{ "0:2:3:4:5:6:7:8", "0:2:3:4:5:6:7:8" },
		{ "0:0:3:4:5:6:7:8", "::3:4:5:6:7:8" },
		{ "1:2:3:4:5:6:0:0", "1:2:3:4:5:6::" },
		{ "ABCD:EF01:2345:6789:ABCD:EF01:2345:6789", "abcd:ef01:2345:6789:abcd:ef01:2345:6789" },
		{ "0001:0010:0100:1000:000a:00b0:0c00:d000", "1:10:100:1000:a:b0:c00:d000" },
		{ "2001:db8::", "2001:db8::" },
		{ "::2:3:4:5:6:7:8", "0:2:3:4:5:6:7:8" },
		{ "1:2:3:4:5:6:7::", "1:2:3:4:5:6:7:0" },
	};

	/// <summary>Texts that are not addresses of the type, beyond the table of the specification.</summary>
	public static TheoryData<string> Invalid => new()
	{
		"",
		":",
		":::",
		"::::",
		"1::2::3",
		"1:::2",
		"::1:",
		"1:2:3:4:5:6:7:8:",
		"1:2:3:4:5:6:7::8",
		"1:2:3:4:5:6::7:8",
		"::1:2:3:4:5:6:7:8",
		"1:2:3:4:5:6:7:8:1.2.3.4",
		"1:2:3:4:5:6:7:1.2.3.4",
		"1:2:3:4:5:1.2.3.4",
		"1.2.3.4",
		"::1.2.3.4:5",
		"::1.2.3.4.5",
		"::1.2.3.04",
		"::1.2.3.256",
		"::0x1.2.3.4",
		"::a.2.3.4",
		"::1.2.3.4 ",
		"::1.2.3.4/96",
		"1::1.2.3.4::",
		"1:2:3:4:5:6:7:8%1",
		"fe80::1%",
		"[::1]",
		"::1\0",
		"\0::1",
		"::\uFF11",
		"0x1::",
		"1:2:3:4:5:6:7:00000",
		"0000a::",
		"::g",
		"g::",
		"::-1",
		"::+1",
		"1 :: 2",
	};

	/// <summary>A text reads, and its canonical text is the one of the table.</summary>
	/// <param name="text">The text.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(Canonicals))]
	public void Format_ParsedText_WritesTheCanonicalText(string text, string canonical)
	{
		// Arrange
		Span<char> buffer = stackalloc char[Ipv6Text.MAX_LENGTH];

		// Act
		bool parsed = Ipv6Text.TryParse(text, out ulong high, out ulong low);
		string written = new(buffer[..Ipv6Text.Format(high, low, buffer)]);

		// Assert
		Assert.True(parsed);
		Assert.Equal(canonical, written);
	}

	/// <summary>The canonical text of an address reads back to the same 128 bits, so the canonical text is a form of the same address.</summary>
	/// <param name="text">The text.</param>
	/// <param name="canonical">The canonical text.</param>
	[Theory]
	[MemberData(nameof(Canonicals))]
	public void TryParse_CanonicalText_ReadsBackToTheSameAddress(string text, string canonical)
	{
		// Arrange & Act
		bool first = Ipv6Text.TryParse(text, out ulong high, out ulong low);
		bool second = Ipv6Text.TryParse(canonical, out ulong canonicalHigh, out ulong canonicalLow);

		// Assert
		Assert.True(first);
		Assert.True(second);
		Assert.Equal(high, canonicalHigh);
		Assert.Equal(low, canonicalLow);
	}

	/// <summary>A text outside the forms is refused and the two halves are zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = Ipv6Text.TryParse(text, out ulong high, out ulong low);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0UL, high);
		Assert.Equal(0UL, low);
	}

	/// <summary>The halves of an address hold the first and the last 64 bits in network order.</summary>
	[Fact]
	public void TryParse_Address_SplitsTheBitsInNetworkOrder()
	{
		// Arrange & Act
		bool parsed = Ipv6Text.TryParse("2001:db8:1:2:3:4:5:6", out ulong high, out ulong low);

		// Assert
		Assert.True(parsed);
		Assert.Equal(0x2001_0DB8_0001_0002UL, high);
		Assert.Equal(0x0003_0004_0005_0006UL, low);
	}

	/// <summary>
	/// A random address, written as the writer does, reads back to the same 128 bits; the writer agrees with the platform's own text for every
	/// address that is not in the first 64 bits' zero block (where the platform writes dotted tails by its own rules), and always follows
	/// the rules of RFC 5952 (lower case, no leading zero, no <c>::</c> for a single group, the first of the longest runs). The platform writes a
	/// dotted tail for the shape of an ISATAP address (the fifth group zero and the sixth <c>5efe</c>), which the type does not, so that shape is
	/// left out of the comparison with the platform.
	/// </summary>
	[Fact]
	public void Format_RandomAddresses_RoundTripAndFollowRfc5952()
	{
		// Arrange
		Random random = new(20_240_609);
		Span<char> buffer = stackalloc char[Ipv6Text.MAX_LENGTH];
		Span<byte> bytes = stackalloc byte[16];

		for (int round = 0; round < 20_000; round++)
		{
			ushort[] groups = new ushort[8];
			for (int i = 0; i < groups.Length; i++)
			{
				groups[i] = random.Next(3) == 0 ? (ushort)random.Next(0x10000) : (ushort)0;
			}

			ulong high = Pack(groups[0], groups[1], groups[2], groups[3]);
			ulong low = Pack(groups[4], groups[5], groups[6], groups[7]);

			// Act
			string text = new(buffer[..Ipv6Text.Format(high, low, buffer)]);
			bool parsed = Ipv6Text.TryParse(text, out ulong backHigh, out ulong backLow);

			// Assert
			Assert.True(parsed, text);
			Assert.Equal(high, backHigh);
			Assert.Equal(low, backLow);
			Assert.DoesNotContain(text, static c => char.IsAsciiLetterUpper(c));
			AssertRfc5952(groups, text);
			if (high != 0 && groups[5] != 0x5EFE)
			{
				System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(bytes, high);
				System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], low);
				Assert.Equal(new IPAddress(bytes).ToString(), text);
			}
		}
	}

	private static ulong Pack(ushort a, ushort b, ushort c, ushort d) => ((ulong)a << 48) | ((ulong)b << 32) | ((ulong)c << 16) | d;

	private static void AssertRfc5952(ushort[] groups, string text)
	{
		int bestStart = -1;
		int bestLength = 0;
		for (int i = 0; i < groups.Length; i++)
		{
			int j = i;
			while (j < groups.Length && groups[j] == 0)
			{
				j++;
			}

			if (j - i > bestLength)
			{
				bestStart = i;
				bestLength = j - i;
			}

			i = Math.Max(i, j);
		}

		if (groups[..4].All(static g => g == 0) && groups[4] == 0 && groups[5] == 0xFFFF)
		{
			Assert.StartsWith("::ffff:", text, StringComparison.Ordinal);
			return;
		}

		string[] expected = groups.Select(static g => g.ToString("x", CultureInfo.InvariantCulture)).ToArray();
		string rebuilt = bestLength >= 2
			? string.Join(':', expected[..bestStart]) + "::" + string.Join(':', expected[(bestStart + bestLength)..])
			: string.Join(':', expected);
		Assert.Equal(rebuilt, text);
	}
}
