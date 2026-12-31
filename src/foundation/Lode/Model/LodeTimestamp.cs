// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A date and a time of day with a UTC offset.
/// </summary>
/// <param name="value">The instant and its offset.</param>
public sealed class LodeTimestamp(DateTimeOffset value) : LodeNode(LodeKind.Timestamp, HashCode.Combine(value.Ticks, value.Offset))
{
	/// <summary>Gets the content.</summary>
	/// <value>The instant and its offset.</value>
	public DateTimeOffset Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeTimestamp)other).Value.EqualsExact(Value);
}
