// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Model;

/// <summary>
/// A map that has entries without keys.
/// </summary>
/// <param name="map">The keys and their values.</param>
/// <param name="declarations">The entries without keys, each after the number of keys that precede it.</param>
/// <param name="keyPositions">Where each key stands, in the order of the keys.</param>
internal sealed class LodeScope(LodeMap map, IReadOnlyList<(int Keys, LodeDeferred Entry)> declarations, IReadOnlyList<TextPosition> keyPositions)
	: LodeDeferred(default(TextPosition), 1)
{
	/// <summary>Gets where each key stands.</summary>
	/// <value>In the order of the keys.</value>
	public IReadOnlyList<TextPosition> KeyPositions { get; } = keyPositions;

	/// <summary>Gets the keys and their values.</summary>
	/// <value>The written keys, without what a spread adds.</value>
	public LodeMap Map { get; } = map;

	/// <summary>Gets the entries without keys.</summary>
	/// <value>In the order of the document.</value>
	public IReadOnlyList<(int Keys, LodeDeferred Entry)> Declarations { get; } = declarations;
}
