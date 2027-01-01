// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// An open list.
/// </summary>
internal sealed class ListFrame : ContainerFrame
{
	private readonly List<LodeNode> _items = [];

	/// <inheritdoc/>
	public override TokenKind Separator => TokenKind.Comma;

	/// <inheritdoc/>
	public override void Add(LodeNode value)
		=> _items.Add(value);

	/// <inheritdoc/>
	public override LodeNode Build(SourcePositions? positions = null)
		=> new LodeList(_items);
}
