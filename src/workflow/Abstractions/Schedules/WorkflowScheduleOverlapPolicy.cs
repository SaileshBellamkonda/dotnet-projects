// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// What a schedule does when a start is due while an instance that it started is still running.
/// </summary>
public enum WorkflowScheduleOverlapPolicy
{
	/// <summary>Starts nothing and counts the due time as skipped.</summary>
	Skip = 0,

	/// <summary>Keeps the latest due time and starts it when nothing runs any more.</summary>
	BufferOne = 1,

	/// <summary>Starts, whatever is running.</summary>
	AllowAll = 2,

	/// <summary>Terminates each running instance and starts. Termination runs no compensation.</summary>
	TerminateRunning = 3,
}
