// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// An infinity or not-a-number.
/// </summary>
/// <param name="value">The value.</param>
/// <exception cref="ArgumentException">Thrown when <paramref name="value"/> is finite.</exception>
public sealed class LodeFloat(double value) : LodeNode(LodeKind.Float, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The value.</value>
	public double Value { get; } = double.IsFinite(value) ? throw new ArgumentException("A Float is an infinity or not-a-number.", nameof(value)) : value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeFloat)other).Value.Equals(Value);
}
