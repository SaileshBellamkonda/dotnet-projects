// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>Claiming with no pending workflow work must return <see langword="null"/> rather than blocking or throwing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_ReturnsNull_WhenNothingIsPending()
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(claim);
	}

	/// <summary>
	/// Claiming a brand-new instance must return its instance/execution identity plus the single start message
	/// that created it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_ReturnsTheNewInstancesStartMessage()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Equal(executionId, claim.ExecutionId);
		// Within a microsecond, not bit-exact: a provider backed by a database whose timestamp column is
		// microsecond-precision (PostgreSQL's TIMESTAMPTZ, for one) round-trips a .NET DateTime's 100ns ticks
		// lossily. The conformance kit targets behavior any provider can satisfy, not bit-exact tick preservation
		// no provider's own storage type is obligated to offer.
		Assert.Equal(executionCreatedAt, claim.ExecutionCreatedAt, TimeSpan.FromMicroseconds(1));
		Assert.Single(claim.Messages);
	}

	/// <summary>A second claim attempt against an already-claimed instance must return <see langword="null"/> instead of double-claiming it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_ReturnsNull_ForAnInstanceAlreadyClaimed()
	{
		await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim? firstClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(firstClaim);

		WorkflowClaim? secondClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(secondClaim);
	}

	/// <summary>
	/// An entity instance must be invisible to a claim under <see cref="WorkflowWorkItemKind.Workflow"/> and only
	/// surface under <see cref="WorkflowWorkItemKind.Entity"/> — the two work-item kinds partition claimable
	/// instances.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_OnlyReturnsEntityInstances_UnderTheEntityKind()
	{
		string entityInstanceId = $"@conformance-entity@{Guid.NewGuid():N}";
		await CreateInstanceAsync(entityInstanceId).ConfigureAwait(false);

		WorkflowClaim? underWorkflowKind = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(underWorkflowKind);

		WorkflowClaim? underEntityKind = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(underEntityKind);
		Assert.Equal(entityInstanceId, underEntityKind.InstanceId);
	}

	/// <summary>Claiming with no scheduled step work must return <see langword="null"/> rather than blocking or throwing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_ReturnsNull_WhenNothingIsPending()
	{
		StepClaim? claim = await Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(claim);
	}

	/// <summary>
	/// A step message scheduled by a workflow's checkpoint must be claimable afterward, with the claim carrying the
	/// originating instance and execution identity.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_ReturnsAScheduledStep()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim? workflowClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(workflowClaim);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, workflowClaim.LockToken,
			consumedMessageIds: [.. workflowClaim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim? stepClaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(stepClaim);
		Assert.Equal(instanceId, stepClaim.InstanceId);
		Assert.Equal(executionId, stepClaim.ExecutionId);
	}

	/// <summary>
	/// <see cref="WorkflowClaim.DequeueCount"/> counts a failure streak: it starts at one on a brand-new claim and
	/// climbs by one on every reclaim that follows an abandon rather than a successful checkpoint.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_DequeueCount_IncrementsOnEachAbandonedReclaim()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim firstClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(1, firstClaim.DequeueCount);

		await Store.AbandonWorkflowAsync(instanceId, firstClaim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim secondClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(2, secondClaim.DequeueCount);
	}

	/// <summary>
	/// A successful checkpoint resets <see cref="WorkflowClaim.DequeueCount"/> to zero even when the instance
	/// stays <see cref="WorkflowStatus.Running"/> — reaching a checkpoint at all means the claim was genuinely
	/// processed, not abandoned, which is exactly what the counter exists to distinguish.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_DequeueCount_ResetsAfterASuccessfulCheckpoint()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);

		// Build up a failure streak before ever checkpointing successfully.
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(2, claim.DequeueCount);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		// The checkpoint above left the instance with an empty inbox (Running but not currently visible) — a new
		// message is what makes the reset observable through the only public window onto DequeueCount, a claim.
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim afterCheckpoint = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		Assert.Equal(1, afterCheckpoint.DequeueCount);
	}

	/// <summary>
	/// Releasing a claim decrements <see cref="WorkflowClaim.DequeueCount"/> by one rather than leaving it
	/// untouched the way abandon does — a release is not a failure, so it partially forgives the streak, but it
	/// is also not the "genuine progress" signal a checkpoint is, so it does not reset outright.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReleaseWorkflowAsync_DecrementsDequeueCount_UnlikeAbandon()
	{
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.AbandonWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(2, claim.DequeueCount);

		await Store.ReleaseWorkflowAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		// Decremented 2 -> 1 by the release, then incremented back to 2 by this claim. Had this been another
		// abandon instead of a release, the streak would have reached 3 here, not 2 — the forgiveness is the
		// whole point of the distinction.
		WorkflowClaim reclaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		Assert.Equal(2, reclaim.DequeueCount);
	}

	/// <summary>
	/// <see cref="StepClaim.DequeueCount"/> is the step-level counterpart of the workflow instance's failure
	/// streak: it starts at one on a brand-new claim and climbs on every reclaim that follows an abandon.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_DequeueCount_IncrementsOnEachAbandonedReclaim()
	{
		StepClaim firstClaim = await ClaimAScheduledStepAsync().ConfigureAwait(false);
		Assert.Equal(1, firstClaim.DequeueCount);

		await Store.AbandonStepAsync(firstClaim.MessageId, firstClaim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		StepClaim? secondClaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(secondClaim);
		Assert.Equal(2, secondClaim.DequeueCount);
	}
}
