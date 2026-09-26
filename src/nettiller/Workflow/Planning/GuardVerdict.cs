// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Represents the decision a configuration guard reaches from a command's output.
/// </summary>
internal enum GuardVerdict
{
	/// <summary>Neither the skip nor the require condition applies; the change may be applied.</summary>
	Proceed = 0,

	/// <summary>The skip pattern matched, so the change is already in place.</summary>
	AlreadyApplied = 1,

	/// <summary>The require pattern did not match (or could not be evaluated), so the change must not be applied.</summary>
	PreconditionFailed = 2,
}
