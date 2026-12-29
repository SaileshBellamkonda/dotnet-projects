// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// What became of one start that was asked for outside the rounds of the scheduler.
/// </summary>
public sealed record WorkflowScheduleStartResult
{
	/// <summary>Gets the instance id of the start.</summary>
	/// <value>The id that the instance has, or would have had when another one holds it.</value>
	public required string InstanceId { get; init; }

	/// <summary>Gets what became of the start.</summary>
	/// <value>Whether the instance was created, already existed for the schedule, or the id is held by another instance.</value>
	public required WorkflowScheduleStartStatus Status { get; init; }
}
