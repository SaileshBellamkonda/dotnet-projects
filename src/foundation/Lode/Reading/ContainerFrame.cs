// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// An open map or list.
/// </summary>
internal abstract class ContainerFrame : Frame
{
	/// <summary>Gets the token that ends the container.</summary>
	/// <value><see cref="TokenKind.EndOfInput"/> for the entries of the root.</value>
	public required TokenKind Closer { get; init; }

	/// <summary>Gets the token that separates the entries or elements.</summary>
	/// <value>A semicolon for a map and a comma for a list.</value>
	public abstract TokenKind Separator { get; }

	/// <summary>Gets or sets where the container starts.</summary>
	/// <value>The position of its opening token, or of the first entry of the root.</value>
	public TextPosition Start { get; set; }

	/// <summary>Takes a value that was read.</summary>
	/// <param name="value">The value.</param>
	public abstract void Add(LodeNode value);

	/// <summary>Makes the value of the container.</summary>
	/// <param name="positions">Receives the positions of keys, or <see langword="null"/>.</param>
	/// <returns>The value.</returns>
	public abstract LodeNode Build(SourcePositions? positions = null);
}
