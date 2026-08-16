// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// An <see cref="IWorkflowApprovalStore"/> held in memory, for tests of code that opens, decides or delivers approvals.
/// </summary>
/// <remarks>
/// A real store implements the facet on the same object as <see cref="IWorkflowStore"/>. This keeps only the approval
/// half, so a test store composes it: it passes every checkpoint to <see cref="ApplyCheckpoint"/>, every purge and
/// every replacement of an instance to <see cref="PurgeInstance"/>, and queues what <see cref="TakeDueMessages"/> hands back. Nothing is durable, no lease
/// of the instance is checked, and a timeout message counts as consumed as soon as it is handed back.
/// </remarks>
public sealed class InMemoryWorkflowApprovalStore : IWorkflowApprovalStore
{
	private static readonly TimeSpan _claimPollInterval = TimeSpan.FromMilliseconds(10);

	private readonly Lock _sync = new();
	private readonly Dictionary<string, WorkflowApproval> _approvals = new(StringComparer.Ordinal);
	private readonly Dictionary<string, (string ExecutionId, bool Finished)> _instances = new(StringComparer.Ordinal);
	private readonly Dictionary<string, WorkflowOutboundMessage> _timeouts = new(StringComparer.Ordinal);
	private readonly List<WorkflowOutboundMessage> _decisions = [];
	private readonly List<Notice> _notices = [];

	/// <summary>Gets the clock that expiries and leases are measured with.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets how long a claimed notice stays leased. Defaults to thirty seconds.</summary>
	public TimeSpan NoticeLeaseDuration { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Applies what a checkpoint does to approvals.</summary>
	/// <param name="checkpoint">The checkpoint the composing store applied.</param>
	/// <exception cref="ArgumentNullException"><paramref name="checkpoint"/> is <see langword="null"/>.</exception>
	public void ApplyCheckpoint(WorkflowStoreCheckpoint checkpoint)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);

