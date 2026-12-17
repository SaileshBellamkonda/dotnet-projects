// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One approval a workflow asked for, as the REST API reports it.</summary>
public sealed record WorkflowApprovalResponse
{
	/// <summary>Gets the approval's identifier, which a decision names.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the instance that asked.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution that asked. A decision is only good for this one.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the event id of the request in that execution's history.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	public required string Description { get; init; }

	/// <summary>Gets when the approval was asked for.</summary>
	public required DateTimeOffset RequestedAt { get; init; }

	/// <summary>Gets when the approval expires.</summary>
	public required DateTimeOffset ExpiresAt { get; init; }

	/// <summary>Gets where the approval stands, as its published name: <c>Pending</c>, <c>Approved</c>, <c>Denied</c>, <c>TimedOut</c> or <c>Closed</c>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Status { get; init; }

	/// <summary>Gets the reason given with the decision, when one was.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets who decided, or <see langword="null"/> while pending, after an expiry or a close, or when nobody was named.</summary>
	public string? DecidedBy { get; init; }

	/// <summary>Gets when the approval stopped being pending, or <see langword="null"/> while it is.</summary>
	public DateTimeOffset? CompletedAt { get; init; }
}
