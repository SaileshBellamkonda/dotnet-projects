// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the test-side BER against vectors that were derived without either codec. It is the independent oracle of the codec tests, so none of these is pending.</summary>
public sealed class MiniBerTests
{
	// The example of RFC 3417 section 8.1.
	[Fact]
	public void Read_TheExampleOfRfc3417_GivesItsFields()
	{
		MiniBer.Element pdu = Assert.Single(MiniBer.Read(Vectors.Hex(Vectors.RFC3417_GET_BULK)));
		List<MiniBer.Element> fields = MiniBer.Read(pdu.Content);

		Assert.Equal(0xA5, pdu.Tag);
		Assert.Equal(1_414_684_022, MiniBer.ToInteger(fields[0].Content));
		Assert.Equal(1, MiniBer.ToInteger(fields[1].Content));
		Assert.Equal(2, MiniBer.ToInteger(fields[2].Content));
		Assert.Equal(
			["1.3.6.1.2.1.1.3", "1.3.6.1.2.1.4.22.1.2", "1.3.6.1.2.1.4.22.1.4"],
			MiniBer.Read(fields[3].Content).Select(static binding => MiniBer.ToOid(MiniBer.Read(binding.Content)[0].Content)));
	}

	// The GetRequest vector.
	[Fact]
	public void Write_TheVersion2cMessage_GivesItsOctets()
	{
		byte[] message = MiniBer.Sequence(
			MiniBer.Integer(1),
			MiniBer.OctetString("public"u8),
			MiniBer.Constructed(0xA0, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3.6.1.2.1.1.1.0"), MiniBer.Null()))));

		Assert.Equal(Vectors.Hex(Vectors.V2C_GET_SYS_DESCR), message);
	}

	// The edges of INTEGER.
	[Theory]
	[InlineData(0, "020100")]
	[InlineData(127, "02017f")]
	[InlineData(128, "02020080")]
	[InlineData(256, "02020100")]
	[InlineData(-1, "0201ff")]
	[InlineData(-128, "020180")]
	[InlineData(-129, "0202ff7f")]
	[InlineData(int.MaxValue, "02047fffffff")]
	[InlineData(int.MinValue, "020480000000")]
	public void Integer_IsMinimalTwosComplement(long number, string octets)
	{
		Assert.Equal(Vectors.Hex(octets), MiniBer.Integer(number));
		Assert.Equal(number, MiniBer.ToInteger(Assert.Single(MiniBer.Read(Vectors.Hex(octets))).Content));
	}

	// The edges of the unsigned types.
	[Theory]
	[InlineData(0UL, 0x41, "410100")]
	[InlineData(4_294_967_295UL, 0x41, "410500ffffffff")]
	[InlineData(9_223_372_036_854_775_808UL, 0x46, "4609008000000000000000")]
	[InlineData(ulong.MaxValue, 0x46, "460900ffffffffffffffff")]
	public void Unsigned_KeepsALeadingZeroBeforeASetTopBit(ulong number, byte tag, string octets)
	{
		Assert.Equal(Vectors.Hex(octets), MiniBer.Unsigned(number, tag));
		Assert.Equal(number, MiniBer.ToUnsigned(Assert.Single(MiniBer.Read(Vectors.Hex(octets))).Content));
	}

	// The edges of OBJECT IDENTIFIER.
	[Theory]
	[InlineData("1.3", "06012b")]
	[InlineData("1.3.6.1.4.1.311", "06072b060104018237")]
	[InlineData("1.3.127", "06022b7f")]
	[InlineData("1.3.128", "06032b8100")]
	[InlineData("1.3.16383", "06032bff7f")]
	[InlineData("1.3.16384", "06042b818000")]
	[InlineData("1.3.4294967295", "06062b8fffffff7f")]
	[InlineData("0.0", "060100")]
	[InlineData("2.999", "06028837")]
	public void Oid_JoinsTheFirstTwoArcsAndUsesBase128(string dotted, string octets)
	{
		Assert.Equal(Vectors.Hex(octets), MiniBer.Oid(dotted));
		Assert.Equal(dotted, MiniBer.ToOid(Assert.Single(MiniBer.Read(Vectors.Hex(octets))).Content));
	}

	// The length forms.
	[Theory]
	[InlineData(127, "7f")]
	[InlineData(128, "8180")]
	[InlineData(255, "81ff")]
	[InlineData(256, "820100")]
	[InlineData(65_535, "82ffff")]
	public void Length_UsesTheShortFormBelow128(int length, string octets) => Assert.Equal(Vectors.Hex(octets), MiniBer.Length(length));

	// more length octets than needed are the sender's option (X.690 8.1.3.5).
	[Theory]
	[InlineData("04820001 aa")]
	[InlineData("048400000001 aa")]
	public void Read_AcceptsANonMinimalLength(string octets) => Assert.Equal([0xAA], Assert.Single(MiniBer.Read(Vectors.Hex(octets))).Content);

	// The length forms.
	[Theory]
	[InlineData("0480")]
	[InlineData("04ff")]
	[InlineData("04850000000001 aa")]
	[InlineData("0402 aa")]
	public void Read_RefusesABadLength(string octets) => Assert.Throws<FormatException>(() => MiniBer.Read(Vectors.Hex(octets)));
}
