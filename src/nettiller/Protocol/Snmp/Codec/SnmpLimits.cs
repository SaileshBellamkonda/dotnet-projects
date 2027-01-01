// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>The bounds of the codec. Each is checked before memory or time is spent on what it bounds.</summary>
internal sealed record SnmpLimits
{
	/// <summary>Gets the largest message, in octets, that is encoded: what RFC 3417 section 3.2 advises every receiver to take.</summary>
	public int MaxSendSize { get; init; } = 1472;

	/// <summary>Gets the largest message, in octets, that is decoded: the most a UDP datagram over IPv4 carries.</summary>
	public int MaxReceiveSize { get; init; } = 65_507;

	/// <summary>Gets the deepest nesting of constructed values.</summary>
	public int MaxDepth { get; init; } = 8;

	/// <summary>Gets the largest number of variable bindings of one message.</summary>
	public int MaxVarBinds { get; init; } = 1024;

	/// <summary>Gets the largest number of sub-identifiers of an object identifier (RFC 2578 section 3.5).</summary>
	public int MaxOidArcs { get; init; } = 128;

	/// <summary>Gets the longest OCTET STRING (RFC 2578 section 7.1.2).</summary>
	public int MaxOctetStringLength { get; init; } = 65_535;

	/// <summary>Gets the largest number of octets after the first one of a long-form length.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not 1 to 8, which is what a length is read into.</exception>
	public int MaxLengthOctets
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, sizeof(ulong));
			field = value;
		}
	} = 4;
}
