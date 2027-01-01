// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>The authentication protocol of a user of the <see cref="SnmpV3Agent"/> (RFC 3414 sections 6 and 7, RFC 7860).</summary>
internal enum AgentAuthProtocol
{
	/// <summary>No authentication.</summary>
	None,

	/// <summary>HMAC-MD5-96.</summary>
	Md5,

	/// <summary>HMAC-SHA-96.</summary>
	Sha1,

	/// <summary>HMAC-SHA-256 cut to 24 octets.</summary>
	Sha256,

	/// <summary>HMAC-SHA-384 cut to 32 octets.</summary>
	Sha384,

	/// <summary>HMAC-SHA-512 cut to 48 octets.</summary>
	Sha512,
}
