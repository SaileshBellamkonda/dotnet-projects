// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// The flow action of a rule: how reading continues after the rule fires.
/// </summary>
internal enum FlowAction
{
	/// <summary>
	/// The rule has no flow action; the line is consumed.
	/// </summary>
	None = 0,

	/// <summary>
	/// <c>fall-through</c>: offer the same line to the next rule of the state.
	/// </summary>
	FallThrough = 1,

	/// <summary>
	/// <c>goto</c>: make another state current for the next line.
	/// </summary>
	Goto = 2,

	/// <summary>
	/// <c>stop</c>: stop reading and drop the pending record.
	/// </summary>
	Stop = 3,

	/// <summary>
	/// <c>finish</c>: stop reading and perform the end-of-input handling.
	/// </summary>
	Finish = 4,

	/// <summary>
	/// <c>abort</c>: fail the extraction.
	/// </summary>
	Abort = 5,
}
