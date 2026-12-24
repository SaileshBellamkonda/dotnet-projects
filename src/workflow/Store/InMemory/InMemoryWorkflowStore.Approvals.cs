// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <inheritdoc cref="IWorkflowApprovalStore"/>
internal sealed partial class InMemoryWorkflowStore : IWorkflowApprovalStore
{
	/// <inheritdoc/>
	public async Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		return await ExecuteAsync((hub, _) => hub.Approvals.GetValueOrDefault(approvalId), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		return await ExecuteAsync((hub, _) => QueryApprovals(hub, query), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(resolution);

		return await ExecuteAsync((hub, now) => ResolveApproval(hub, resolution, now), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		DateTimeOffset deadline = _timeProvider.GetUtcNow() + receiveTimeout;

		while (true)
		{
			WorkflowApprovalNoticeClaim? claim = await ExecuteAsync(TryClaimApprovalNotice, cancellationToken).ConfigureAwait(false);
			if (claim is not null)
			{
				return claim;
			}

			TimeSpan remaining = deadline - _timeProvider.GetUtcNow();
			if (remaining <= TimeSpan.Zero)
			{
				return null;
			}

			await Task.Delay(remaining < _pollInterval ? remaining : _pollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		Guid id = ParseId(noticeId, nameof(noticeId));

		await ExecuteAsync((hub, _) =>
		{
			Guid token = ParseLockToken(lockToken);
			if (!hub.ApprovalNotices.TryGetValue(id, out InMemoryApprovalNotice? notice) || notice.LockToken != token)
			{
				throw new LeaseLostException($"Lock token mismatch for approval notice {noticeId}.");
			}

			return hub.ApprovalNotices.Remove(id);
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);
		ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay, TimeSpan.Zero);
		Guid id = ParseId(noticeId, nameof(noticeId));

		await ExecuteAsync((hub, now) =>
		{
			// A token that no lease of this store has leaves nothing to give up, which is what the caller wants.
			if (Guid.TryParse(lockToken, out Guid token)
				&& hub.ApprovalNotices.TryGetValue(id, out InMemoryApprovalNotice? notice)
				&& notice.LockToken == token)
			{
				// A delay that reaches past the last instant there is throws here, while the lease is still held.
				DateTime visibleAt = now + retryDelay;
				notice.LockToken = null;
				notice.VisibleAt = visibleAt;
			}

			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	// Checked before the checkpoint writes anything, so that a bad opening leaves no part of it behind.
	private static void CheckApprovals(WorkflowStoreApprovalChanges? approvals)
	{
		if (approvals?.Opened.Any(opening => opening.Approval.ApprovalId is null || opening.TimeoutMessage.Payload is null) == true)
		{
			throw new WorkflowStoreException("An approval to open has no id, or its timeout message has no payload.");
		}
	}

	// What a checkpoint does to the approvals of its instance, after it has removed the messages it consumed.
	private static void ApplyApprovals(InMemoryHub hub, WorkflowStoreCheckpoint checkpoint, IEnumerable<string> timedOut, DateTime now)
	{
		string instanceId = checkpoint.InstanceId;
		Complete(hub, instanceId, timedOut, WorkflowApprovalStatus.TimedOut, now);

		IReadOnlyList<WorkflowStoreApprovalOpening> openings = checkpoint.Approvals?.Opened ?? [];
		foreach (WorkflowStoreApprovalOpening opening in openings)
		{
			WorkflowApprovalRequest request = opening.Approval with
			{
				InstanceId = instanceId,
				RequestedAt = AsUtc(opening.Approval.RequestedAt),
				ExpiresAt = AsUtc(opening.Approval.ExpiresAt),
			};

			// An id the hub already holds opens nothing, so that a repeated checkpoint queues no second timeout.
			if (hub.Approvals.TryAdd(request.ApprovalId, new WorkflowApproval { Request = request, Status = WorkflowApprovalStatus.Pending }))
			{
				WorkflowOutboundMessage timeout = opening.TimeoutMessage;
				hub.Enqueue(instanceId, timeout.Payload, AsUtc(timeout.AvailableAt) ?? now, now, approvalId: request.ApprovalId);
				AddNotice(hub, request.ApprovalId, WorkflowApprovalNoticeKind.Opened, now);
			}
		}

		Complete(hub, instanceId, checkpoint.Approvals?.Closed ?? [], WorkflowApprovalStatus.Closed, now);

		// Whoever asked is gone once the instance has finished or moved to a new execution.
		if (checkpoint.ContinuedFrom is not null || (checkpoint.State is { } state && IsTerminal(state.Status)))
		{
			HashSet<string> opened = [.. openings.Select(opening => opening.Approval.ApprovalId)];
			string[] leftBehind = [.. hub.Approvals.Values
				.Where(approval => approval.Request.InstanceId == instanceId && !opened.Contains(approval.Request.ApprovalId))
				.Select(approval => approval.Request.ApprovalId)];
			Complete(hub, instanceId, leftBehind, WorkflowApprovalStatus.Closed, now);
		}
	}

	// Moves those of the named approvals that are pending out of that status, removes their timeouts and queues the
	// notices that say so. Ids of another instance, of no approval or of one that is not pending are ignored.
	private static void Complete(
		InMemoryHub hub, string instanceId, IEnumerable<string> approvalIds, WorkflowApprovalStatus status, DateTime now,
		string? reason = null, string? decidedBy = null)
	{
		HashSet<string> completed = new(StringComparer.Ordinal);
		foreach (string approvalId in approvalIds)
		{
			if (approvalId is null
				|| !hub.Approvals.TryGetValue(approvalId, out WorkflowApproval? approval)
				|| approval.Request.InstanceId != instanceId
				|| approval.Status != WorkflowApprovalStatus.Pending)
			{
				continue;
			}

			hub.Approvals[approvalId] = approval with { Status = status, Reason = reason, DecidedBy = decidedBy, CompletedAt = now };
			completed.Add(approvalId);
			AddNotice(hub, approvalId, WorkflowApprovalNoticeKind.Closed, now);
		}

		if (completed.Count > 0)
		{
			hub.RemoveMessages(instanceId, message => message.ApprovalId is { } id && completed.Contains(id));
		}
	}

	private static void AddNotice(InMemoryHub hub, string approvalId, WorkflowApprovalNoticeKind kind, DateTime now)
	{
		Guid noticeId = Guid.NewGuid();
		hub.ApprovalNotices.Add(noticeId, new InMemoryApprovalNotice
		{
			Id = noticeId,
			Sequence = hub.NextSequence(),
			ApprovalId = approvalId,
			Kind = kind,
			VisibleAt = now,
		});
	}

	private static void RemoveApprovalsOf(InMemoryHub hub, HashSet<string> instanceIds)
	{
		HashSet<string> removed = [.. hub.Approvals.Values
			.Where(approval => instanceIds.Contains(approval.Request.InstanceId))
			.Select(approval => approval.Request.ApprovalId)];

		foreach (string approvalId in removed)
		{
			hub.Approvals.Remove(approvalId);
		}

		foreach (Guid noticeId in hub.ApprovalNotices.Values.Where(notice => removed.Contains(notice.ApprovalId)).Select(notice => notice.Id).ToArray())
		{
			hub.ApprovalNotices.Remove(noticeId);
		}
	}

	private static WorkflowApprovalQueryResult QueryApprovals(InMemoryHub hub, WorkflowApprovalQuery query)
	{
		ContinuationTokenPayload? cursor = DecodeContinuationToken(query.ContinuationToken);
		int pageSize = Math.Min(query.PageSize, MAX_PAGE_SIZE);

		IEnumerable<WorkflowApproval> matching = hub.Approvals.Values.Where(approval => Matches(hub, approval, query));
		if (cursor is { } after)
		{
			matching = matching.Where(approval => ComparePosition(approval.Request, after.ExecutionCreatedAt, after.InstanceId) > 0);
		}

		List<WorkflowApproval> ordered = [.. matching];
		ordered.Sort((left, right) => ComparePosition(left.Request, right.Request.RequestedAt, right.Request.ApprovalId));
		List<WorkflowApproval> page = ordered.Count > pageSize ? ordered[..pageSize] : ordered;

		// The cursor has the shape of the workflow query's. An approval's place is its request time and its id, so the
		// id fills both id fields.
		return new WorkflowApprovalQueryResult
		{
			Approvals = page,
			ContinuationToken = page.Count == pageSize
				? EncodeContinuationToken(new(page[^1].Request.RequestedAt, page[^1].Request.ApprovalId, page[^1].Request.ApprovalId, Descending: false))
				: null,
		};
	}

	private static bool Matches(InMemoryHub hub, WorkflowApproval approval, WorkflowApprovalQuery query)
	{
		WorkflowApprovalRequest request = approval.Request;
		return (query.GroupNames is null || query.GroupNames.Contains(request.GroupName, StringComparer.OrdinalIgnoreCase))
			&& (query.InstanceId is null || request.InstanceId == query.InstanceId)
			&& (query.Statuses is null || query.Statuses.Contains(approval.Status))
			&& (query.AllowedNamePatterns is not { } patterns
				|| WorkflowNamePatterns.IsUnrestricted(patterns)
				|| (hub.FindExecution(request.InstanceId, request.ExecutionId) is { } execution && IsAllowed(patterns, execution)));
	}

	private static int ComparePosition(WorkflowApprovalRequest request, DateTime requestedAt, string approvalId)
	{
		int result = request.RequestedAt.CompareTo(requestedAt);
		return result != 0 ? result : string.CompareOrdinal(request.ApprovalId, approvalId);
	}

	private WorkflowApprovalResolveResult ResolveApproval(InMemoryHub hub, WorkflowStoreApprovalResolution resolution, DateTime now)
	{
		WorkflowOutboundMessage message = resolution.Message;
		ApprovalDecision decision = resolution.Result.Decision;
		if (string.IsNullOrEmpty(message.TargetInstanceId))
		{
			return WorkflowApprovalResolveResult.NotAllowed;
		}

		if (!Enum.IsDefined(decision))
		{
			throw new WorkflowStoreException("The decision of the resolution is not an approval decision.");
		}

		if (resolution.ApprovalId is null || !hub.Approvals.TryGetValue(resolution.ApprovalId, out WorkflowApproval? approval))
		{
			return WorkflowApprovalResolveResult.NotFound;
		}

		WorkflowApprovalRequest request = approval.Request;

		// A time-out is recorded only by the checkpoint that consumes the timeout message.
		if (message.TargetInstanceId != request.InstanceId || decision == ApprovalDecision.TimeOut)
		{
			return WorkflowApprovalResolveResult.NotAllowed;
		}

		if (approval.Status is WorkflowApprovalStatus.Pending or WorkflowApprovalStatus.TimedOut && now >= request.ExpiresAt)
		{
			return WorkflowApprovalResolveResult.Expired;
		}

		if (approval.Status != WorkflowApprovalStatus.Pending
			|| !hub.Instances.TryGetValue(request.InstanceId, out InMemoryInstance? instance)
			|| instance.CurrentExecutionId != request.ExecutionId
			|| IsTerminal(instance.Status))
		{
			return WorkflowApprovalResolveResult.AlreadyResolved;
		}

		WorkflowApprovalStatus decided = decision == ApprovalDecision.Approve ? WorkflowApprovalStatus.Approved : WorkflowApprovalStatus.Denied;
		Complete(hub, request.InstanceId, [request.ApprovalId], decided, now, resolution.Result.Reason, resolution.DecidedBy);

		DateTime availableAt = AsUtc(message.AvailableAt) ?? now;
		hub.Enqueue(message.TargetInstanceId, message.Payload, availableAt, now);

		// The instance that asked has started, so no scheduled start holds the decision back.
		Wake(hub, [new Delivery(message.TargetInstanceId, availableAt, RevivesTerminalInstance: false, RevivesForRerun: false)], holdsForScheduledStart: false);
		SignalWork([message.TargetInstanceId]);
		Publish(WorkflowChangeKind.ApprovalResolved, request.InstanceId, request.ExecutionId);
		return WorkflowApprovalResolveResult.Accepted;
	}

	private WorkflowApprovalNoticeClaim? TryClaimApprovalNotice(InMemoryHub hub, DateTime now)
	{
		// The closed notice of an approval waits until its opened notice has been acknowledged.
		HashSet<string> unannounced = [.. hub.ApprovalNotices.Values
			.Where(notice => notice.Kind == WorkflowApprovalNoticeKind.Opened)
			.Select(notice => notice.ApprovalId)];

		InMemoryApprovalNotice? next = hub.ApprovalNotices.Values
			.Where(notice => notice.VisibleAt <= now
				&& (notice.Kind == WorkflowApprovalNoticeKind.Opened || !unannounced.Contains(notice.ApprovalId)))
			.OrderBy(notice => notice.VisibleAt)
			.ThenBy(notice => notice.Sequence)
			.FirstOrDefault();

		if (next is null)
		{
			return null;
		}

		Guid token = Guid.NewGuid();
		DateTime lockedUntil = now + options.LeaseDuration;
		next.LockToken = token;
		next.VisibleAt = lockedUntil;
		next.DequeueCount++;

		return new WorkflowApprovalNoticeClaim
		{
			NoticeId = next.Id.ToString(),
			Kind = next.Kind,
			Approval = hub.Approvals[next.ApprovalId],
			LockToken = token.ToString(),
			LockedUntil = lockedUntil,
			DequeueCount = next.DequeueCount,
		};
	}
}
