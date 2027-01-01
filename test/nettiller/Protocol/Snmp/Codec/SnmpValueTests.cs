// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the values.</summary>
public sealed class SnmpValueTests
{
	// the edges of the numeric kinds.
	[Fact]
	public void Numbers_KeepTheirKindAndRange()
	{
		Assert.Equal(int.MinValue, SnmpValue.Integer32(int.MinValue).SignedNumber);
		Assert.Equal(uint.MaxValue, SnmpValue.Counter32(uint.MaxValue).UnsignedNumber);
		Assert.Equal(SnmpValueKind.Gauge32, SnmpValue.Gauge32(1).Kind);
		Assert.Equal(SnmpValueKind.TimeTicks, SnmpValue.TimeTicks(1).Kind);
		Assert.Equal(ulong.MaxValue, SnmpValue.Counter64(ulong.MaxValue).UnsignedNumber);
	}

	// RFC 2578 section 7.1.5.
	[Theory]
	[InlineData(3)]
	[InlineData(5)]
	public void IpAddress_RefusesOtherThanFourOctets(int length) => Assert.Throws<ArgumentException>(() => SnmpValue.IpAddress(new byte[length]));

	[Fact]
	public void OctetString_CopiesItsOctets_AndComparesByThem()
	{
		byte[] octets = [1, 2];
		SnmpValue value = SnmpValue.OctetString(octets);
		octets[0] = 9;

		Assert.Equal(SnmpValue.OctetString([1, 2]), value);
		Assert.Equal("0102", value.ToHexString());
	}

	[Fact]
	public void ToString_OfALongOctetString_IsBounded() => Assert.True(SnmpValue.Opaque(new byte[4096]).ToString().Length < 512);

	[Fact]
	public void ObjectIdentifier_KeepsTheIdentifier() => Assert.Equal(new SnmpOid("1.3.6"), SnmpValue.ObjectIdentifier(new SnmpOid("1.3.6")).Oid);

	[Fact]
	public void Equality_IsByKindAndContent()
	{
		Assert.Equal(new SnmpValue("ab"), SnmpValue.OctetString("ab"u8));
		Assert.Equal(new SnmpValue("ab").GetHashCode(), SnmpValue.OctetString("ab"u8).GetHashCode());
		Assert.NotEqual(SnmpValue.Counter32(1), SnmpValue.Gauge32(1));
		Assert.NotEqual(SnmpValue.OctetString([1]), SnmpValue.Opaque([1]));
	}

	// RFC 2578 section 7.1 and RFC 3416 section 3 tags, with the edges of the numeric types.
	[Theory]
	[InlineData("020480000000", SnmpValueKind.Integer32, "-2147483648")]
	[InlineData("0402 6162", SnmpValueKind.OctetString, "ab")]
	[InlineData("0500", SnmpValueKind.Null, "")]
	[InlineData("06012b", SnmpValueKind.ObjectIdentifier, "1.3")]
	[InlineData("4004 c0000201", SnmpValueKind.IpAddress, "192.0.2.1")]
	[InlineData("410500ffffffff", SnmpValueKind.Counter32, "4294967295")]
	[InlineData("420101", SnmpValueKind.Gauge32, "1")]
	[InlineData("430100", SnmpValueKind.TimeTicks, "0")]
	[InlineData("4401 ff", SnmpValueKind.Opaque, "ff")]
	[InlineData("460900ffffffffffffffff", SnmpValueKind.Counter64, "18446744073709551615")]
	[InlineData("8000", SnmpValueKind.NoSuchObject, "")]
	[InlineData("8100", SnmpValueKind.NoSuchInstance, "")]
	[InlineData("8200", SnmpValueKind.EndOfMibView, "")]
	public void Value_DecodesAndEncodes(string octets, SnmpValueKind kind, string text)
	{
		BerReader reader = new(Vectors.Hex(octets), new());
		SnmpValue value = reader.ReadValue();

		Assert.Equal(kind, value.Kind);
		Assert.Equal(text, value.Text);
		Assert.Equal(Vectors.Hex(octets), Encoded(value));
	}

	[Fact]
	public void Value_OfAnUnknownTag_IsKept_AndNeverWritten()
	{
		BerReader reader = new(Vectors.Hex("4501 07"), new());
		SnmpValue value = reader.ReadValue();

		Assert.Equal(SnmpValueKind.Unknown, value.Kind);
		Assert.Equal(0x45, value.UnknownTag);
		Assert.Equal([7], value.Octets.ToArray());
		_ = Assert.Throws<ArgumentException>(() => Encoded(value));
	}

	// An IpAddress of another length, a constructed value, and an exception with contents.
	[Theory]
	[InlineData("4003 010203")]
	[InlineData("3000")]
	[InlineData("8001 00")]
	public void Value_ThatIsNotValid_IsRefused(string octets) =>
		Assert.Throws<SnmpDecodeException>(() => { BerReader reader = new(Vectors.Hex(octets), new()); _ = reader.ReadValue(); });

	private static byte[] Encoded(SnmpValue value)
	{
		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, new SnmpLimits());
		writer.WriteValue(value);
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	[Fact]
	public void ToString_ReplacesControlCharacters() => Assert.Equal("OctetString: a..[2Jb", new SnmpValue("a\r\n[2Jb").ToString());

	// What travels decides both the text and the equality, also for a string that has no UTF-8 form.
	[Fact]
	public void Text_AgreesWithEquality()
	{
		SnmpValue lone = new("\ud800");
		SnmpValue replaced = new("\ufffd");

		Assert.Equal(replaced, lone);
		Assert.Equal(replaced.Text, lone.Text);
		Assert.Equal(SnmpValueKind.OctetString, lone.Kind);
	}
}
