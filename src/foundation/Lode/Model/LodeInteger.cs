// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Lode.Model;

/// <summary>
/// A whole number of any size.
/// </summary>
/// <param name="value">The number.</param>
public sealed class LodeInteger(BigInteger value) : LodeNode(LodeKind.Integer, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The number.</value>
	public BigInteger Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeInteger)other).Value == Value;
}
