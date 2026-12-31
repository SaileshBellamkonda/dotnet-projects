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
		: base(LodeKind.Bytes, Hash(value))
	{
		Value = value.ToArray();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The octets.</value>
	public ReadOnlyMemory<byte> Value { get; }

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeBytes)other).Value.Span.SequenceEqual(Value.Span);

	private static int Hash(ReadOnlySpan<byte> value)
	{
		HashCode hash = default;
		hash.AddBytes(value);
		return hash.ToHashCode();
	}
}
