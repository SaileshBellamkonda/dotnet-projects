// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The result of running a step: the response to enqueue for its workflow, and the claim to consume.
/// </summary>
/// <remarks>
/// Both halves are one atomic act. Enqueuing the response without consuming the claim would rerun the step on
/// redelivery; consuming without enqueuing would leave the workflow waiting on a step that already ran.
/// </remarks>
public sealed record StepCompletion
{
	/// <summary>Gets the identifier of the claimed message being completed.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the lease token proving ownership of that claim.</summary>
	public required string LockToken { get; init; }

	/// <summary>Gets the response message to deliver back to the scheduling workflow.</summary>
	public required WorkflowOutboundMessage Response { get; init; }
}
