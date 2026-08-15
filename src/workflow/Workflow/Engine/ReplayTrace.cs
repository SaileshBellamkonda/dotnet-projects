// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>What a replay run only to examine a history reports about it.</summary>
internal sealed class ReplayTrace
{
	/// <summary>Gets, by task id, the history event replay was applying when the workflow took the id.</summary>
	public Dictionary<int, WorkflowEvent> TaskCauses { get; } = [];

	/// <summary>Gets or sets whether the workflow body was replayed at all.</summary>
	public bool Replayed { get; set; }

	/// <summary>Gets or sets whether the history records something the workflow did not ask for.</summary>
	public bool Diverged { get; set; }
}
