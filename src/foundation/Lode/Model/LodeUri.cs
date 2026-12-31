// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// A URI reference, kept as its text.
/// </summary>
/// <param name="text">The text.</param>
/// <exception cref="ArgumentException">Thrown when <paramref name="text"/> is no URI reference.</exception>
public sealed class LodeUri(string text) : LodeNode(LodeKind.Uri, Hash(text))
{
	/// <summary>Gets the content.</summary>
	/// <value>The text.</value>
	public string Text { get; } = StandardTags.IsUriReference(text) ? text : throw new ArgumentException("The text is no URI reference.", nameof(text));

	/// <inheritdoc/>
	private protected override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> string.Equals(((LodeUri)other).Text, Text, StringComparison.Ordinal);

	private static int Hash(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return string.GetHashCode(text, StringComparison.Ordinal);
	}
}
