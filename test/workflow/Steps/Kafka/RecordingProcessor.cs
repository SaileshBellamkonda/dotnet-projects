// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>A processor that accepts every message after a moment, so that a consumer fills up and empties again.</summary>
internal sealed class RecordingProcessor : IWorkflowTriggerProcessor
{
	/// <summary>Gets the ids of the messages that were dispatched.</summary>
	public ConcurrentDictionary<string, bool> Ids { get; } = new(StringComparer.Ordinal);

	public async Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		await Task.Delay(2, cancellationToken).ConfigureAwait(false);
		Ids[message.MessageId!] = true;
		return new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted, null);
	}

	public Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
