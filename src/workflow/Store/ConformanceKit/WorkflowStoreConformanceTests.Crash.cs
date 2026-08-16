// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// A crashed worker is simulated by simply doing nothing further with a claim — no renew, no checkpoint, no
/// abandon, no release — and letting its lease lapse, exactly as an actually-crashed process would. No dedicated
/// "simulate a crash" store operation exists or is needed: this is the same lease-expiry mechanism
/// <c>WorkflowStoreConformanceTests.Leases</c> exercises directly, examined here from the angle that matters after a
/// real crash — is the abandoned work recoverable, byte-for-byte, by whoever claims it next?
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Simulates a crashed worker by claiming a workflow work item and then doing nothing with it — no renew, no
	/// checkpoint, no abandon — until its lease lapses on its own. Proves the next claim recovers the exact same
	/// instance, execution, and message payloads, and that the new owner can checkpoint the recovered work
	/// normally, so nothing about the crash leaves the instance stuck.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimWorkflowAsync_AfterACrashMidWorkItem_ReturnsTheSameMessagesUnchanged()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim crashedClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// The "worker" now vanishes: no renew, no checkpoint, no abandon. Its lease is left to expire on its own.
		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? recoveredClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(recoveredClaim);
		Assert.Equal(instanceId, recoveredClaim.InstanceId);
		Assert.Equal(executionId, recoveredClaim.ExecutionId);
		Assert.Equal(executionCreatedAt, recoveredClaim.ExecutionCreatedAt, TimeSpan.FromMicroseconds(1));
		Assert.Equal(crashedClaim.Messages.Select(m => m.Payload), recoveredClaim.Messages.Select(m => m.Payload));

		// The new owner can complete the work item normally — nothing about the crash left the instance stuck.
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, recoveredClaim.LockToken,
			consumedMessageIds: [.. recoveredClaim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Runs the same crash simulation as <see cref="TryClaimWorkflowAsync_AfterACrashMidWorkItem_ReturnsTheSameMessagesUnchanged"/>
	/// one level down: an unrenewed step lease is left to lapse, and the next claim must return the identical
	/// message id, instance, execution, and payload before the new owner completes the step.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TryClaimStepAsync_AfterACrashMidWorkItem_ReturnsTheSamePayloadUnchanged()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim workflowClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, workflowClaim.LockToken,
			consumedMessageIds: [.. workflowClaim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim crashedClaim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Task.Delay(LeaseDuration + TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim? recoveredClaim = await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.NotNull(recoveredClaim);
		Assert.Equal(crashedClaim.MessageId, recoveredClaim.MessageId);
		Assert.Equal(crashedClaim.InstanceId, recoveredClaim.InstanceId);
		Assert.Equal(crashedClaim.ExecutionId, recoveredClaim.ExecutionId);
		Assert.Equal(crashedClaim.Payload, recoveredClaim.Payload);

		await Store.CompleteStepAsync(new StepCompletion
		{
			MessageId = recoveredClaim.MessageId,
			LockToken = recoveredClaim.LockToken,
			Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepCompleted"}""" },
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
