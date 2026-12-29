// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// What became of one start that a schedule asked a store for.
/// </summary>
public enum WorkflowScheduleStartStatus
{
	/// <summary>The instance was created.</summary>
	Created = 0,

	/// <summary>The instance exists and belongs to this schedule, so it counts as started.</summary>
	AlreadyStarted = 1,

	/// <summary>Another instance holds the id, so nothing was started.</summary>
	TakenByAnother = 2,
}
