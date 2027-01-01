// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A PDU and the context it belongs to (RFC 3412 section 6.8).</summary>
/// <param name="ContextEngineId">The context engine identifier.</param>
/// <param name="ContextName">The context name.</param>
/// <param name="Pdu">The PDU.</param>
internal sealed record SnmpScopedPdu(ReadOnlyMemory<byte> ContextEngineId, ReadOnlyMemory<byte> ContextName, SnmpPdu Pdu)
{
	/// <summary>Encodes the scoped PDU, which is what privacy encrypts.</summary>
	public byte[] Encode(SnmpLimits limits) => throw new NotImplementedException();
}
