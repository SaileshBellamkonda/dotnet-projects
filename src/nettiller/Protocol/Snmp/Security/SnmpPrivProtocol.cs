// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The privacy protocols of the user-based security model (RFC 3414 section 8, RFC 3826).</summary>
internal enum SnmpPrivProtocol
{
	None,
	Des,
	Aes128,
}
