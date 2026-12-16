// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A decision on an approval.</summary>
public sealed record DecideApprovalRequest
{
	/// <summary>Gets the decision, by its published name: <c>Approve</c> or <c>Deny</c>.</summary>
	public required string Decision { get; init; }

	/// <summary>Gets why. Required to deny, optional to approve.</summary>
	/// <remarks>Recorded in the instance's history, which anyone allowed to read the instance can see: put no secret in it.</remarks>
	public string? Reason { get; init; }
}
