// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo.Models;

/// <summary>
/// Holds metadata for a single field returned by the <c>RFC_READ_TABLE</c> <c>FIELDS</c> table parameter.
/// </summary>
/// <remarks>
/// <para>
/// Instances are populated from the RFC response and used to calculate byte offsets for fixed-width
/// string parsing when reading SAP transparent table data via <c>RFC_READ_TABLE</c>.
/// </para>
/// </remarks>
internal sealed record SapDbFieldInfo
{
	/// <summary>Gets or sets the SAP field name (uppercase).</summary>
	/// <value>A non-null string identifying the field within its containing SAP table.</value>
	public required string Name { get; set; }

	/// <summary>Gets or sets the zero-based character offset of this field within a <c>DATA</c> row string.</summary>
	/// <value>A non-negative integer representing the starting character position.</value>
	public int OffSet { get; set; }

	/// <summary>Gets or sets the character length of this field within a <c>DATA</c> row string.</summary>
	/// <value>A positive integer representing the number of characters occupied by this field.</value>
	public int Length { get; set; }

	/// <summary>Gets or sets the ABAP short type code for this field (e.g. <c>C</c>, <c>N</c>, <c>D</c>, <c>P</c>).</summary>
	/// <value>A non-null, single-character or short string representing the ABAP data type.</value>
	public required string ShortType { get; set; }

	/// <summary>Gets or sets the human-readable field description text.</summary>
	/// <value>A non-null string containing the SAP field label or description.</value>
	public required string Text { get; set; }
}
