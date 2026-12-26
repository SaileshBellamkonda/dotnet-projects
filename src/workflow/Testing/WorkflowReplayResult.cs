// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>The result of replaying one history.</summary>
/// <param name="Outcome">What the replay showed.</param>
/// <param name="Message">
/// Why the outcome is not <see cref="WorkflowReplayOutcome.Replayed"/>, or <see langword="null"/> when it is. It holds
/// names, ids and states, never inputs, event data or results.
/// </param>
/// <param name="UsedRedactedHistory">
/// Whether values were masked in the history that was replayed. A masked value can send the code down another branch, so
/// a finding over such a history can be false.
/// </param>
public sealed record WorkflowReplayResult(WorkflowReplayOutcome Outcome, string? Message, bool UsedRedactedHistory)
{
	/// <summary>Fails a test when the history did not replay.</summary>
	/// <exception cref="WorkflowReplayException">Thrown when <see cref="Outcome"/> is not <see cref="WorkflowReplayOutcome.Replayed"/>.</exception>
	public void EnsureDeterministic()
	{
		if (Outcome != WorkflowReplayOutcome.Replayed)
		{
			throw new WorkflowReplayException($"{Outcome}: {Message}");
		}
	}
}
