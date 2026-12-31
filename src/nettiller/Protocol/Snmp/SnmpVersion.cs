// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The versions of SNMP a target can speak.</summary>
public enum SnmpVersion
{
	/// <summary>SNMPv1 (RFC 1157), with a community string.</summary>
	V1,

	/// <summary>SNMPv2c (RFC 1901), with a community string.</summary>
	V2c,

	/// <summary>SNMPv3 (RFC 3414), with the user-based security model.</summary>
	V3,
}
