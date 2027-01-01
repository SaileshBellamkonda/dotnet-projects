// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Tests of the v2c message and its PDUs.</summary>
public sealed class SnmpMessageV2cTests
{
	private static readonly SnmpLimits _limits = new();

	private static SnmpMessage Message(SnmpPduType type, SnmpValue value, SnmpVersion version = SnmpVersion.V2c) =>
		new(version, "public"u8.ToArray(), new SnmpPdu(type, 1, 0, 0, [new SnmpVarBind(new SnmpOid("1.3.6.1.2.1.1.1.0"), value)]));

	// The GetRequest vector.
	[Fact]
	public void Encode_TheGetRequest_GivesTheVector() => Assert.Equal(Vectors.Hex(Vectors.V2C_GET_SYS_DESCR), Message(SnmpPduType.GetRequest, SnmpValue.Null).Encode(_limits));

	// The GetRequest vector.
	[Fact]
	public void Decode_TheGetRequest_GivesItsFields()
	{
		SnmpMessage message = SnmpMessage.Decode(Vectors.Hex(Vectors.V2C_GET_SYS_DESCR), _limits);

		Assert.Equal(SnmpVersion.V2c, message.Version);
		Assert.Equal("public"u8.ToArray(), message.Community.ToArray());
		Assert.Equal(SnmpPduType.GetRequest, message.Pdu.Type);
		Assert.Equal(1, message.Pdu.RequestId);
		Assert.Equal("1.3.6.1.2.1.1.1.0", Assert.Single(message.Pdu.VarBinds).Oid.Value);
	}

	// RFC 3416 section 3: one case for each PDU type; the expectation is built by the test-side BER.
	[Theory]
	[InlineData(0xA0)]
	[InlineData(0xA1)]
	[InlineData(0xA2)]
	[InlineData(0xA3)]
	[InlineData(0xA5)]
	public void Encode_EachPduType_MatchesTheIndependentEncoding(byte tag)
	{
		byte[] expected = MiniBer.Sequence(
			MiniBer.Integer(1),
			MiniBer.OctetString("public"u8),
			MiniBer.Constructed(tag, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3.6.1.2.1.1.1.0"), MiniBer.Null()))));

		Assert.Equal(expected, Message((SnmpPduType)tag, SnmpValue.Null).Encode(_limits));
	}

	// RFC 3416 section 3: the exceptions are context-specific NULLs.
	[Theory]
	[InlineData(0x80, SnmpValueKind.NoSuchObject)]
	[InlineData(0x81, SnmpValueKind.NoSuchInstance)]
	[InlineData(0x82, SnmpValueKind.EndOfMibView)]
	public void Decode_AnExceptionValue_GivesItsKind(byte tag, SnmpValueKind kind)
	{
		byte[] response = MiniBer.Sequence(
			MiniBer.Integer(1),
			MiniBer.OctetString("public"u8),
			MiniBer.Constructed(0xA2, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3"), MiniBer.Null(tag)))));

		Assert.Equal(kind, Assert.Single(SnmpMessage.Decode(response, _limits).Pdu.VarBinds).Value?.Kind);
	}

	// The Trap of version 1 is no PDU this package reads.
	[Fact]
	public void Decode_ATrapPdu_IsRefused() =>
		Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(MiniBer.Sequence(MiniBer.Integer(1), MiniBer.OctetString("public"u8), MiniBer.Constructed(0xA4)), _limits));

	[Fact]
	public void Decode_TrailingOctets_AreRefused() =>
		Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(Vectors.Hex(Vectors.V2C_GET_SYS_DESCR + "00"), _limits));

	// RFC 3416 section 3: statuses end at inconsistentName (18), and no field of the three is negative but the request-id.
	[Theory]
	[InlineData(19, 0)]
	[InlineData(-1, 0)]
	[InlineData(0, -1)]
	public void Decode_ErrorFieldsOutOfRange_AreRefused(int status, int index) =>
		Assert.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(
			MiniBer.Sequence(
				MiniBer.Integer(1),
				MiniBer.OctetString("public"u8),
				MiniBer.Constructed(0xA2, MiniBer.Integer(-1), MiniBer.Integer(status), MiniBer.Integer(index), MiniBer.Sequence())),
			_limits));

	// Version 3 has a message of its own (RFC 3412 section 6).
	[Fact]
	public void Version3_IsRefused_BothWays()
	{
		SnmpMessage message = Message(SnmpPduType.GetRequest, SnmpValue.Null, SnmpVersion.V3);

		_ = Assert.Throws<ArgumentException>(() => message.Encode(_limits));
		_ = Assert.Throws<SnmpDecodeException>(static () => SnmpMessage.Decode(MiniBer.Sequence(MiniBer.Integer(3)), _limits));
	}

	[Fact]
	public void Decode_AValueOfAnUnknownType_IsKept()
	{
		byte[] response = MiniBer.Sequence(
			MiniBer.Integer(1),
			MiniBer.OctetString("public"u8),
			MiniBer.Constructed(0xA2, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3"), MiniBer.Tlv(0x45, [7])))));

		Assert.Equal(SnmpValueKind.Unknown, Assert.Single(SnmpMessage.Decode(response, _limits).Pdu.VarBinds).Value?.Kind);
	}
}
