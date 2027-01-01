// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The privacy protocol of an SNMPv3 user.</summary>
public enum SnmpPrivProtocol
{
	/// <summary>No privacy: the data travels in clear text.</summary>
	None,

	/// <summary>CBC-DES (RFC 3414). It needs <see cref="SnmpOptions.AllowLegacyDes"/>.</summary>
	Des,

	/// <summary>CFB128-AES-128 (RFC 3826).</summary>
	Aes128,
}
