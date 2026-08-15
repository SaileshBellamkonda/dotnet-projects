// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One history event as the store holds it: an opaque serialized payload plus its position in the execution's
/// history.
/// </summary>
/// <remarks>
/// An <em>envelope</em>, not a mirror of <see cref="History.WorkflowEvent"/>. The store never looks inside
/// <see cref="Payload"/> — it persists it as an opaque blob and orders by <see cref="SequenceNumber"/> — so
/// giving the SPI a live event object would force every provider to depend on the engine's serializer rather
/// than on the one contract it actually needs. Serialization happens above this boundary; see
/// <see cref="IWorkflowStore"/> for where the line is drawn and why some neighbouring members do carry live
/// model types.
/// </remarks>
public sealed record WorkflowHistoryEnvelope
{
	/// <summary>Gets this event's zero-based position within its execution's history.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the serialized event, opaque to the store.</summary>
	public required string Payload { get; init; }
}
