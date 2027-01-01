// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A calendar date.
/// </summary>
/// <param name="value">The date.</param>
public sealed class LodeDate(DateOnly value) : LodeNode(LodeKind.Date, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The date.</value>
	public DateOnly Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeDate)other).Value == Value;
}
