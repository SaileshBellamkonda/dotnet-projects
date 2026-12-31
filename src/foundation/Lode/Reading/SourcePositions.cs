// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Where the values and the keys of a document stand, by reference.
/// </summary>
internal sealed class SourcePositions
{
	/// <summary>Gets where each value starts.</summary>
	/// <value>By reference.</value>
	public Dictionary<LodeNode, TextPosition> Values { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets where each key of a map starts.</summary>
	/// <value>By map, in the order of its entries.</value>
	public Dictionary<LodeNode, TextPosition[]> Keys { get; } = new(ReferenceEqualityComparer.Instance);
}
