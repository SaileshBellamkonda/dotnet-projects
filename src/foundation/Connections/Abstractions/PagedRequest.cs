// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Describes a paged list to read.</summary>
public sealed record PagedRequest
{
	/// <summary>Gets the path of the first page, relative to the base address of the connection.</summary>
	public required string Path { get; init; }

	/// <summary>Gets the headers that every page is requested with; names compare without case.</summary>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when two names differ in case only.</exception>
	public IReadOnlyDictionary<string, string> Headers
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = new Dictionary<string, string>(value, StringComparer.OrdinalIgnoreCase).AsReadOnly();
		}
	} = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase).AsReadOnly();

	/// <summary>Gets how the service splits the list.</summary>
	public required PagingStyle Style { get; init; }

	/// <summary>Gets the expression that selects the items in the body of a page.</summary>
	public string? ItemsExpression { get; init; }

	/// <summary>Gets the expression that selects the cursor or the address of the next page in the body.</summary>
	public string? NextExpression { get; init; }

	/// <summary>Gets the name of the query parameter that holds the offset, the page number or the cursor.</summary>
	public string? ParameterName { get; init; }

	/// <summary>Gets the number of items of a page, or <see langword="null"/> to leave it to the service.</summary>
	public int? PageSize { get; init; }

	/// <summary>Gets the largest number of pages to read, or <see langword="null"/> for the limit of the pager.</summary>
	public int? MaxPages { get; init; }

	/// <summary>Gets the largest number of items to return, or <see langword="null"/> for the limit of the pager.</summary>
	public int? MaxItems { get; init; }

	/// <summary>Gets the largest number of bytes to read over all pages, or <see langword="null"/> for the limit of the pager.</summary>
	public long? MaxTotalBytes { get; init; }
}
