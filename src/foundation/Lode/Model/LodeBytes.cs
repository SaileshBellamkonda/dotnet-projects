// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A sequence of octets.
/// </summary>
public sealed class LodeBytes : LodeNode
{
	/// <summary>Initializes the value with a copy of the octets.</summary>
	/// <param name="value">The octets.</param>
	public LodeBytes(ReadOnlySpan<byte> value)
		: base(LodeKind.Bytes)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The octets.</value>
	public ReadOnlyMemory<byte> Value { get; }
}
