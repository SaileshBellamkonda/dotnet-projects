// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>The privacy protocol of a user of the <see cref="SnmpV3Agent"/>.</summary>
internal enum AgentPrivProtocol
{
	/// <summary>No privacy.</summary>
	None,

	/// <summary>CBC-DES (RFC 3414 section 8).</summary>
	Des,

	/// <summary>CFB128-AES-128 (RFC 3826).</summary>
	Aes128,
}
