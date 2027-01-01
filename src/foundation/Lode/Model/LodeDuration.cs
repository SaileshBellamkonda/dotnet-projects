// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A signed length of time in ticks of 100 nanoseconds.
/// </summary>
/// <param name="value">The length.</param>
public sealed class LodeDuration(TimeSpan value) : LodeNode(LodeKind.Duration, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The length.</value>
	public TimeSpan Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeDuration)other).Value == Value;
}
