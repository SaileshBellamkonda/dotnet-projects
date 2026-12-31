// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The level a ready step waits in. A claim takes a higher level first, but every level with work is served.
/// </summary>
/// <remarks>Workflow code sets it, so a tenant cannot raise it. The numbers are what stores keep.</remarks>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Stores keep these numbers and a claim orders by them; a zero member would be a level that no step has.")]
public enum WorkflowStepPriority
{
	/// <summary>Ahead of the others.</summary>
	High = 1,

	/// <summary>The level of a step that names none.</summary>
	Normal = 2,

	/// <summary>Behind the others.</summary>
	Low = 3,
}
