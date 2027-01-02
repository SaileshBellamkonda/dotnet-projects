// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>How an operation reads a list that the service splits into pages.</summary>
public sealed record RestPagingDefinition
{
	/// <summary>Gets how the service splits the list.</summary>
	/// <value>A paging style of the connection pipeline.</value>
	public required PagingStyle Style { get; init; }

	/// <summary>Gets the JMESPath expression that selects the items of a page.</summary>
	/// <value>An expression, or <see langword="null"/> when the body is the list.</value>
	public string? Items { get; init; }

	/// <summary>Gets the JMESPath expression that selects the cursor or the address of the next page.</summary>
	/// <value>Required for <see cref="PagingStyle.Cursor"/> and <see cref="PagingStyle.NextLink"/>.</value>
	public string? Next { get; init; }

	/// <summary>Gets the query parameter that holds the offset, the page number or the cursor.</summary>
	/// <value>Required for <see cref="PagingStyle.Offset"/>, <see cref="PagingStyle.PageNumber"/> and <see cref="PagingStyle.Cursor"/>.</value>
	public string? Parameter { get; init; }

	/// <summary>Gets the number of items of a page.</summary>
	/// <value>From 1 to 1000, or <see langword="null"/> to leave it to the service.</value>
	public int? PageSize { get; init; }

	/// <summary>Gets the most pages to read.</summary>
	/// <value>From 1 to 1000; required.</value>
	public int? MaxPages { get; init; }

	/// <summary>Gets the most items to return.</summary>
	/// <value>From 1 to 100000; required.</value>
	public int? MaxItems { get; init; }
}
