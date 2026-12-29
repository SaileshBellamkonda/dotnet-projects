// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>Handles one message of a subscription once, without retrying.</summary>
public interface IWorkflowTriggerDispatcher
{
	/// <summary>Turns a message into a workflow start or an event, or says why it does not.</summary>
	/// <param name="subscription">The name the subscription was registered under.</param>
	/// <param name="message">The message as received.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome.</returns>
	Task<WorkflowTriggerResult> DispatchAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default);
}
