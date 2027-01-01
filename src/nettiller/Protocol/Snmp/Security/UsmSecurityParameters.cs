// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>The security parameters of the model (RFC 3414 section 2.4), which travel as an octet string that holds a sequence.</summary>
internal sealed record UsmSecurityParameters
{
	public ReadOnlyMemory<byte> EngineId { get; init; }

	public int EngineBoots { get; init; }

	public int EngineTime { get; init; }

	public ReadOnlyMemory<byte> UserName { get; init; }

	public ReadOnlyMemory<byte> AuthParameters { get; init; }

	public ReadOnlyMemory<byte> PrivacyParameters { get; init; }

	/// <summary>Encodes the sequence, without the octet string around it.</summary>
	public byte[] Encode(SnmpLimits limits) => throw new NotImplementedException();

	/// <summary>Decodes the sequence.</summary>
	public static UsmSecurityParameters Decode(ReadOnlyMemory<byte> data, SnmpLimits limits) => throw new NotImplementedException();
}
