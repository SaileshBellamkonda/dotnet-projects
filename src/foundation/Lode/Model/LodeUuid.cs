// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A 128-bit identifier.
/// </summary>
/// <param name="value">The identifier.</param>
public sealed class LodeUuid(Guid value) : LodeNode(LodeKind.Uuid, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The identifier.</value>
	public Guid Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeUuid)other).Value == Value;
}
