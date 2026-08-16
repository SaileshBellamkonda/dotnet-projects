// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	private static readonly TimeSpan _timerDelay = TimeSpan.FromSeconds(2);

	/// <summary>
	/// A timer message checkpointed with a future <c>AvailableAt</c> must stay unclaimable until that time
	/// arrives, then become claimable carrying the fired timer's payload.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithATimerMessage_IsNotClaimableUntilItsAvailableAtArrives()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		DateTime availableAt = DateTime.UtcNow + _timerDelay;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			timerMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"TimerFired"}""", AvailableAt = availableAt }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(_timerDelay + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? firedClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(firedClaim);
		Assert.Equal(instanceId, firedClaim.InstanceId);
		Assert.Contains(firedClaim.Messages, m => m.Payload.Contains("TimerFired", StringComparison.Ordinal));
	}

	/// <summary>
	/// The same delayed-visibility guarantee for a message sent directly via <c>SendMessagesAsync</c> (rather
	/// than checkpointed as a timer): an idle instance stays unclaimable until the message's future
	/// <c>AvailableAt</c> arrives.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_WithAFutureAvailableAt_IsNotClaimableUntilItsAvailableAtArrives()
	{
		// Idle the instance first (empty inbox, lease released) so the "not claimable" assertions below test the
		// delayed message's own visibility, not merely that the instance is still under an active lease.
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim startClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, startClaim.LockToken,
			consumedMessageIds: [.. startClaim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		DateTime availableAt = DateTime.UtcNow + _timerDelay;
		await Store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""", AvailableAt = availableAt }], TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(_timerDelay + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? delayedClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(delayedClaim);
		Assert.Equal(instanceId, delayedClaim.InstanceId);
	}

	/// <summary>
	/// A delayed timer message and an immediately-visible message checkpointed together must not make the
	/// instance wait for the timer: the immediate message makes it claimable right away, and the claim carries
	/// that message's payload.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithATimerAndAnImmediateMessage_TheImmediateMessageMakesItClaimableRightAway()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			timerMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"TimerFired"}""", AvailableAt = DateTime.UtcNow + _timerDelay }],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? immediateClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(immediateClaim);
		Assert.Equal(instanceId, immediateClaim.InstanceId);
		Assert.Contains(immediateClaim.Messages, m => m.Payload.Contains("EventRaised", StringComparison.Ordinal));
	}
}
