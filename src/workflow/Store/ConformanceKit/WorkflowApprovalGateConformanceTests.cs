// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// What every <see cref="IWorkflowApprovalGate"/> has to do, whatever it carries approvals to: delivery is at least
/// once, so it must be idempotent for an approval id.
/// </summary>
/// <remarks>
/// Derive from this in the gate's own test project and say how to create the gate and how to read what it shows. Each
/// test creates its own gate and its own approval ids.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Inherited by a gate's own test project, outside this assembly.")]
public abstract class WorkflowApprovalGateConformanceTests
{
	/// <summary>Creates the gate under test.</summary>
	/// <param name="cancellationToken">A token to observe while creating.</param>
	/// <returns>A task completing with a gate that shows none of the approvals a test is about to deliver.</returns>
	protected abstract Task<IWorkflowApprovalGate> CreateGateAsync(CancellationToken cancellationToken);

	/// <summary>Counts how many times the gate currently shows an approval as waiting for a decision.</summary>
	/// <param name="gate">The gate <see cref="CreateGateAsync"/> returned.</param>
	/// <param name="approvalId">The approval to look for.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with zero when the gate does not show it, and one when it does; more is a duplicate.</returns>
	protected abstract Task<int> CountOpenAsync(IWorkflowApprovalGate gate, string approvalId, CancellationToken cancellationToken);

	/// <summary>An opened approval is shown.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OpenAsync_ShowsTheApprovalOnce()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest approval = NewApproval();

		await gate.OpenAsync(approval, ct).ConfigureAwait(false);

		Assert.Equal(1, await CountOpenAsync(gate, approval.ApprovalId, ct).ConfigureAwait(false));
	}

	/// <summary>A redelivered opening adds nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OpenAsync_DeliveredAgain_ShowsTheApprovalOnce()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest approval = NewApproval();

		await gate.OpenAsync(approval, ct).ConfigureAwait(false);
		await gate.OpenAsync(approval, ct).ConfigureAwait(false);

		Assert.Equal(1, await CountOpenAsync(gate, approval.ApprovalId, ct).ConfigureAwait(false));
	}

	/// <summary>A closed approval is no longer shown, and the others still are.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CloseAsync_RemovesThatApprovalOnly()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest closed = NewApproval();
		WorkflowApprovalRequest kept = NewApproval();
		await gate.OpenAsync(closed, ct).ConfigureAwait(false);
		await gate.OpenAsync(kept, ct).ConfigureAwait(false);

		await gate.CloseAsync(Ended(closed), ct).ConfigureAwait(false);

		Assert.Equal(0, await CountOpenAsync(gate, closed.ApprovalId, ct).ConfigureAwait(false));
		Assert.Equal(1, await CountOpenAsync(gate, kept.ApprovalId, ct).ConfigureAwait(false));
	}

	/// <summary>A redelivered close is harmless.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CloseAsync_DeliveredAgain_ChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest approval = NewApproval();
		await gate.OpenAsync(approval, ct).ConfigureAwait(false);

		await gate.CloseAsync(Ended(approval), ct).ConfigureAwait(false);
		await gate.CloseAsync(Ended(approval), ct).ConfigureAwait(false);

		Assert.Equal(0, await CountOpenAsync(gate, approval.ApprovalId, ct).ConfigureAwait(false));
	}

	/// <summary>A close for an approval the gate does not hold, as after a restart of a gate that keeps nothing, is harmless.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CloseAsync_OfAnApprovalTheGateDoesNotHold_ChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest approval = NewApproval();

		await gate.CloseAsync(Ended(approval), ct).ConfigureAwait(false);

		Assert.Equal(0, await CountOpenAsync(gate, approval.ApprovalId, ct).ConfigureAwait(false));
	}

	/// <summary>An approval is dropped however it ended, a timeout included, which is when an approval service cancels its pending request.</summary>
	/// <param name="status">How the approval ended.</param>
	[Theory]
	[InlineData(WorkflowApprovalStatus.TimedOut)]
	[InlineData(WorkflowApprovalStatus.Closed)]
	[InlineData(WorkflowApprovalStatus.Approved)]
	[InlineData(WorkflowApprovalStatus.Denied)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CloseAsync_WhateverTheApprovalEndedWith_RemovesIt(WorkflowApprovalStatus status)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IWorkflowApprovalGate gate = await CreateGateAsync(ct).ConfigureAwait(false);
		WorkflowApprovalRequest approval = NewApproval();
		await gate.OpenAsync(approval, ct).ConfigureAwait(false);

		await gate.CloseAsync(Ended(approval, status), ct).ConfigureAwait(false);

		Assert.Equal(0, await CountOpenAsync(gate, approval.ApprovalId, ct).ConfigureAwait(false));
	}

	private static WorkflowApproval Ended(WorkflowApprovalRequest approval, WorkflowApprovalStatus status = WorkflowApprovalStatus.TimedOut)
		=> new()
		{
			Request = approval,
			Status = status,
			Reason = status == WorkflowApprovalStatus.Denied ? "Gate conformance denial" : null,
			CompletedAt = DateTime.UtcNow,
		};

	private static WorkflowApprovalRequest NewApproval()
	{
		DateTime requestedAt = DateTime.UtcNow;
		return new WorkflowApprovalRequest
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = Guid.NewGuid().ToString("N"),
			ExecutionId = Guid.NewGuid().ToString("N"),
			TaskScheduledId = 0,
			GroupName = "operations",
			Description = "Gate conformance approval",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt.AddHours(1),
		};
	}
}
