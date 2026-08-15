// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>Asks to claim the next available batch of workflow or entity messages.</summary>
internal sealed record ClaimWorkflowRequest
{
	/// <summary>Gets which queue to claim from.</summary>
	public required WorkflowWorkItemKind Kind { get; init; }

	/// <summary>Gets how long to wait for work before the request returns empty-handed.</summary>
	/// <remarks>
	/// A held-open request, not a poll: the handler awaits the store's own long-poll call for up to this
	/// duration and returns whatever it returns — the same contract <see cref="Store.IWorkflowMessageTransport.TryClaimWorkflowAsync"/>
	/// already has, carried across the HTTP hop with no new protocol.
	/// <para>
	/// Clamped server-side to at most 60 seconds regardless of what is sent here — comfortably above the
	/// dispatchers' own 30-second default fetch timeout — so a negative value, a value that would hold the
	/// connection open far longer than any legitimate poll needs, or <see cref="TimeSpan.MaxValue"/> (which would
	/// otherwise overflow a provider's due-time arithmetic) can never reach <see cref="Store.IWorkflowMessageTransport"/>
	/// unbounded. Returning early is always a contract-honoring answer for a claim, never a broken one, so callers
	/// see no behavioral difference beyond a possibly-shorter wait.
	/// </para>
	/// </remarks>
	public required TimeSpan ReceiveTimeout { get; init; }
}

/// <summary>Asks to claim the next available step message.</summary>
internal sealed record ClaimStepRequest
{
	/// <inheritdoc cref="ClaimWorkflowRequest.ReceiveTimeout"/>
	public required TimeSpan ReceiveTimeout { get; init; }
}

/// <summary>Identifies a claimed workflow instance and the lease token proving ownership of it.</summary>
/// <remarks>Shared by renew, abandon, and release — all three name the same pair, only the operation differs.</remarks>
internal sealed record WorkflowLockRequest
{
	/// <summary>Gets the claimed instance.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the lease token proving ownership.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets how long to hold the instance unclaimable before it becomes reclaimable again, or <see langword="null"/> for immediately.</summary>
	/// <remarks>Only meaningful on abandon; ignored by renew and release, which never hold a claim open.</remarks>
	public TimeSpan? RetryDelay { get; init; }
}

/// <summary>Identifies a claimed step message and the lease token proving ownership of it.</summary>
/// <remarks>Shared by renew and abandon — both name the same pair, only the operation differs.</remarks>
internal sealed record StepLockRequest
{
	/// <summary>Gets the claimed message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the lease token proving ownership.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets how long to hold the message unclaimable before it becomes reclaimable again, or <see langword="null"/> for immediately.</summary>
	/// <remarks>Only meaningful on abandon; ignored by renew, which never holds a claim open.</remarks>
	public TimeSpan? RetryDelay { get; init; }
}

/// <summary>A lease's new expiry, after a successful renewal.</summary>
internal sealed record RenewLockResponse
{
	/// <summary>Gets the instant the renewed lease now expires.</summary>
	public required DateTime LockedUntil { get; init; }
}

/// <summary>Asks to claim the next waiting approval notice.</summary>
internal sealed record ClaimApprovalNoticeRequest
{
	/// <inheritdoc cref="ClaimWorkflowRequest.ReceiveTimeout"/>
	public required TimeSpan ReceiveTimeout { get; init; }
}

/// <summary>Identifies a claimed approval notice and the lease token proving ownership of it.</summary>
/// <remarks>Shared by acknowledge and abandon — both name the same pair, only the operation differs.</remarks>
internal sealed record ApprovalNoticeLockRequest
{
	/// <summary>Gets the claimed notice.</summary>
	public required string NoticeId { get; init; }

	/// <summary>Gets the lease token proving ownership.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets how long to hold the notice back, or <see langword="null"/> for not at all.</summary>
	/// <remarks>Only meaningful on abandon, where it is capped like every other retry delay; ignored by acknowledge.</remarks>
	public TimeSpan? RetryDelay { get; init; }
}

/// <summary>A decision offered for an approval: the wire shape of <see cref="Store.WorkflowStoreApprovalResolution"/>.</summary>
/// <remarks>
/// Not that type itself, unlike most store-plane bodies: <see cref="ApprovalResult"/> refuses a
/// <see cref="ApprovalDecision.Deny"/> without a reason in its constructor, which, thrown while a body is being bound,
/// would answer the caller's mistake with a <c>500</c>. Bound here first and checked, it is a <c>400</c>.
/// </remarks>
internal sealed record ResolveApprovalRequest
{
	/// <inheritdoc cref="Store.WorkflowStoreApprovalResolution.ApprovalId"/>
	public required string ApprovalId { get; init; }

	/// <inheritdoc cref="Store.WorkflowStoreApprovalResolution.Result"/>
	public required ApprovalResultRequest Result { get; init; }

	/// <inheritdoc cref="Store.WorkflowStoreApprovalResolution.DecidedBy"/>
	public string? DecidedBy { get; init; }

	/// <inheritdoc cref="Store.WorkflowStoreApprovalResolution.Message"/>
	public required WorkflowOutboundMessage Message { get; init; }
}

/// <summary>The decision and reason of a <see cref="ResolveApprovalRequest"/>, before they are checked.</summary>
internal sealed record ApprovalResultRequest
{
	/// <inheritdoc cref="ApprovalResult.Decision"/>
	public required ApprovalDecision Decision { get; init; }

	/// <inheritdoc cref="ApprovalResult.Reason"/>
	public string? Reason { get; init; }
}

/// <summary>What became of a decision offered for an approval.</summary>
internal sealed record ResolveApprovalResponse
{
	/// <summary>Gets the store's answer.</summary>
	public required WorkflowApprovalResolveResult Result { get; init; }
}

/// <summary>Names a registered worker, for a heartbeat or a removal.</summary>
internal sealed record WorkerIdRequest
{
	/// <summary>Gets the worker's id.</summary>
	public required string WorkerId { get; init; }
}

/// <summary>Whether a heartbeat found its worker.</summary>
internal sealed record WorkerHeartbeatResponse
{
	/// <summary>Gets whether the worker is registered; when it is not, it registers again.</summary>
	public required bool Known { get; init; }
}
