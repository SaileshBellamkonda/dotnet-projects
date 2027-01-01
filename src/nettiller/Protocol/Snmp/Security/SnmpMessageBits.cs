// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The bits of the message flags (RFC 3412 section 6.4).</summary>
[Flags]
internal enum SnmpMessageBits
{
	None = 0,
	Authenticated = 1,
	Private = 2,
	Reportable = 4,
}
