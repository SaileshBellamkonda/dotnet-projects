// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A decimal number that keeps its digits, trailing zeros included, such as <c>19.90</c>.
/// </summary>
/// <param name="text">The number as text; it is normalized.</param>
/// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is no decimal number.</exception>
public sealed class LodeNumber(string text) : LodeNode(LodeKind.Number, Hash(text))
{
	/// <summary>Gets the content.</summary>
	/// <value>The number as text; it is normalized.</value>
	public string Text { get; } = Normalize(text);

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> string.Equals(((LodeNumber)other).Text, Text, StringComparison.Ordinal);

	private static int Hash(string text)
		=> string.GetHashCode(Normalize(text), StringComparison.Ordinal);

	private static string Normalize(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return StandardTags.TryNormalizeNumber(text, out string? normalized)
			? normalized
			: throw new ArgumentException("The text is no decimal number.", nameof(text));
	}
}
