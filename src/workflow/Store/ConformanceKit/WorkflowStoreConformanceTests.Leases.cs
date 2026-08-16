// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Proves renewing a claimed workflow's lock extends its expiry strictly beyond the original lease.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowLockAsync_ExtendsTheLeaseBeyondItsOriginalExpiry()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		DateTime renewedUntil = await Store.RenewWorkflowLockAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(renewedUntil > claim.LockedUntil);
	}

	/// <summary>
	/// Proves renewing a workflow lock with a lock token that does not match the current claim throws
	/// <see cref="LeaseLostException"/> rather than silently succeeding or extending the wrong owner's lease.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowLockAsync_WithStaleLockToken_ThrowsLeaseLost()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => Store.RenewWorkflowLockAsync(instanceId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken)).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves renewing a claimed step's lock extends its expiry strictly beyond the original lease, the
	/// step-level counterpart of the workflow lock's renewal guarantee above.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewStepLockAsync_ExtendsTheLeaseBeyondItsOriginalExpiry()
	{
		StepClaim claim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		DateTime renewedUntil = await Store.RenewStepLockAsync(claim.MessageId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.True(renewedUntil > claim.LockedUntil);
	}

	/// <summary>
	/// Proves renewing a step lock with a stale lock token throws <see cref="LeaseLostException"/>, the
	/// step-level counterpart of the workflow lock's fencing check.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewStepLockAsync_WithStaleLockToken_ThrowsLeaseLost()
	{
		StepClaim claim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => Store.RenewStepLockAsync(claim.MessageId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken)).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves abandoning a workflow claim makes the instance immediately reclaimable by another worker, with a
	/// fresh lock token distinct from the abandoning claim's own.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_MakesTheInstanceImmediatelyReclaimable()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? reclaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(reclaim);
		Assert.Equal(instanceId, reclaim.InstanceId);
		Assert.NotEqual(claim.LockToken, reclaim.LockToken);
	}

	/// <summary>
	/// Proves abandoning a workflow claim with a stale lock token is a silent no-op rather than an exception —
	/// required because abandon is itself called from error paths, where throwing on a fencing mismatch would
	/// mask the original failure.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_WithStaleLockToken_NeverThrows()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		// AbandonWorkflowAsync is itself called from error paths, so a fencing mismatch is a silent no-op,
		// never an exception — asserting only that this doesn't throw.
		await Store.AbandonWorkflowAsync(instanceId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves releasing a workflow claim makes the instance immediately reclaimable by another worker.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReleaseWorkflowAsync_MakesTheInstanceImmediatelyReclaimable()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.ReleaseWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? reclaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(reclaim);
		Assert.Equal(instanceId, reclaim.InstanceId);
	}

	/// <summary>
	/// Proves releasing a workflow claim with a stale lock token never throws, matching abandon's
	/// fencing-mismatch tolerance above.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReleaseWorkflowAsync_WithStaleLockToken_NeverThrows()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.ReleaseWorkflowAsync(instanceId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves abandoning a step claim makes its message immediately reclaimable by another worker, with a fresh
	/// lock token distinct from the abandoning claim's own.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonStepAsync_MakesTheMessageImmediatelyReclaimable()
	{
		StepClaim claim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim? reclaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(reclaim);
		Assert.Equal(claim.MessageId, reclaim.MessageId);
		Assert.NotEqual(claim.LockToken, reclaim.LockToken);
	}

	/// <summary>
	/// Proves abandoning a step claim with a stale lock token is a silent no-op, the step-level counterpart of
	/// the workflow abandon's fencing-mismatch tolerance.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonStepAsync_WithStaleLockToken_NeverThrows()
	{
		StepClaim claim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		await Store.AbandonStepAsync(claim.MessageId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves the full lease-expiry lifecycle: a claimed instance is unclaimable by anyone else while its lease
	/// holds, becomes reclaimable with a fresh lock token once the lease genuinely expires, and the original
	/// claim's now-stale lock token is rejected with <see cref="LeaseLostException"/> if it is later used to
	/// checkpoint.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_AfterLeaseExpiry_IsReclaimableWithAFreshLockToken()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim originalClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// Still within the lease: unclaimable by anyone else, including the same worker asking again.
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? expiredReclaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(expiredReclaim);
		Assert.Equal(instanceId, expiredReclaim.InstanceId);
		Assert.NotEqual(originalClaim.LockToken, expiredReclaim.LockToken);

		// The original worker's fencing token is now invalid — a stale checkpoint attempt must be rejected, not
		// silently accepted alongside the new owner's work.
		await Assert.ThrowsAsync<LeaseLostException>(() => Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, expiredReclaim.ExecutionId, expiredReclaim.ExecutionCreatedAt, originalClaim.LockToken,
			consumedMessageIds: [.. originalClaim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken)).ConfigureAwait(false);
	}

	/// <summary>
	/// Proves a message delivered to an instance mid-turn, while its lease is still held, does not make the
	/// instance claimable by a second worker — the claim-ordering recompute a new message triggers must not
	/// override an active lease — and confirms the message itself is not lost, only deferred until the original
	/// worker abandons or its lease genuinely expires.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_WhenAMessageArrivesForAnInstanceStillWithinItsLease_RemainsUnclaimable()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, LeaseDuration, TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// Deliver a message to the SAME instance while it's still claimed and mid-turn — an external event, or a
		// sibling/child workflow's result, are the common real-world triggers. This is exactly the scenario
		// that recomputes the instance's claim-ordering column back to "now", independent of its lease.
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		// Still within the lease: the newly-arrived message must not make the instance claimable by anyone else —
		// otherwise a second worker could steal the claim mid-turn, wasting or duplicating the first worker's
		// already-in-flight turn (fencing at checkpoint time would still reject the stale worker's write and
		// prevent corruption, but the wasted/duplicated work itself is the defect this guards against).
		WorkflowClaim? stolen = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(stolen);

		// Sanity check: the delivered message is still there, waiting for the original worker's own next claim
		// once it checkpoints or its lease genuinely expires — nothing was lost, only deferred.
		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim? afterAbandon = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(afterAbandon);
		Assert.Contains(afterAbandon.Messages, m => m.Payload.Contains("EventRaised", StringComparison.Ordinal));
	}

	/// <summary>
	/// Proves the step-level counterpart of the workflow lease-expiry lifecycle above: an expired step claim is
	/// reclaimable with a fresh lock token distinct from the original.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_AfterLeaseExpiry_IsReclaimableWithAFreshLockToken()
	{
		StepClaim originalClaim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		Assert.Null(await Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim? expiredReclaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(expiredReclaim);
		Assert.Equal(originalClaim.MessageId, expiredReclaim.MessageId);
		Assert.NotEqual(originalClaim.LockToken, expiredReclaim.LockToken);
	}

	/// <summary>
	/// Abandoning a workflow claim with a <c>retryDelay</c> holds the instance unclaimable for the full delay,
	/// rather than making it immediately reclaimable the way the delay-less overload does.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_WithRetryDelay_HoldsTheInstanceUnclaimableForTheDelay()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		// Still within the hold: unclaimable, unlike an ordinary abandon.
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? afterDelay = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(afterDelay);
		Assert.Equal(instanceId, afterDelay.InstanceId);
		Assert.NotEqual(claim.LockToken, afterDelay.LockToken);
	}

	/// <summary>
	/// A message arriving for an instance mid-hold must not shorten the hold — proves the backoff hold survives
	/// the same claim-ordering recompute a new message otherwise triggers (see
	/// <see cref="TryClaimWorkflowAsync_WhenAMessageArrivesForAnInstanceStillWithinItsLease_RemainsUnclaimable"/>
	/// for the ordinary-lease version of this same guarantee).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_WithRetryDelay_SurvivesAMessageArrivingMidHold()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		// A new message arriving mid-hold recomputes claim-ordering, exactly the case that would otherwise pull
		// visibility back to "now" — the hold must still win.
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? afterDelay = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(afterDelay);
		Assert.Contains(afterDelay.Messages, m => m.Payload.Contains("EventRaised", StringComparison.Ordinal));
	}

	/// <summary>
	/// An abandon-with-delay's backoff hold mints a fresh fencing token, so the abandoning worker's own now-stale
	/// token is rejected if it later tries to renew or checkpoint — it no longer owns the claim it just gave up.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_WithRetryDelay_FencesOutTheAbandoningWorkersOwnToken()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => Store.RenewWorkflowLockAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken)).ConfigureAwait(false);
	}

	/// <summary>
	/// The step-message counterpart of <see cref="AbandonWorkflowAsync_WithRetryDelay_HoldsTheInstanceUnclaimableForTheDelay"/>:
	/// abandoning a step claim with a <c>retryDelay</c> holds the message unclaimable for the full delay.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonStepAsync_WithRetryDelay_HoldsTheMessageUnclaimableForTheDelay()
	{
		StepClaim claim = await ClaimAScheduledStepAsync().ConfigureAwait(false);

		await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		await Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim? afterDelay = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(afterDelay);
		Assert.Equal(claim.MessageId, afterDelay.MessageId);
		Assert.NotEqual(claim.LockToken, afterDelay.LockToken);
	}

	/// <summary>
	/// Creates an instance, checkpoints its start claim into a scheduled step, and claims that step —
	/// the shared setup every step-lease test in this file needs.
	/// </summary>
	private async Task<StepClaim> ClaimAScheduledStepAsync()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim workflowClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, workflowClaim.LockToken,
			consumedMessageIds: [.. workflowClaim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
	}
}
