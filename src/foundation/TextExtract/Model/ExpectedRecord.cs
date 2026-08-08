// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// One expected record of an example: the content expected in each field, in declaration order.
/// </summary>
internal sealed class ExpectedRecord
{
	/// <summary>
	/// Initializes an expected record.
	/// </summary>
	/// <param name="cells">One cell for each field of the template; a field that the <c>expect</c> line does not name is expected empty.</param>
	internal ExpectedRecord(ExpectedCell[] cells)
	{
		Cells = cells;
	}

	/// <summary>
	/// Gets the expected content of each field, in declaration order.
	/// </summary>
	internal ExpectedCell[] Cells { get; }
}
