// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The authentication protocol of an SNMPv3 user.</summary>
public enum SnmpAuthProtocol
{
	/// <summary>No authentication.</summary>
	None,

	/// <summary>HMAC-MD5-96 (RFC 3414). It needs <see cref="SnmpOptions.AllowLegacyMd5"/>.</summary>
	Md5,

	/// <summary>HMAC-SHA-96 (RFC 3414).</summary>
	Sha1,

	/// <summary>HMAC-SHA-256 cut to 192 bits (RFC 7860).</summary>
	Sha256,

	/// <summary>HMAC-SHA-384 cut to 256 bits (RFC 7860).</summary>
	Sha384,

	/// <summary>HMAC-SHA-512 cut to 384 bits (RFC 7860).</summary>
	Sha512,
}
