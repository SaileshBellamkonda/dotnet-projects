// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One queued inbound message as the store holds it: an opaque serialized payload plus the identifier a
/// checkpoint uses to consume it.
/// </summary>
/// <remarks>
/// An envelope rather than a live <see cref="WorkflowMessage"/>, for the reason given on
/// <see cref="WorkflowHistoryEnvelope"/>. <see cref="MessageId"/> is what makes consumption exactly-once: a
/// checkpoint names the ids it consumed, so redelivery after a crash cannot double-apply them.
/// </remarks>
public sealed record WorkflowMessageEnvelope
{
	/// <summary>Gets the store-assigned identifier a checkpoint cites to consume this message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the serialized message, opaque to the store.</summary>
	public required string Payload { get; init; }
}
