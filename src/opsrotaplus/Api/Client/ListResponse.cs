// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// One page of a list.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record ListResponse<T>
{
	/// <summary>Gets the items of the page.</summary>
	/// <value>The items, in a stable order.</value>
	public required IReadOnlyList<T> Items { get; init; }

	/// <summary>Gets how many items the whole list has.</summary>
	/// <value>The number of items before <c>skip</c> and <c>take</c> were applied.</value>
	public required int TotalCount { get; init; }
}
