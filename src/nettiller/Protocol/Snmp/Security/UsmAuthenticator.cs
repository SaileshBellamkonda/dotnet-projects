// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The message authentication codes of the model (RFC 3414 sections 6.3 and 7.3, RFC 7860 section 4).</summary>
internal static class UsmAuthenticator
{
	/// <summary>Gives the octets of the code of a protocol.</summary>
	public static int MacLength(SnmpAuthProtocol protocol) => throw new NotImplementedException();

	/// <summary>Computes the truncated code over the data.</summary>
	public static void Compute(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, ReadOnlySpan<byte> data, Span<byte> mac) => throw new NotImplementedException();

	/// <summary>Puts the code of a message, computed with its field zeroed, into that field.</summary>
	public static void Sign(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, Span<byte> message, int macOffset) => throw new NotImplementedException();

	/// <summary>Checks the code of a received message, over the octets as they arrived, in constant time.</summary>
	public static bool Verify(SnmpAuthProtocol protocol, ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, int macOffset, int macLength) => throw new NotImplementedException();
}
