// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the version 3 message and its security parameters (RFC 3412 section 6, RFC 3414 section 2.4).</summary>
public sealed class SnmpV3MessageTests
{
	private static readonly SnmpLimits _limits = new();

	private static SnmpScopedPdu Scoped() => new(
		UsmVectors.Hex(UsmVectors.ENGINE_ID),
		ReadOnlyMemory<byte>.Empty,
		new SnmpPdu(SnmpPduType.GetRequest, 1, 0, 0, [new SnmpVarBind(new SnmpOid("1.3.6.1.2.1.1.1.0"), SnmpValue.Null)]));

	private static UsmSecurityParameters Security(int macLength, int saltLength) => new()
	{
		EngineId = UsmVectors.Hex(UsmVectors.ENGINE_ID),
		EngineBoots = 1,
		EngineTime = 2,
		UserName = "tester"u8.ToArray(),
		AuthParameters = new byte[macLength],
		PrivacyParameters = saltLength == 0 ? default : UsmVectors.Hex("0000000000000001"),
	};

	[Fact]
	public void Encode_TheScopedPdu_GivesTheVector() => Assert.Equal(UsmVectors.Hex(UsmVectors.SCOPED), Scoped().Encode(_limits));

	[Fact]
	public void Encode_AnAuthenticatedRequest_LeavesTheFieldZeroed_AndTellsWhereItIs()
	{
		SnmpV3Message message = new()
		{
			MessageId = 2,
			MaxSize = 65_507,
			Bits = SnmpMessageBits.Authenticated | SnmpMessageBits.Reportable,
			Security = Security(12, 0),
			ScopedPdu = Scoped(),
		};

		byte[] encoded = message.Encode(_limits, out int offset);

		Assert.Equal(UsmVectors.Hex(UsmVectors.AUTH_ZEROED), encoded);
		Assert.Equal(55, offset);
	}

	// The message with authentication and privacy: encrypted first, then signed over the whole.
	[Fact]
	public void Encode_ThenSign_AnEncryptedRequest_GivesTheVector()
	{
		SnmpV3Message message = new()
		{
			MessageId = 2,
			MaxSize = 65_507,
			Bits = SnmpMessageBits.Authenticated | SnmpMessageBits.Private | SnmpMessageBits.Reportable,
			Security = Security(12, 8),
			EncryptedPdu = UsmVectors.Hex(UsmVectors.AES_CIPHER),
		};

		byte[] encoded = message.Encode(_limits, out int offset);
		UsmAuthenticator.Sign(SnmpAuthProtocol.Sha1, UsmVectors.Hex(UsmVectors.SHA_MAPLE), encoded, offset);

		Assert.Equal(UsmVectors.Hex(UsmVectors.AUTH_PRIV), encoded);
	}

	[Fact]
	public void Decode_AnEncryptedRequest_LeavesThePduEncrypted()
	{
		SnmpV3Message message = SnmpV3Message.Decode(UsmVectors.Hex(UsmVectors.AUTH_PRIV), _limits);

		Assert.Equal(2, message.MessageId);
		Assert.Equal("tester"u8.ToArray(), message.Security.UserName.ToArray());
		Assert.Equal(12, message.Security.AuthParameters.Length);
		Assert.Equal(message.Security.AuthParameters.ToArray(), UsmVectors.Hex(UsmVectors.AUTH_PRIV).AsSpan(message.AuthOffset, 12).ToArray());
		Assert.Null(message.ScopedPdu);
		Assert.Equal(UsmVectors.Hex(UsmVectors.AES_CIPHER), message.EncryptedPdu.ToArray());
	}

	private static byte[] Message(int version, byte[] bits, byte[] userName, byte[] engineId) => MiniBer.Sequence(
		MiniBer.Integer(version),
		MiniBer.Sequence(MiniBer.Integer(1), MiniBer.Integer(65_507), MiniBer.OctetString(bits), MiniBer.Integer(3)),
		MiniBer.OctetString(MiniBer.Sequence(
			MiniBer.OctetString(engineId), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.OctetString(userName), MiniBer.OctetString([]), MiniBer.OctetString([]))),
		MiniBer.Sequence(MiniBer.OctetString([]), MiniBer.OctetString([]), MiniBer.Constructed(0xA2, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence())));