		lock (_sync)
		{
			HashSet<string> opened = new(StringComparer.Ordinal);
			foreach (WorkflowStoreApprovalOpening opening in checkpoint.Approvals?.Opened ?? [])
			{
				string approvalId = opening.Approval.ApprovalId;
				opened.Add(approvalId);
				if (!_approvals.TryAdd(approvalId, new WorkflowApproval { Request = opening.Approval, Status = WorkflowApprovalStatus.Pending }))
				{
					continue;
				}

				_timeouts[approvalId] = opening.TimeoutMessage;
				AddNotice(approvalId, WorkflowApprovalNoticeKind.Opened);
			}

			foreach (string approvalId in checkpoint.Approvals?.Closed ?? [])
			{
				Complete(approvalId, WorkflowApprovalStatus.Closed);
			}

			bool finished = checkpoint.State?.Status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Canceled or WorkflowStatus.Terminated;
			if (finished || checkpoint.ContinuedFrom is not null)
			{
				string[] leftBehind =
				[
					.. _approvals.Values
						.Where(approval => string.Equals(approval.Request.InstanceId, checkpoint.InstanceId, StringComparison.Ordinal) && !opened.Contains(approval.Request.ApprovalId))
						.Select(approval => approval.Request.ApprovalId),
				];

				foreach (string approvalId in leftBehind)
				{
					Complete(approvalId, WorkflowApprovalStatus.Closed);
				}
			}

			if (checkpoint.State is not null)
			{
				_instances[checkpoint.InstanceId] = (checkpoint.ExecutionId, finished);
			}
		}
	}

	/// <summary>Removes an instance's approvals, their notices and its queued messages, as a purge or a replacement does.</summary>
	/// <param name="instanceId">The purged or replaced instance.</param>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	public void PurgeInstance(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		lock (_sync)
		{
			string[] purged =
			[
				.. _approvals.Values
					.Where(approval => string.Equals(approval.Request.InstanceId, instanceId, StringComparison.Ordinal))
					.Select(approval => approval.Request.ApprovalId),
			];

			foreach (string approvalId in purged)
			{
				_approvals.Remove(approvalId);
				_timeouts.Remove(approvalId);
				_notices.RemoveAll(notice => string.Equals(notice.ApprovalId, approvalId, StringComparison.Ordinal));
			}

			_decisions.RemoveAll(message => string.Equals(message.TargetInstanceId, instanceId, StringComparison.Ordinal));
			_instances.Remove(instanceId);
		}
	}

	/// <summary>Takes the messages now due for delivery to workflows: accepted decisions, and timeouts whose time has come.</summary>
	/// <returns>The messages, which are not handed out again.</returns>
	/// <remarks>A timeout taken here records its approval as <see cref="WorkflowApprovalStatus.TimedOut"/>.</remarks>
	public IReadOnlyList<WorkflowOutboundMessage> TakeDueMessages()
	{
		lock (_sync)
		{
			DateTime now = Now();
			List<WorkflowOutboundMessage> due = [.. _decisions];
			_decisions.Clear();

			KeyValuePair<string, WorkflowOutboundMessage>[] elapsed = [.. _timeouts.Where(timeout => timeout.Value.AvailableAt is not { } availableAt || availableAt <= now)];
			foreach ((string approvalId, WorkflowOutboundMessage message) in elapsed)
			{
				due.Add(message);
				Complete(approvalId, WorkflowApprovalStatus.TimedOut);
			}

			return due;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	public Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			return Task.FromResult(_approvals.GetValueOrDefault(approvalId));
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The page size of <paramref name="query"/> is zero or negative.</exception>
	public Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			List<WorkflowApproval> page =
			[
				.. _approvals.Values
					.Where(approval => Matches(approval, query))
					.OrderBy(approval => SortKey(approval.Request), StringComparer.Ordinal)
					.Take(query.PageSize),
			];

			bool full = page.Count == query.PageSize;
			return Task.FromResult(new WorkflowApprovalQueryResult
			{
				Approvals = page,
				ContinuationToken = full ? SortKey(page[^1].Request) : null,
			});
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="resolution"/> is <see langword="null"/>.</exception>
	public Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(resolution);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			return Task.FromResult(Resolve(resolution));
		}
	}

	/// <inheritdoc/>
	/// <remarks>Cancellation ends the wait with an <see cref="OperationCanceledException"/> and leases nothing.</remarks>
	public async Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		long startedAt = TimeProvider.GetTimestamp();
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			WorkflowApprovalNoticeClaim? claim = TryClaim();
			if (claim is not null || TimeProvider.GetElapsedTime(startedAt) >= receiveTimeout)
			{
				return claim;
			}

			await Task.Delay(_claimPollInterval, TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="LeaseLostException">The notice was claimed again since, or no longer exists.</exception>
	public Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			Notice notice = FindLeased(noticeId, lockToken)
				?? throw new LeaseLostException($"The lease on approval notice '{noticeId}' is no longer held.");
			_notices.Remove(notice);
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="retryDelay"/> is negative.</exception>
	public Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay, TimeSpan.Zero);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			if (FindLeased(noticeId, lockToken) is { } notice)
			{
				notice.LockToken = null;
				notice.LockedUntil = Now() + retryDelay;
			}
		}

		return Task.CompletedTask;
	}

	private static bool Matches(WorkflowApproval approval, WorkflowApprovalQuery query)
		=> (query.GroupNames is null || query.GroupNames.Contains(approval.Request.GroupName, StringComparer.OrdinalIgnoreCase))
			&& (query.InstanceId is null || string.Equals(approval.Request.InstanceId, query.InstanceId, StringComparison.Ordinal))
			&& (query.Statuses is null || query.Statuses.Contains(approval.Status))
			&& (query.ContinuationToken is null || string.CompareOrdinal(SortKey(approval.Request), query.ContinuationToken) > 0);

	/// <summary>Orders approvals by when they were asked for and then by id: the ticks are fixed width, so ordinal order is that order.</summary>
	private static string SortKey(WorkflowApprovalRequest request)
		=> string.Create(CultureInfo.InvariantCulture, $"{request.RequestedAt.Ticks:D19}/{request.ApprovalId}");

	private WorkflowApprovalResolveResult Resolve(WorkflowStoreApprovalResolution resolution)
	{
		if (!_approvals.TryGetValue(resolution.ApprovalId, out WorkflowApproval? approval))
		{
			return WorkflowApprovalResolveResult.NotFound;
		}

		ApprovalDecision decision = resolution.Result.Decision;
		if (decision == ApprovalDecision.TimeOut
			|| !string.Equals(resolution.Message.TargetInstanceId, approval.Request.InstanceId, StringComparison.Ordinal))
		{
			return WorkflowApprovalResolveResult.NotAllowed;
		}

		if (approval.Status is WorkflowApprovalStatus.Pending or WorkflowApprovalStatus.TimedOut
			&& Now() >= approval.Request.ExpiresAt)
		{
			return WorkflowApprovalResolveResult.Expired;
		}

		if (approval.Status != WorkflowApprovalStatus.Pending || !IsStillAwaited(approval.Request))
		{
			return WorkflowApprovalResolveResult.AlreadyResolved;
		}

		WorkflowApprovalStatus status = decision switch
		{
			ApprovalDecision.Approve => WorkflowApprovalStatus.Approved,
			_ => WorkflowApprovalStatus.Denied,
		};

		Complete(resolution.ApprovalId, status, resolution.Result.Reason, resolution.DecidedBy);
		_decisions.Add(resolution.Message);
		return WorkflowApprovalResolveResult.Accepted;
	}

	/// <summary>Gets whether the execution that asked is still the instance's current one and has not finished.</summary>
	private bool IsStillAwaited(WorkflowApprovalRequest request)
		=> !_instances.TryGetValue(request.InstanceId, out (string ExecutionId, bool Finished) instance)
			|| (!instance.Finished && string.Equals(instance.ExecutionId, request.ExecutionId, StringComparison.Ordinal));

	/// <summary>Takes a pending approval out of <see cref="WorkflowApprovalStatus.Pending"/>; anything else is left alone.</summary>
	private void Complete(string approvalId, WorkflowApprovalStatus status, string? reason = null, string? decidedBy = null)
	{
		if (!_approvals.TryGetValue(approvalId, out WorkflowApproval? approval) || approval.Status != WorkflowApprovalStatus.Pending)
		{
			return;
		}

		_approvals[approvalId] = approval with { Status = status, Reason = reason, DecidedBy = decidedBy, CompletedAt = Now() };
		_timeouts.Remove(approvalId);
		AddNotice(approvalId, WorkflowApprovalNoticeKind.Closed);
	}

	private void AddNotice(string approvalId, WorkflowApprovalNoticeKind kind)
		=> _notices.Add(new Notice { NoticeId = Guid.NewGuid().ToString("N"), ApprovalId = approvalId, Kind = kind });

	private WorkflowApprovalNoticeClaim? TryClaim()
	{
		lock (_sync)
		{
			DateTime now = Now();
			Notice? notice = _notices.Find(candidate => candidate.LockedUntil <= now && !IsHeldBack(candidate));
			if (notice is null)
			{
				return null;
			}

			notice.LockToken = Guid.NewGuid().ToString("N");
			notice.LockedUntil = now + NoticeLeaseDuration;
			notice.DequeueCount++;

			return new WorkflowApprovalNoticeClaim
			{
				NoticeId = notice.NoticeId,
				Kind = notice.Kind,
				Approval = _approvals[notice.ApprovalId],
				LockToken = notice.LockToken,
				LockedUntil = notice.LockedUntil,
				DequeueCount = notice.DequeueCount,
			};
		}
	}

	/// <summary>Gets whether a closed notice still waits for the opened notice of the same approval to be acknowledged.</summary>
	private bool IsHeldBack(Notice notice)
		=> notice.Kind == WorkflowApprovalNoticeKind.Closed
			&& _notices.Exists(other => other.Kind == WorkflowApprovalNoticeKind.Opened && string.Equals(other.ApprovalId, notice.ApprovalId, StringComparison.Ordinal));

	private Notice? FindLeased(string noticeId, string lockToken)
		=> _notices.Find(notice => string.Equals(notice.NoticeId, noticeId, StringComparison.Ordinal) && string.Equals(notice.LockToken, lockToken, StringComparison.Ordinal));

	private DateTime Now() => TimeProvider.GetUtcNow().UtcDateTime;

	private sealed class Notice
	{
		public required string NoticeId { get; init; }

		public required string ApprovalId { get; init; }

		public required WorkflowApprovalNoticeKind Kind { get; init; }

		public string? LockToken { get; set; }

		public DateTime LockedUntil { get; set; }

		public int DequeueCount { get; set; }
	}
}
