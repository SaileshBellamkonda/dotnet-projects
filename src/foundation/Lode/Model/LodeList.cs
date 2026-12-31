// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// Ordered values.
/// </summary>
public sealed class LodeList : LodeNode
{
	/// <summary>Initializes the value.</summary>
	/// <param name="items">The elements.</param>
	public LodeList(IReadOnlyList<LodeNode> items)
		: base(LodeKind.List)
	{
		throw new NotImplementedException();
	}

	/// <summary>Gets the content.</summary>
	/// <value>The elements.</value>
	public IReadOnlyList<LodeNode> Items { get; }
}
