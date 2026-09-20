// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A bound of the Telnet parser that a device broke.
/// </summary>
internal enum TelnetViolation
{
	/// <summary>No bound was broken.</summary>
	None = 0,

	/// <summary>A subnegotiation ran longer than <see cref="TelnetCodec.MAX_SUBNEGOTIATION_BYTES"/> without being terminated.</summary>
	SubnegotiationTooLong = 1,

	/// <summary>The device made the codec send more than <see cref="TelnetCodec.MAX_NEGOTIATION_REPLIES"/> replies.</summary>
	TooManyNegotiations = 2,
}
