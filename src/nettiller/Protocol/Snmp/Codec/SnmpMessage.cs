// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>A v1 or v2c message (RFC 1157 section 4, RFC 1901 section 3). It is no record, so that no generated text holds the community.</summary>
/// <param name="version">The version.</param>
/// <param name="community">The community, which is a secret.</param>
/// <param name="pdu">The PDU.</param>
[DebuggerDisplay("SnmpMessage")]
internal sealed class SnmpMessage(SnmpVersion version, ReadOnlyMemory<byte> community, SnmpPdu pdu)
{
	public SnmpVersion Version { get; } = version;

	public ReadOnlyMemory<byte> Community { get; } = community;

	public SnmpPdu Pdu { get; } = pdu;

	/// <summary>Decodes a datagram.</summary>
	public static SnmpMessage Decode(ReadOnlyMemory<byte> datagram, SnmpLimits limits) => throw new NotImplementedException();

	/// <summary>Encodes the message.</summary>
	public byte[] Encode(SnmpLimits limits) => throw new NotImplementedException();
}
