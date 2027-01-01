// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>The PDU types of the v1 and v2c messages, by their identifier octet (RFC 3416 section 3).</summary>
internal enum SnmpPduType
{
	None = 0,
	GetRequest = 0xA0,
	GetNextRequest = 0xA1,
	Response = 0xA2,
	SetRequest = 0xA3,
	GetBulkRequest = 0xA5,
	Report = 0xA8,
}
