// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A time of day without offset.
/// </summary>
/// <param name="value">The time.</param>
public sealed class LodeTime(TimeOnly value) : LodeNode(LodeKind.Time, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The time.</value>
	public TimeOnly Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeTime)other).Value == Value;
}
