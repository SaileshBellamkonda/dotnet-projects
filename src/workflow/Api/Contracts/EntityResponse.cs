// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>A durable entity as this API reports it.</summary>
internal sealed record EntityResponse
{
	/// <summary>Gets the entity's full instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the entity's name, when the id could be parsed.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the entity's key, when the id could be parsed.</summary>
	public string? Key { get; init; }

	/// <summary>Gets when this entity last changed.</summary>
	public required DateTime LastModifiedTime { get; init; }

	/// <summary>Gets the entity's state, already serialized, when it was requested.</summary>
	/// <remarks>
	/// <see langword="null"/> is ambiguous at the source and stays ambiguous here: it means either "state was not
	/// requested" or "this entity has no state". A caller distinguishes them by knowing what it asked for.
	/// </remarks>
	public string? State { get; init; }

	/// <summary>Gets the instance id holding the entity's critical section, or <see langword="null"/> when unlocked.</summary>
	public string? LockedBy { get; init; }

	/// <summary>Gets the number of operations still waiting to be applied.</summary>
	public int BacklogQueueSize { get; init; }

	/// <summary>Maps entity metadata onto this API's shape.</summary>
	/// <param name="metadata">The metadata to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="metadata"/> is <see langword="null"/>.</exception>
	public static EntityResponse From(WorkflowEntityMetadata metadata)
	{
		ArgumentNullException.ThrowIfNull(metadata);

		_ = EntityInstanceId.TryParse(metadata.InstanceId, out string? name, out string? key);

		return new EntityResponse
		{
			InstanceId = metadata.InstanceId,
			Name = name,
			Key = key,
			LastModifiedTime = metadata.LastModifiedTime,
			State = metadata.State,
			LockedBy = metadata.LockedBy,
			BacklogQueueSize = metadata.BacklogQueueSize,
		};
	}
}
