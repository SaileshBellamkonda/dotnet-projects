// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Turns passwords into keys (RFC 3414 section 2.6 and appendix A.2, RFC 7860 section 9.3).</summary>
internal static class UsmKeyLocalizer
{
	/// <summary>Derives the user key: the hash of the password repeated to 1,048,576 octets.</summary>
	public static byte[] DeriveUserKey(SnmpAuthProtocol protocol, ReadOnlySpan<byte> password) => throw new NotImplementedException();

	/// <summary>Localizes a user key to one engine.</summary>
	public static byte[] Localize(SnmpAuthProtocol protocol, ReadOnlySpan<byte> userKey, ReadOnlySpan<byte> engineId) => throw new NotImplementedException();
}
