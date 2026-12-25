// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// One page of a collection, as <see cref="InventoryRestReader"/> gives it to the caller that says how the next one is asked for.
/// </summary>
public sealed class InventoryRestPage
{
	internal InventoryRestPage(JsonElement root, IReadOnlyList<JsonElement> items, string? nextLinkQuery)
	{
		Root = root;
		Items = items;
		NextLinkQuery = nextLinkQuery;
	}

	/// <summary>Gets the whole answer, for members such as <c>count</c>.</summary>
	/// <value>A JSON object.</value>
	public JsonElement Root { get; }

	/// <summary>Gets the items of this page, in the order of the answer.</summary>
	/// <value>The elements of the <c>results</c> array. An item can be of any JSON kind.</value>
	public IReadOnlyList<JsonElement> Items { get; }

	/// <summary>Gets the query of the <c>next</c> link of the answer.</summary>
	/// <value>
	/// The query without its question mark, never empty, or <see langword="null"/> when the answer names no next page. Nothing else of the link is kept, so a link can never
	/// send a request to another address or path.
	/// </value>
	public string? NextLinkQuery { get; }
}
