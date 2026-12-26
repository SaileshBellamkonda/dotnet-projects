// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>What replaying a history against the current code of a workflow showed.</summary>
public enum WorkflowReplayOutcome
{
	/// <summary>The code asks for the same work as the history records, and ends as it does.</summary>
	Replayed,

	/// <summary>The code and the history disagree, so running instances with such a history would fail.</summary>
	NonDeterministic,

	/// <summary>No workflow of the name and version the history records is registered.</summary>
	UnknownWorkflow,

	/// <summary>The history could not be read, so nothing was replayed.</summary>
	Unreadable,
}
