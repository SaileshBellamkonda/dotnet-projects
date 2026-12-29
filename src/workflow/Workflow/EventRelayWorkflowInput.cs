// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>The event the built-in event relay workflow sends: its input.</summary>
/// <remarks>
/// The workflow reads it with <see cref="JsonPayloadSerializer.Default"/> whatever payload serializer the worker uses, so
/// serialize it with that one.
/// <para>
/// It chooses the instance that receives the event. Start the relay only from trusted host code that chose that target
/// itself, never with a target taken from a caller, and start it hidden with <see cref="StartWorkflowOptions.IsHidden"/>.
/// </para>
/// </remarks>
public sealed record EventRelayWorkflowInput
{
	/// <summary>Gets the id of the workflow instance that receives the event. An entity id is refused.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the name of the event.</summary>
	public required string EventName { get; init; }

	/// <summary>Gets the payload of the event, passed on as the JSON text it holds.</summary>
	public JsonElement? Data { get; init; }
}
