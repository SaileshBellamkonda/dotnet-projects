// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What became of one start of a schedule.</summary>
public sealed record WorkflowScheduleStartResponse
{
	/// <summary>Gets the id of the instance.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the outcome as its published name: <c>Created</c>, or <c>AlreadyStarted</c> when the instance existed.</summary>
	public required string Status { get; init; }
}
