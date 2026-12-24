// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Checks the definition of a schedule before it is stored.
/// </summary>
internal static class WorkflowScheduleValidator
{
	/// <summary>Refuses a definition that breaks a rule.</summary>
	/// <param name="definition">The definition to check.</param>
	/// <exception cref="ArgumentException">The definition breaks a rule; the message says which.</exception>
	public static void Validate(WorkflowScheduleDefinition definition)
		=> throw new NotImplementedException();
}
