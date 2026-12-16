// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A durable entity as the REST API reports it.</summary>
public sealed record EntityResponse
{
	/// <summary>Gets the entity's full instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the entity's name, when the id could be parsed.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the entity's key, when the id could be parsed.</summary>
	public string? Key { get; init; }

	/// <summary>Gets when this entity last changed.</summary>
	public required DateTimeOffset LastModifiedTime { get; init; }

	/// <summary>Gets the entity's state, already serialized, when it was requested.</summary>
	public string? State { get; init; }

	/// <summary>Gets the instance id holding the entity's critical section, or <see langword="null"/> when unlocked.</summary>
	public string? LockedBy { get; init; }

	/// <summary>Gets the number of operations still waiting to be applied.</summary>
	public int BacklogQueueSize { get; init; }
}
