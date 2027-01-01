// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of what version 1 does differently.</summary>
public sealed class SnmpMessageV1Tests
{
	private static readonly SnmpLimits _limits = new();

	private static byte[] Response(byte[] value) => MiniBer.Sequence(
		MiniBer.Integer(0),
		MiniBer.OctetString("public"u8),
		MiniBer.Constructed(0xA2, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3"), value))));

	// RFC 1157 section 4: the version number of SNMPv1 is 0.
	[Fact]
	public void Decode_VersionZero_IsVersion1() => Assert.Equal(SnmpVersion.V1, SnmpMessage.Decode(Response(MiniBer.Null()), _limits).Version);

	// RFC 3584: the exception values and Counter64 do not exist in version 1.
	[Theory]
	[InlineData("8000")]
	[InlineData("8100")]
	[InlineData("8200")]
	[InlineData("460101")]
	public void Decode_AValueOfVersion2_IsRefused(string value) => Assert.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(Response(Vectors.Hex(value)), _limits));

	[Fact]
	public void Encode_ACounter64_IsRefused()
	{
		SnmpMessage message = new(SnmpVersion.V1, "public"u8.ToArray(), new SnmpPdu(SnmpPduType.SetRequest, 1, 0, 0, [new SnmpVarBind(new SnmpOid("1.3"), SnmpValue.Counter64(1))]));

		_ = Assert.Throws<ArgumentException>(() => message.Encode(_limits));
	}

	// RFC 1157 section 4.1: version 1 has no GetBulk.
	[Fact]
	public void GetBulk_IsRefused_BothWays()
	{
		SnmpMessage message = new(SnmpVersion.V1, "public"u8.ToArray(), new SnmpPdu(SnmpPduType.GetBulkRequest, 1, 0, 1, []));

		_ = Assert.Throws<ArgumentException>(() => message.Encode(_limits));
		_ = Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(Pdu(0xA5, 0, 1), _limits));
	}

	// RFC 1157 section 4.1.1: the error status of version 1 ends at genErr (5).
	[Fact]
	public void Decode_AnErrorStatusOfVersion2_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(Pdu(0xA2, 6, 1), _limits));

	private static byte[] Pdu(byte tag, int status, int index) => MiniBer.Sequence(
		MiniBer.Integer(0),
		MiniBer.OctetString("public"u8),
		MiniBer.Constructed(tag, MiniBer.Integer(1), MiniBer.Integer(status), MiniBer.Integer(index), MiniBer.Sequence()));
}
