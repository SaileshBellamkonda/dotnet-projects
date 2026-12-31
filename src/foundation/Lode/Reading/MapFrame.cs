// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// An open map.
/// </summary>
internal sealed class MapFrame : ContainerFrame
{
	/// <summary>Initializes a frame of an empty map.</summary>
	public MapFrame()
		=> Target = Map;

	/// <summary>Gets the map that is read.</summary>
	/// <value>The entries so far.</value>
	public MapBuilder Map { get; } = new();

	/// <summary>Gets or sets the map that receives the value of the current entry.</summary>
	/// <value>Not <see cref="Map"/> after a dotted key, a label or a removal marker.</value>
	public MapBuilder Target { get; set; }

	/// <summary>Gets or sets the key that receives the value of the current entry.</summary>
	/// <value>The last segment of the key path.</value>
	public string Key { get; set; } = string.Empty;

	/// <inheritdoc/>
	public override TokenKind Separator => TokenKind.Semicolon;

	/// <inheritdoc/>
	public override void Add(LodeNode value)
		=> Target.Set(Key, value);

	/// <inheritdoc/>
	public override LodeNode Build(SourcePositions? positions = null)
		=> Map.Build(positions);
}
