// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// One claimed, in-flight unit of step dispatch work: the message carrying the step invocation to run.
/// </summary>
/// <remarks>
/// The trace context lives on the scheduling history record
/// (<see cref="History.StepScheduledRecord.TraceParent"/>), which this work item already carries in
/// <see cref="Message"/> — so there is nothing for a trace member here to add.
/// </remarks>
public sealed class StepWorkItem
{
	/// <summary>Gets or sets this work item's identifier, typically derived from <see cref="Message"/>.</summary>
	public required string Id { get; set; }

	/// <summary>Gets or sets the lease token proving ownership of this claim.</summary>
	/// <remarks>Presented back when the step's response is recorded, so a store can reject a worker whose lease has already been reassigned.</remarks>
	public string LockToken { get; set; } = string.Empty;

	/// <summary>Gets or sets the UTC instant this work item's lease expires.</summary>
	public DateTime LockedUntilUtc { get; set; }

	/// <summary>Gets or sets how many times this message has been claimed.</summary>
	/// <remarks>See <see cref="Store.StepClaim.DequeueCount"/>, which this is copied from at claim time.</remarks>
	public int DequeueCount { get; set; }

	/// <summary>Gets or sets the message carrying the step invocation this work item processes.</summary>
	public required WorkflowMessage Message { get; set; }
}
