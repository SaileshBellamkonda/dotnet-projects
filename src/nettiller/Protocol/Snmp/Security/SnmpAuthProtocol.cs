// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The authentication protocols of the user-based security model (RFC 3414 section 6 and 7, RFC 7860).</summary>
internal enum SnmpAuthProtocol
{
	None,
	Md5,
	Sha1,
	Sha256,
	Sha384,
	Sha512,
}
