// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A string.
/// </summary>
/// <param name="value">The text.</param>
public sealed class LodeString(string value) : LodeNode(LodeKind.String, Hash(value))
{
	/// <summary>Gets the content.</summary>
	/// <value>The text.</value>
	public string Value { get; } = value;

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> string.Equals(((LodeString)other).Value, Value, StringComparison.Ordinal);

	private static int Hash(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		return string.GetHashCode(value, StringComparison.Ordinal);
	}
}
