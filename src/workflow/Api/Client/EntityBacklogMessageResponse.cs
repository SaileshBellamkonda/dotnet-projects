// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One message queued against a durable entity, as reported by its backlog.</summary>
public sealed record EntityBacklogMessageResponse
{
	/// <summary>Gets the store-assigned identifier of this message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the event's discriminator, when it could be read.</summary>
	public string? EventType { get; init; }

	/// <summary>Gets when this message becomes deliverable.</summary>
	public required DateTimeOffset AvailableAt { get; init; }

	/// <summary>Gets when this message was enqueued.</summary>
	public required DateTimeOffset CreatedAt { get; init; }

	/// <summary>Gets the complete message exactly as it was stored.</summary>
	public JsonElement? Raw { get; init; }
}
