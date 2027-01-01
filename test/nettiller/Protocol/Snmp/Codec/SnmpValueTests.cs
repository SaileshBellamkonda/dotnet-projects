// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the values.</summary>
[Trait("Category", "Pending")]
public sealed class SnmpValueTests
{
	// V20 and V21: the edges of the numeric kinds.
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
}
