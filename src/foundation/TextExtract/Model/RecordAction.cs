// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// The record action of a rule: what happens to the pending record when the rule fires.
/// </summary>
internal enum RecordAction
{
	/// <summary>
	/// The rule has no record action.
	/// </summary>
	None = 0,

	/// <summary>
	/// <c>emit</c>: close the pending record, add it to the output if it qualifies, then clear the non-carried cells.
	/// </summary>
	Emit = 1,

	/// <summary>
	/// <c>reset</c>: clear the non-carried cells without emitting.
	/// </summary>
	Reset = 2,

	/// <summary>
	/// <c>reset-all</c>: clear every cell, carried ones included.
	/// </summary>
	ResetAll = 3,
}
