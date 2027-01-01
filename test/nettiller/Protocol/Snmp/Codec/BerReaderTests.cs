// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the reader against the vectors.</summary>
[Trait("Category", "Pending")]
public sealed class BerReaderTests
{
	private static readonly SnmpLimits _limits = new();

	// V11.
	[Fact]
	public void Read_TheExampleOfRfc3417_GivesItsFields()
	{
		BerReader pdu = new BerReader(Vectors.Hex(Vectors.RFC3417_GET_BULK), _limits).ReadConstructed(0xA5);

		Assert.Equal(1_414_684_022, pdu.ReadInteger32());
		Assert.Equal(1, pdu.ReadInteger32());
		Assert.Equal(2, pdu.ReadInteger32());
	}

	// V20.
	[Theory]
	[InlineData("020100", 0)]
	[InlineData("02017f", 127)]
	[InlineData("02020080", 128)]
	[InlineData("0201ff", -1)]
	[InlineData("020180", -128)]
	[InlineData("0202ff7f", -129)]
	[InlineData("02047fffffff", int.MaxValue)]
	[InlineData("020480000000", int.MinValue)]
	public void ReadInteger32_ReadsTheEdges(string octets, int expected) => Assert.Equal(expected, new BerReader(Vectors.Hex(octets), _limits).ReadInteger32());

	// V20, refused: empty, redundant leading octets, out of range (X.690 8.3.2).
	[Theory]
	[InlineData("0200")]
	[InlineData("0202007f")]
	[InlineData("0202ff80")]
	[InlineData("02050080000000")]
	public void ReadInteger32_RefusesWhatIsNotBerOrTooLarge(string octets) =>
		Assert.Throws<SnmpDecodeException>(() => { BerReader reader = new(Vectors.Hex(octets), _limits); _ = reader.ReadInteger32(); });

	// V21.
	[Theory]
	[InlineData("410100", 0U)]
	[InlineData("410500ffffffff", uint.MaxValue)]
	public void ReadUnsigned32_ReadsTheEdges(string octets, uint expected) => Assert.Equal(expected, new BerReader(Vectors.Hex(octets), _limits).ReadUnsigned32(0x41));

	// V21, refused: a set top bit, and 2^32.
	[Theory]
	[InlineData("4104ffffffff")]
	[InlineData("41050100000000")]
	public void ReadUnsigned32_RefusesASignOrAnOverflow(string octets) =>
		Assert.Throws<SnmpDecodeException>(() => { BerReader reader = new(Vectors.Hex(octets), _limits); _ = reader.ReadUnsigned32(0x41); });

	// V21.
	[Theory]
	[InlineData("4609008000000000000000", 9_223_372_036_854_775_808UL)]
	[InlineData("460900ffffffffffffffff", ulong.MaxValue)]
	public void ReadUnsigned64_ReadsTheEdges(string octets, ulong expected) => Assert.Equal(expected, new BerReader(Vectors.Hex(octets), _limits).ReadUnsigned64());

	// V21, refused: 2^64.
	[Fact]
	public void ReadUnsigned64_RefusesAnOverflow() =>
		Assert.Throws<SnmpDecodeException>(static () => { BerReader reader = new(Vectors.Hex("4609010000000000000000"), _limits); _ = reader.ReadUnsigned64(); });

	// V22.
	[Theory]
	[InlineData("06012b", "1.3")]
	[InlineData("06072b060104018237", "1.3.6.1.4.1.311")]
	[InlineData("06062b8fffffff7f", "1.3.4294967295")]
	[InlineData("060100", "0.0")]
	[InlineData("06028837", "2.999")]
	public void ReadObjectIdentifier_ReadsTheVectors(string octets, string expected) => Assert.Equal(expected, new BerReader(Vectors.Hex(octets), _limits).ReadObjectIdentifier().Value);

	// V22, refused: empty, a leading 80, an unterminated sub-identifier, one above 2^32-1.
	[Theory]
	[InlineData("0600")]
	[InlineData("06022b80")]
	[InlineData("06032b8001")]
	[InlineData("06062b9080808000")]
	public void ReadObjectIdentifier_RefusesBadContents(string octets) =>
		Assert.Throws<SnmpDecodeException>(() => { BerReader reader = new(Vectors.Hex(octets), _limits); _ = reader.ReadObjectIdentifier(); });

	// V23: accepted non-minimal length forms (X.690 8.1.3.5).
	[Theory]
	[InlineData("04820001 aa")]
	[InlineData("048400000001 aa")]
	public void ReadOctets_AcceptsANonMinimalLength(string octets) => Assert.Equal([0xAA], new BerReader(Vectors.Hex(octets), _limits).ReadOctets().ToArray());

	// V23, refused: indefinite, reserved, and a length past the end.
	[Theory]
	[InlineData("0480")]
	[InlineData("04ff")]
	[InlineData("0402 aa")]
	public void ReadOctets_RefusesABadLength(string octets) =>
		Assert.Throws<SnmpDecodeException>(() => { BerReader reader = new(Vectors.Hex(octets), _limits); _ = reader.ReadOctets(); });

	// RFC 3416 section 3: NULL and the exceptions have no contents (X.690 8.8.2).
	[Fact]
	public void ReadNull_RefusesContents() =>
		Assert.Throws<SnmpDecodeException>(static () => { BerReader reader = new(Vectors.Hex("0501 00"), _limits); reader.ReadNull(); });

	[Fact]
	public void EnsureEnd_RefusesTrailingOctets() =>
		Assert.Throws<SnmpDecodeException>(static () =>
		{
			BerReader reader = new(Vectors.Hex("0500 00"), _limits);
			reader.ReadNull();
			reader.EnsureEnd();
		});
}
