// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A version 3 message (RFC 3412 section 6). It carries either the scoped PDU or its encryption.</summary>
internal sealed class SnmpV3Message
{
	public int MessageId { get; init; }

	public int MaxSize { get; init; }

	public SnmpMessageBits Bits { get; init; }

	public UsmSecurityParameters Security { get; init; } = new();

	public SnmpScopedPdu? ScopedPdu { get; init; }

	public ReadOnlyMemory<byte> EncryptedPdu { get; init; }

	/// <summary>Builds the request that discovers an engine: no security, no user and no bindings (RFC 3414 section 4).</summary>
	public static SnmpV3Message Discovery(int messageId, int requestId, int maxSize) => throw new NotImplementedException();

	/// <summary>Decodes a datagram. An encrypted scoped PDU stays encrypted.</summary>
	public static SnmpV3Message Decode(ReadOnlyMemory<byte> datagram, SnmpLimits limits) => throw new NotImplementedException();

	/// <summary>Encodes the message and tells where the authentication parameters start, or -1 when it has none.</summary>
	public byte[] Encode(SnmpLimits limits, out int authOffset) => throw new NotImplementedException();
}
