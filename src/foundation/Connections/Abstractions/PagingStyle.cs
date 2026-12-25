// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>How a service splits a list into pages.</summary>
public enum PagingStyle
{
	/// <summary>A query parameter holds the number of items to skip.</summary>
	Offset,

	/// <summary>A query parameter holds the number of the page.</summary>
	PageNumber,

	/// <summary>A page holds a cursor that the next request sends as a query parameter.</summary>
	Cursor,

	/// <summary>The <c>Link</c> response header holds the address of the next page.</summary>
	LinkHeader,

	/// <summary>The body of a page holds the address of the next page.</summary>
	NextLink,
}