	// Another version, privacy without authentication, flags of another length, a user name over 32 octets and an engine identifier over 32.
	[Theory]
	[InlineData(2, 1, 0, 0, 0)]
	[InlineData(3, 1, 2, 0, 0)]
	[InlineData(3, 2, 0, 0, 0)]
	[InlineData(3, 1, 0, 33, 0)]
	[InlineData(3, 1, 0, 0, 33)]
	public void Decode_ABadHeader_IsRefused(int version, int bitsLength, int bits, int userLength, int engineLength)
	{
		byte[] octets = new byte[bitsLength];
		octets[0] = (byte)bits;

		_ = Assert.Throws<SnmpDecodeException>(() => SnmpV3Message.Decode(Message(version, octets, new byte[userLength], new byte[engineLength]), _limits));
	}

	[Fact]
	public void Decode_SecurityParametersOverTheLimit_AreRefused() =>
		Assert.Throws<SnmpDecodeException>(static () => UsmSecurityParameters.Decode(
			MiniBer.Sequence(
				MiniBer.OctetString([]), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.OctetString([]), MiniBer.OctetString(new byte[64]), MiniBer.OctetString([])),
			new SnmpLimits { MaxOctetStringLength = 32 }));

	[Fact]
	public void Encode_AnEncryptedRequest_TellsWhereTheFieldIs_AndDecodesBack()
	{
		SnmpV3Message message = new()
		{
			MessageId = 2,
			MaxSize = 65_507,
			Bits = SnmpMessageBits.Authenticated | SnmpMessageBits.Private | SnmpMessageBits.Reportable,
			Security = Security(48, 8) with { AuthParameters = Enumerable.Repeat((byte)0xEE, 48).ToArray() },
			EncryptedPdu = new byte[200],
		};

		byte[] encoded = message.Encode(_limits, out int offset);

		Assert.Equal(message.Security.AuthParameters.ToArray(), encoded.AsSpan(offset, 48).ToArray());
		Assert.Equal(offset, SnmpV3Message.Decode(encoded, _limits).AuthOffset);
	}

	[Fact]
	public void Decode_APaddedScopedPdu_IgnoresThePadding()
	{
		byte[] padded = [.. UsmVectors.Hex(UsmVectors.SCOPED), 0, 0, 0];

		SnmpScopedPdu scoped = SnmpScopedPdu.Decode(padded, _limits);

		Assert.Equal(SnmpPduType.GetRequest, scoped.Pdu.Type);
	}

	[Fact]
	public void Decode_AScopedPduWithMoreThanPadding_IsRefused()
	{
		byte[] padded = [.. UsmVectors.Hex(UsmVectors.SCOPED), .. new byte[8]];

		_ = Assert.Throws<SnmpDecodeException>(() => SnmpScopedPdu.Decode(padded, _limits));
	}

	[Fact]
	public void Decode_ACutMessage_IsRefused_AtEveryLength()
	{
		byte[] whole = UsmVectors.Hex(UsmVectors.AUTH_PRIV);

		for (int length = 0; length < whole.Length; length++)
		{
			_ = Assert.Throws<SnmpDecodeException>(() => SnmpV3Message.Decode(whole.AsMemory(0, length), _limits));
		}
	}

	[Fact]
	public void Decode_AReportWithoutABinding_IsRefused()
	{
		byte[] scoped = MiniBer.Sequence(
			MiniBer.OctetString([]), MiniBer.OctetString([]), MiniBer.Constructed(0xA8, MiniBer.Integer(1), MiniBer.Integer(0), MiniBer.Integer(0), MiniBer.Sequence()));

		_ = Assert.Throws<SnmpDecodeException>(() => SnmpScopedPdu.Decode(scoped, _limits));
	}

	[Theory]
	[InlineData(484, 484)]
	[InlineData(65_507, 1472)]
	public void LimitSends_TakesTheSmallerSize(int peer, int expected) =>
		Assert.Equal(expected, new SnmpV3Message { MaxSize = peer }.LimitSends(_limits).MaxSendSize);
}
