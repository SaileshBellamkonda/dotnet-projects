// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Wire-shape request/response types for <see cref="IWorkflowStoreApiClient"/>'s claim/lease routes, which take
/// loose scalar parameters server-side rather than a single SPI model type.
/// </summary>
/// <remarks>
/// Hand-mirrored copies of <c>Workflow.Api</c>'s own internal <c>Contracts.ClaimWorkflowRequest</c> and siblings,
/// not shared types — this project takes no reference to <c>Workflow.Api</c>, the same reasoning
/// <c>Workflow.Api.Client</c>'s own <c>WorkflowApiContracts.cs</c> gives for declaring its own DTOs: a client that
/// referenced the server's types directly would compile against whatever the server happens to be right now,
/// hiding that it is talking over a wire to a <em>version</em> of an API.
/// </remarks>
internal sealed record ClaimWorkflowRequest
{
	/// <summary>Gets which queue to claim from.</summary>
	public required WorkflowWorkItemKind Kind { get; init; }

	/// <summary>Gets how long to wait for work before the request returns empty-handed.</summary>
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
	/// <remarks>Only meaningful on abandon; ignored by acknowledge.</remarks>
	public TimeSpan? RetryDelay { get; init; }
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
