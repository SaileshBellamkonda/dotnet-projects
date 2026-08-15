// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// One approval as a store reports it: what was asked and what became of it.
/// </summary>
public sealed record WorkflowApproval
{
	/// <summary>Gets what the workflow asked for.</summary>
	public required WorkflowApprovalRequest Request { get; init; }

	/// <summary>Gets where the approval stands.</summary>
	public required WorkflowApprovalStatus Status { get; init; }

	/// <summary>Gets the reason given with the decision, or <see langword="null"/> if none was. A <see cref="WorkflowApprovalStatus.Denied"/> approval always carries one.</summary>
	/// <remarks>Also recorded in the instance's history, which anyone allowed to read the instance can see: put no secret in it.</remarks>
	public string? Reason { get; init; }

	/// <summary>Gets who decided, or <see langword="null"/> while pending, after an expiry or a close, or when the resolver named nobody.</summary>
	/// <remarks>Also recorded in the instance's history, which anyone allowed to read the instance can see.</remarks>
	public string? DecidedBy { get; init; }

	/// <summary>Gets the UTC instant the approval stopped being pending, or <see langword="null"/> while it is.</summary>
	public DateTime? CompletedAt { get; init; }
}
