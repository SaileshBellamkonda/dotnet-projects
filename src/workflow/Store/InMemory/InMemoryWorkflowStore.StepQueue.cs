// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>Reads of the step queue.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowStepQueueStore
{
	/// <inheritdoc />
	/// <remarks>The entries are in the order the steps were scheduled.</remarks>
	public async Task<IReadOnlyList<WorkflowStepQueueEntry>?> GetStepQueueAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await ExecuteAsync<IReadOnlyList<WorkflowStepQueueEntry>>((hub, now) =>
			[.. hub.StepMessages.Values
				.Where(step => step.InstanceId == instanceId)
				.OrderBy(step => step.Sequence)
				.Select(step => new WorkflowStepQueueEntry
				{
					ExecutionId = step.ExecutionId,
					IsRunning = step.IsClaimed && step.LockedUntil > now,
					Payload = step.Payload,
					IsWaiting = step.IsWaiting,
					LimitName = step.LimitName,
					FairnessKey = step.FairnessKey,
				})], cancellationToken).ConfigureAwait(false);
	}
}
