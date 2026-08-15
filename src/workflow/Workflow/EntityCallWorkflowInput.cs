// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>The call the built-in entity call workflow makes: its input.</summary>
/// <remarks>
/// The workflow reads it with <see cref="JsonPayloadSerializer.Default"/> whatever payload serializer the worker uses, so
/// serialize it with that one. Its output is the entity's reply exactly as the entity's worker stored it.
/// </remarks>
public sealed record EntityCallWorkflowInput
{
	/// <summary>Gets the entity to call, as an <c>@name@key</c> instance id.</summary>
	public required string EntityId { get; init; }

	/// <summary>Gets the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input, passed on as the JSON text it holds.</summary>
	public JsonElement? Input { get; init; }
}
