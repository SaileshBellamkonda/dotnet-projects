// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	// Enough messages that a store which orders them by anything but the call returns this order by chance
	// once in tens of thousands of runs.
	private const int ORDERED_MESSAGE_COUNT = 8;

	/// <summary>The messages of one send call must be claimed in the order the call listed them.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_SeveralMessagesInOneCall_AreClaimedInTheOrderSent()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim first = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, first.LockToken,
			consumedMessageIds: [.. first.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);
		List<WorkflowOutboundMessage> messages = BuildOrderedMessages(instanceId);

		await Store.SendMessagesAsync(messages, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(messages.Select(m => m.Payload), claim.Messages.Select(m => m.Payload));
	}

	/// <summary>The messages of one checkpoint must be claimed in the order the checkpoint listed them.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_SeveralMessagesInOneCheckpoint_AreClaimedInTheOrderListed()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim first = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		List<WorkflowOutboundMessage> messages = BuildOrderedMessages(instanceId);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, first.LockToken,
			consumedMessageIds: [.. first.Messages.Select(m => m.MessageId)],
			workflowMessages: messages), TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(messages.Select(m => m.Payload), claim.Messages.Select(m => m.Payload));
	}

	private static List<WorkflowOutboundMessage> BuildOrderedMessages(string instanceId) =>
		[.. Enumerable.Range(1, ORDERED_MESSAGE_COUNT).Select(index => new WorkflowOutboundMessage
		{
			TargetInstanceId = instanceId,
			Payload = $$"""{"eventType":"EventRaised","position":{{index}}}""",
		})];
}
