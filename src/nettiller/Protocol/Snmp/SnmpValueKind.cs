// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The type of a value, as RFC 2578 and RFC 3416 name them.</summary>
public enum SnmpValueKind
{
	/// <summary>OCTET STRING.</summary>
	OctetString,

	/// <summary>INTEGER, signed 32 bits.</summary>
	Integer32,

	/// <summary>NULL, the value of a binding in a request to read.</summary>
	Null,

	/// <summary>OBJECT IDENTIFIER.</summary>
	ObjectIdentifier,

	/// <summary>IpAddress, four octets.</summary>
	IpAddress,

	/// <summary>Counter32.</summary>
	Counter32,

	/// <summary>Gauge32, which is also Unsigned32.</summary>
	Gauge32,

	/// <summary>TimeTicks, hundredths of a second.</summary>
	TimeTicks,

	/// <summary>Opaque.</summary>
	Opaque,

	/// <summary>Counter64.</summary>
	Counter64,

	/// <summary>The <c>noSuchObject</c> exception.</summary>
	NoSuchObject,

	/// <summary>The <c>noSuchInstance</c> exception.</summary>
	NoSuchInstance,

	/// <summary>The <c>endOfMibView</c> exception.</summary>
	EndOfMibView,

	/// <summary>A tag this package does not know.</summary>
	Unknown,
}
