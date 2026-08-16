// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="WorkflowSnapshot.PendingEvents"/>: that a store gives back what each checkpoint published, keeps
/// "none awaited" apart from "not known", and reports none for an execution another has superseded.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	private static readonly string[] _awaitedEvents = ["approve", "reject"];

	/// <summary>Each checkpoint replaces what the one before published: names, then none, then nothing known.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_PendingEvents_AreReadBackAsPublished_NoneApartFromUnknown()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		Assert.Null((await ReadCurrentStateAsync(instanceId).ConfigureAwait(false)).PendingEvents);

		await PublishPendingEventsAsync(instanceId, executionId, executionCreatedAt, _awaitedEvents).ConfigureAwait(false);
		Assert.Equal(_awaitedEvents, (await ReadCurrentStateAsync(instanceId).ConfigureAwait(false)).PendingEvents);
		IReadOnlyList<WorkflowSnapshot> executions = await Store.GetAllExecutionStatesAsync(instanceId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(_awaitedEvents, Assert.Single(executions).PendingEvents);

		await PublishPendingEventsAsync(instanceId, executionId, executionCreatedAt, []).ConfigureAwait(false);
		IReadOnlyList<string>? none = (await ReadCurrentStateAsync(instanceId).ConfigureAwait(false)).PendingEvents;
		Assert.NotNull(none);
		Assert.Empty(none);

		await PublishPendingEventsAsync(instanceId, executionId, executionCreatedAt, pendingEvents: null).ConfigureAwait(false);
		Assert.Null((await ReadCurrentStateAsync(instanceId).ConfigureAwait(false)).PendingEvents);
	}

	/// <summary>A checkpoint that continues from an execution leaves that one waiting for nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ContinueAsNew_LeavesTheSupersededExecutionWaitingForNothing()
	{
		(string instanceId, string oldExecutionId, DateTime oldExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		await PublishPendingEventsAsync(instanceId, oldExecutionId, oldExecutionCreatedAt, _awaitedEvents).ConfigureAwait(false);

		string newExecutionId = Guid.NewGuid().ToString("N");
		await PublishPendingEventsAsync(
			instanceId,
			newExecutionId,
			DateTime.UtcNow,
			_awaitedEvents,
			new PriorWorkflowExecution { ExecutionId = oldExecutionId, ExecutionCreatedAt = oldExecutionCreatedAt }).ConfigureAwait(false);

		IReadOnlyList<WorkflowSnapshot> executions = await Store.GetAllExecutionStatesAsync(instanceId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(_awaitedEvents, executions.Single(execution => execution.Instance.ExecutionId == newExecutionId).PendingEvents);
		IReadOnlyList<string>? superseded = executions.Single(execution => execution.Instance.ExecutionId == oldExecutionId).PendingEvents;
		Assert.NotNull(superseded);
		Assert.Empty(superseded);
	}

	/// <summary>
	/// Claims the instance and checkpoints it with <paramref name="pendingEvents"/>, sending it a message of its own so
	/// that it can be claimed again.
	/// </summary>
	private async Task PublishPendingEventsAsync(
		string instanceId,
		string executionId,
		DateTime executionCreatedAt,
		IReadOnlyList<string>? pendingEvents,
		PriorWorkflowExecution? continuedFrom = null)
	{
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			continuedFrom: continuedFrom);

		await Store.CheckpointWorkflowAsync(
			checkpoint with { State = checkpoint.State! with { PendingEvents = pendingEvents } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the instance's current execution.</summary>
	private async Task<WorkflowSnapshot> ReadCurrentStateAsync(string instanceId)
	{
		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, executionId: null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		return state;
	}
}
