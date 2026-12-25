// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Connections;

/// <summary>The items that a paged read returned.</summary>
public sealed record PagedResult
{
	/// <summary>Gets the items of all pages read.</summary>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	public required IReadOnlyList<JsonElement> Items
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = Array.AsReadOnly<JsonElement>([.. value]);
		}
	}

	/// <summary>Gets a value indicating whether a limit stopped the reading, so that the list can be longer.</summary>
	public bool Truncated { get; init; }

	/// <summary>Gets the number of pages read.</summary>
	public int Pages { get; init; }
}
