// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that keeps approvals too, in an <see cref="InMemoryWorkflowApprovalStore"/>, and
/// records what it was asked.
/// </summary>
internal sealed class FakeApprovalWorkflowStore : FakeWorkflowStore, IWorkflowApprovalStore
{
	private readonly InMemoryWorkflowApprovalStore _approvals = new();

	/// <summary>Gets the last query this store was asked for.</summary>
	public WorkflowApprovalQuery? LastApprovalQuery { get; private set; }

	/// <summary>Gets every decision offered to this store, accepted or not.</summary>
	public List<WorkflowStoreApprovalResolution> Resolutions { get; } = [];

	/// <summary>Gets or sets the exception a query throws.</summary>
	public Exception? ApprovalQueryException { get; set; }

	/// <summary>Gets or sets a value indicating whether a query returns every group, as a faulty provider would.</summary>
	public bool IgnoresGroupFilter { get; set; }

	/// <summary>Opens a pending approval, as a checkpoint does.</summary>
	/// <param name="groupName">The group asked to decide.</param>
	/// <param name="expiresIn">How long from now it expires; negative for one already past. Defaults to an hour.</param>
	/// <returns>The new approval's id.</returns>
	public string Open(string groupName, TimeSpan? expiresIn = null)
	{
		string approvalId = Guid.NewGuid().ToString("N");
		DateTime requestedAt = DateTime.UtcNow;
		DateTime expiresAt = requestedAt.Add(expiresIn ?? TimeSpan.FromHours(1));

		_approvals.ApplyCheckpoint(new WorkflowStoreCheckpoint
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = requestedAt,
			LockToken = "token",
			NewHistoryEvents = [],
			ConsumedMessageIds = [],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			Approvals = new WorkflowStoreApprovalChanges
			{
				Opened =
				[
					new WorkflowStoreApprovalOpening
					{
						Approval = new WorkflowApprovalRequest
						{
							ApprovalId = approvalId,
							InstanceId = "inst-1",
							ExecutionId = "exec-1",
							TaskScheduledId = 3,
							GroupName = groupName,
							Description = "Restart the core router",
							RequestedAt = requestedAt,
							ExpiresAt = expiresAt,
						},
						TimeoutMessage = new WorkflowOutboundMessage { TargetInstanceId = "inst-1", Payload = "timeout", AvailableAt = expiresAt },
					},
				],
				Closed = [],
			},
		});

		return approvalId;
	}

	/// <summary>Takes the timeouts that have come due, which records their approvals as timed out, as the engine does when it consumes them.</summary>
	public void RecordDueTimeouts() => _ = _approvals.TakeDueMessages();

	/// <summary>Reads where an approval stands, past any filter the API applies.</summary>
	/// <param name="approvalId">The approval to read.</param>
	/// <returns>A task completing with the approval.</returns>
	public async Task<WorkflowApproval> ReadAsync(string approvalId)
		=> (await _approvals.GetApprovalAsync(approvalId, TestContext.Current.CancellationToken).ConfigureAwait(false))!;

	/// <inheritdoc/>
	public Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
		=> _approvals.GetApprovalAsync(approvalId, cancellationToken);

	/// <inheritdoc/>
	public Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		LastApprovalQuery = query;
		if (ApprovalQueryException is { } exception)
		{
			return Task.FromException<WorkflowApprovalQueryResult>(exception);
		}

		return _approvals.QueryApprovalsAsync(IgnoresGroupFilter ? query with { GroupNames = null } : query, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
	{
		Resolutions.Add(resolution);
		return _approvals.ResolveApprovalAsync(resolution, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> _approvals.TryClaimApprovalNoticeAsync(receiveTimeout, cancellationToken);

	/// <inheritdoc/>
	public Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
		=> _approvals.AcknowledgeApprovalNoticeAsync(noticeId, lockToken, cancellationToken);

	/// <inheritdoc/>
	public Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		=> _approvals.AbandonApprovalNoticeAsync(noticeId, lockToken, retryDelay, cancellationToken);
}
