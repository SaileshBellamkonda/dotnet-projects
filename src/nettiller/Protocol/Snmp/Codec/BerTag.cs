// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>The identifier octets SNMP uses (RFC 2578, RFC 3416).</summary>
internal static class BerTag
{
	public const byte INTEGER = 0x02;
	public const byte OCTET_STRING = 0x04;
	public const byte NULL = 0x05;
	public const byte OBJECT_IDENTIFIER = 0x06;
	public const byte SEQUENCE = 0x30;
	public const byte IP_ADDRESS = 0x40;
	public const byte COUNTER32 = 0x41;
	public const byte GAUGE32 = 0x42;
	public const byte TIME_TICKS = 0x43;
	public const byte OPAQUE = 0x44;
	public const byte COUNTER64 = 0x46;
	public const byte NO_SUCH_OBJECT = 0x80;
	public const byte NO_SUCH_INSTANCE = 0x81;
	public const byte END_OF_MIB_VIEW = 0x82;
}
