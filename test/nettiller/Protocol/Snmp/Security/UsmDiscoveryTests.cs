// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;
using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of engine discovery (RFC 3414 section 4).</summary>
public sealed class UsmDiscoveryTests
{
	private static readonly SnmpLimits _limits = new();

	[Fact]
	public void TheDiscoveryRequest_HasNoSecurityAndNoBindings() =>
		Assert.Equal(UsmVectors.Hex(UsmVectors.DISCOVERY), SnmpV3Message.Discovery(1, 1, 65_507).Encode(_limits, out _));

	// The answer is a Report that carries the engine identifier and usmStatsUnknownEngineIDs; it is built with the test-side BER.
	[Fact]
	public void TheReport_GivesTheEngineAndItsCounter()
	{
		byte[] engine = UsmVectors.Hex(UsmVectors.ENGINE_ID);
		byte[] report = MiniBer.Sequence(
			MiniBer.Integer(3),
			MiniBer.Sequence(MiniBer.Integer(1), MiniBer.Integer(65_507), MiniBer.OctetString([0]), MiniBer.Integer(3)),
			MiniBer.OctetString(MiniBer.Sequence(
				MiniBer.OctetString(engine), MiniBer.Integer(7), MiniBer.Integer(99), MiniBer.OctetString([]), MiniBer.OctetString([]), MiniBer.OctetString([]))),
			MiniBer.Sequence(
				MiniBer.OctetString(engine),
				MiniBer.OctetString([]),
				MiniBer.Constructed(
					0xA8,
					MiniBer.Integer(1),
					MiniBer.Integer(0),
					MiniBer.Integer(0),
					MiniBer.Sequence(MiniBer.Sequence(MiniBer.Oid("1.3.6.1.6.3.15.1.1.4.0"), MiniBer.Unsigned(1, 0x41))))));

		SnmpV3Message message = SnmpV3Message.Decode(report, _limits);

		Assert.Equal(engine, message.Security.EngineId.ToArray());
		Assert.Equal(SnmpPduType.Report, message.ScopedPdu?.Pdu.Type);
		Assert.Equal("1.3.6.1.6.3.15.1.1.4.0", Assert.Single(message.ScopedPdu!.Pdu.VarBinds).Oid.Value);
		Assert.Equal("1.3.6.1.6.3.15.1.1.4.0", message.Report?.Counter.Value);
	}
}
