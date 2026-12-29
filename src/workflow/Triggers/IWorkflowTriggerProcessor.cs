// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>What a broker consumer calls: it repeats a dispatch until the message can be acknowledged or dead lettered.</summary>
public interface IWorkflowTriggerProcessor
{
	/// <summary>Handles a message, repeating an unavailable or failed dispatch with growing delays.</summary>
	/// <param name="subscription">The name the subscription was registered under.</param>
	/// <param name="message">The message as received.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns a settled outcome: never <see cref="WorkflowTriggerOutcome.Unavailable"/>
	/// or <see cref="WorkflowTriggerOutcome.Failed"/>. A cancelled call leaves the message unacknowledged.
	/// </returns>
	Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default);

	/// <summary>Waits while a message of the subscription is held, so that a receive loop takes no new ones.</summary>
	/// <param name="subscription">The name the subscription was registered under.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when no message of the subscription is held.</returns>
	Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default);
}
