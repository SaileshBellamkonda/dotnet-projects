// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The value <see langword="true"/> or <see langword="false"/>.
/// </summary>
/// <param name="value">The truth value.</param>
public sealed class LodeBoolean(bool value) : LodeNode(LodeKind.Boolean, value.GetHashCode())
{
	/// <summary>Gets the content.</summary>
	/// <value>The truth value.</value>
	public bool Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> ((LodeBoolean)other).Value == Value;
}
