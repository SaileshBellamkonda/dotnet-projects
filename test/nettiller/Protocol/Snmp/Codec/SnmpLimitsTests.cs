// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>One case for each limit: it fires before what it bounds is built.</summary>
public sealed class SnmpLimitsTests
{
	private static void Decode(SnmpLimits limits) => _ = SnmpMessage.Decode(Vectors.Hex(Vectors.V2C_GET_SYS_DESCR), limits);

	// The GetRequest vector is 40 octets.
	[Fact]
	public void Decode_AMessageOverTheSizeLimit_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => Decode(new() { MaxReceiveSize = 39 }));

	[Fact]
	public void Encode_AMessageOverTheSizeLimit_IsRefused()
	{
		SnmpMessage message = new(SnmpVersion.V2c, new byte[64], new SnmpPdu(SnmpPduType.GetRequest, 1, 0, 0, []));

		_ = Assert.Throws<ArgumentException>(() => message.Encode(new SnmpLimits { MaxSendSize = 40 }));
	}

	// The GetRequest nests message, PDU, list and binding.
	[Fact]
	public void Decode_NestingBeyondTheDepth_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => Decode(new() { MaxDepth = 3 }));

	[Fact]
	public void Decode_MoreBindingsThanTheLimit_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => Decode(new() { MaxVarBinds = 0 }));

	// The name in the GetRequest has nine sub-identifiers.
	[Fact]
	public void Decode_AnIdentifierWithMoreArcsThanTheLimit_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => Decode(new() { MaxOidArcs = 8 }));

	// The community of the GetRequest is six octets.
	[Fact]
	public void Decode_AnOctetStringOverTheLimit_IsRefused() => Assert.Throws<SnmpDecodeException>(static () => Decode(new() { MaxOctetStringLength = 5 }));

	// Five length octets, and a length far beyond the data.
	[Theory]
	[InlineData("3085000000000100")]
	[InlineData("3084ffffffff")]
	public void Decode_ALengthBeyondTheLimits_IsRefused(string octets) => Assert.Throws<SnmpDecodeException>(() => SnmpMessage.Decode(Vectors.Hex(octets), new SnmpLimits()));

	[Fact]
	public void Encode_MoreBindingsThanTheLimit_IsRefused()
	{
		SnmpMessage message = new(SnmpVersion.V2c, "public"u8.ToArray(), new SnmpPdu(SnmpPduType.GetRequest, 1, 0, 0, [new SnmpVarBind(new SnmpOid("1.3"))]));

		_ = Assert.Throws<ArgumentException>(() => message.Encode(new SnmpLimits { MaxVarBinds = 0 }));
	}
}
