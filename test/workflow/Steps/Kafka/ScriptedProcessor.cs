// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>A processor that keeps each message in its dispatch until the test settles it, as the real one does while a store is away.</summary>
internal sealed class ScriptedProcessor : IWorkflowTriggerProcessor
{
	private readonly ConcurrentDictionary<string, TaskCompletionSource<WorkflowTriggerResult>> _pending = new(StringComparer.Ordinal);

	/// <summary>Gets the messages in the order in which their dispatch started.</summary>
	public ConcurrentQueue<WorkflowTriggerMessage> Received { get; } = new();

	public Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		TaskCompletionSource<WorkflowTriggerResult> settle = Pending(message.MessageId!);
		Received.Enqueue(message);
		return settle.Task.WaitAsync(cancellationToken);
	}

	/// <summary>Gets or sets what ends the hold; <see langword="null"/> when nothing is held.</summary>
	public TaskCompletionSource? Hold { get; set; }

	public Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default)
		=> Hold?.Task.WaitAsync(cancellationToken) ?? Task.CompletedTask;

	/// <summary>Ends the dispatch of a message.</summary>
	public void Settle(string messageId, WorkflowTriggerOutcome outcome = WorkflowTriggerOutcome.Accepted)
	{
		_ = Pending(messageId).TrySetResult(new WorkflowTriggerResult(outcome, outcome == WorkflowTriggerOutcome.Rejected ? "invalid-body" : null));
		// The next delivery of the message waits again
		_ = _pending.TryRemove(messageId, out _);
	}

	/// <summary>Makes the dispatch of a message throw.</summary>
	public void Fail(string messageId, Exception failure)
	{
		_ = Pending(messageId).TrySetException(failure);
		_ = _pending.TryRemove(messageId, out _);
	}

	private TaskCompletionSource<WorkflowTriggerResult> Pending(string messageId)
		=> _pending.GetOrAdd(messageId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
}
