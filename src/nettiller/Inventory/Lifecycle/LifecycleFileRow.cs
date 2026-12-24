// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// One row of a lifecycle file as its text states it, before the values are checked.
/// </summary>
internal sealed record LifecycleFileRow
{
	/// <summary>The names of the members and columns, in the order <see cref="FromCells"/> takes their values.</summary>
	internal static readonly IReadOnlyList<string> Members =
		["manufacturer", "model", "partNumber", "endOfSale", "endOfSoftwareMaintenance", "endOfSecurityUpdates", "endOfSupport", "reference"];

	/// <summary>Gets the manufacturer.</summary>
	public string? Manufacturer { get; init; }

	/// <summary>Gets the model.</summary>
	public string? Model { get; init; }

	/// <summary>Gets the part number.</summary>
	public string? PartNumber { get; init; }

	/// <summary>Gets the end of sale.</summary>
	public string? EndOfSale { get; init; }

	/// <summary>Gets the end of software maintenance.</summary>
	public string? EndOfSoftwareMaintenance { get; init; }

	/// <summary>Gets the end of security updates.</summary>
	public string? EndOfSecurityUpdates { get; init; }

	/// <summary>Gets the end of support.</summary>
	public string? EndOfSupport { get; init; }

	/// <summary>Gets the reference of the notice.</summary>
	public string? Reference { get; init; }

	/// <summary>Creates a row from the values of its members.</summary>
	/// <param name="cells">One value per item of <see cref="Members"/>, in that order.</param>
	/// <returns>The row.</returns>
	internal static LifecycleFileRow FromCells(string?[] cells) => new()
	{
		Manufacturer = cells[0],
		Model = cells[1],
		PartNumber = cells[2],
		EndOfSale = cells[3],
		EndOfSoftwareMaintenance = cells[4],
		EndOfSecurityUpdates = cells[5],
		EndOfSupport = cells[6],
		Reference = cells[7],
	};
}
