// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A call to make on a durable entity, whose reply the caller wants.</summary>
public sealed record CallEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input.</summary>
	public JsonElement? Input { get; init; }
}
