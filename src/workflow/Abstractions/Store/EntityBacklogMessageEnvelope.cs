// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One message queued against an entity, as the store holds it: an opaque serialized payload plus the timing a
/// backlog listing needs to display.
/// </summary>
/// <remarks>
/// A distinct type from <see cref="WorkflowMessageEnvelope"/>, deliberately — that type is shaped for the claim
/// path (id + payload only, nothing else a checkpoint needs) and carries no timestamps. This one is read-only and
/// display-oriented, so it carries the timestamps a backlog view needs and nothing a claim would.
/// </remarks>
public sealed record EntityBacklogMessageEnvelope
{
	/// <summary>Gets the store-assigned identifier of this message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the serialized message, opaque to the store.</summary>
	public required string Payload { get; init; }

	/// <summary>Gets when this message becomes deliverable.</summary>
	public required DateTimeOffset AvailableAt { get; init; }

	/// <summary>Gets when this message was enqueued.</summary>
	public required DateTimeOffset CreatedAt { get; init; }
}
