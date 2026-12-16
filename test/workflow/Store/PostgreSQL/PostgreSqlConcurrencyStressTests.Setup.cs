// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	#region Setup

	private async Task<RoundPlan> PrepareRoundAsync(int round, Shape shapes, int terminalCount, CancellationToken cancellationToken)
	{
		List<TerminalSlot> terminals = [];
		if (shapes.HasFlag(Shape.Replaces) || shapes.HasFlag(Shape.StepCompletions))
		{
			for (int index = 0; index < terminalCount; index++)
			{
				terminals.Add(await PrepareTerminalAsync($"r{round}-finished{index}", cancellationToken).ConfigureAwait(false));
			}
		}

		List<ParentSlot> bootstrapParents = await PrepareParentsAsync(shapes.HasFlag(Shape.BootstrapCheckpoints) ? BOOTSTRAP_PARENT_COUNT : 0, $"r{round}-bootstrapper", cancellationToken).ConfigureAwait(false);
		List<ParentSlot> mutualParents = await PrepareParentsAsync(shapes.HasFlag(Shape.MutualCheckpoints) ? MUTUAL_PARENT_COUNT : 0, $"r{round}-mutual", cancellationToken).ConfigureAwait(false);
		List<ParentSlot> eventParents = await PrepareParentsAsync(shapes.HasFlag(Shape.EventCheckpoints) ? 1 : 0, $"r{round}-eventful", cancellationToken).ConfigureAwait(false);

		return new RoundPlan(
			round,
			terminals,
			bootstrapParents,
			mutualParents,
			eventParents.Count == 0 ? null : eventParents[0],
			[.. Enumerable.Range(0, FRESH_ID_COUNT).Select(index => $"r{round}-fresh{index}")],
			[.. Enumerable.Range(0, CHILD_ID_COUNT).Select(index => $"r{round}-child{index}")],
			[.. Enumerable.Range(0, ENTITY_ID_COUNT).Select(index => EntityInstanceId.Format(ENTITY_NAME, $"r{round}-key{index}"))]);
	}

	private async Task<List<ParentSlot>> PrepareParentsAsync(int count, string prefix, CancellationToken cancellationToken)
	{
		List<ParentSlot> parents = [];
		for (int index = 0; index < count; index++)
		{
			string instanceId = $"{prefix}{index}";
			await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(false);
			parents.Add(new ParentSlot(instanceId, await ClaimWorkflowAsync(instanceId, cancellationToken).ConfigureAwait(false)));
		}

		return parents;
	}

	/// <summary>
	/// Makes an instance that has finished as <see cref="WorkflowStatus.Failed"/> with a long history and one scheduled
	/// step that is claimed and still outstanding: what a replacing create and a step completion meet.
	/// </summary>
	private async Task<TerminalSlot> PrepareTerminalAsync(string instanceId, CancellationToken cancellationToken)
	{
		await Store.CreateWorkflowAsync(NewCreateRequest(instanceId, []), cancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimWorkflowAsync(instanceId, cancellationToken).ConfigureAwait(false);

		// The history is what the replace deletes between taking the instance row and deleting the step: the longer it is,
		// the wider the window in which a step completion can take the step row.
		WorkflowHistoryEnvelope[] history = [.. Enumerable.Range(0, HISTORY_EVENTS_PER_TERMINAL_INSTANCE)
			.Select(index => new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = HISTORY_PAYLOAD })];
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(claim, WorkflowStatus.Failed, workflowMessages: [], stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = STEP_SCHEDULED_PAYLOAD }], history),
			cancellationToken).ConfigureAwait(false);

		StepClaim? step = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (step is null || !string.Equals(step.InstanceId, instanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim the step of '{instanceId}' and got '{step?.InstanceId ?? "nothing"}'.");
		}

		return new TerminalSlot(instanceId, step);
	}

	private async Task<WorkflowClaim> ClaimWorkflowAsync(string expectedInstanceId, CancellationToken cancellationToken)
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), cancellationToken).ConfigureAwait(false);
		if (claim is null || !string.Equals(claim.InstanceId, expectedInstanceId, StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"Setup meant to claim '{expectedInstanceId}' and got '{claim?.InstanceId ?? "nothing"}': the hub held an instance it should not.");
		}

		return claim;
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId, IReadOnlyList<WorkflowStatus> dedupeStatuses) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = WORKFLOW_NAME,
		Version = VERSION,
		StartMessagePayload = START_PAYLOAD,
		DedupeStatuses = dedupeStatuses,
	};

	private static WorkflowStoreCheckpoint BuildCheckpoint(
		WorkflowClaim claim,
		WorkflowStatus status,
		IReadOnlyList<WorkflowOutboundMessage> workflowMessages,
		IReadOnlyList<WorkflowOutboundMessage> stepMessages,
		IReadOnlyList<WorkflowHistoryEnvelope> history) => new()
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = history,
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = workflowMessages,
			TimerMessages = [],
			StepMessages = stepMessages,
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = claim.ExecutionId },
				Name = WORKFLOW_NAME,
				Version = VERSION,
				Status = status,
				CreatedTime = claim.ExecutionCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CompletedTime = status == WorkflowStatus.Running ? null : DateTime.UtcNow,
			},
		};

	#endregion
}
