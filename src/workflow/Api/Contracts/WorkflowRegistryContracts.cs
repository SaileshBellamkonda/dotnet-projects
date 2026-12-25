// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>One worker serving a task hub.</summary>
internal sealed record WorkerResponse
{
	/// <summary>Gets the id the worker is listed under, which often holds its host name.</summary>
	public required string WorkerId { get; init; }

	/// <summary>Gets how often the worker sends a heartbeat.</summary>
	public required TimeSpan HeartbeatInterval { get; init; }

	/// <summary>Gets when the worker last registered.</summary>
	public required DateTimeOffset RegisteredAt { get; init; }

	/// <summary>Gets when the worker was last heard from.</summary>
	public required DateTimeOffset LastHeartbeatAt { get; init; }

	/// <summary>Gets whether the worker has been silent for more than three heartbeat intervals.</summary>
	public required bool IsStale { get; init; }

	/// <summary>Gets the workflows and entities the worker runs.</summary>
	public required IReadOnlyList<WorkerDefinitionResponse> Definitions { get; init; }

	/// <summary>Maps a listed worker onto this API's shape.</summary>
	/// <param name="worker">The worker to map.</param>
	/// <returns>The worker as this API reports it.</returns>
	public static WorkerResponse From(WorkflowWorkerInfo worker)
	{
		ArgumentNullException.ThrowIfNull(worker);

		return new WorkerResponse
		{
			WorkerId = worker.WorkerId,
			HeartbeatInterval = worker.HeartbeatInterval,
			RegisteredAt = new DateTimeOffset(DateTime.SpecifyKind(worker.RegisteredAt, DateTimeKind.Utc)),
			LastHeartbeatAt = new DateTimeOffset(DateTime.SpecifyKind(worker.LastHeartbeatAt, DateTimeKind.Utc)),
			IsStale = worker.IsStale,
			Definitions =
			[
				.. worker.Definitions.Select(static definition => new WorkerDefinitionResponse
				{
					Kind = definition.Kind.ToString(),
					Name = definition.Name,
					Version = definition.Version,
				}),
			],
		};
	}
}

/// <summary>One workflow or entity a worker runs.</summary>
internal sealed record WorkerDefinitionResponse
{
	/// <summary>Gets what it is: <c>Workflow</c> or <c>Entity</c>.</summary>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }
}

/// <summary>A workflow, entity or step some healthy worker of the task hub can run.</summary>
internal sealed record DefinitionResponse
{
	/// <summary>
	/// Gets what it is: <c>Workflow</c>, which can be started, <c>Entity</c>, which can be signalled and called, or
	/// <c>Step</c>, which a workflow schedules.
	/// </summary>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the JSON Schema of its input, absent when none is known.</summary>
	public JsonElement? InputSchema { get; init; }

	/// <summary>Gets the JSON Schema of its result, absent when none is known.</summary>
	public JsonElement? OutputSchema { get; init; }

	/// <summary>Gets the short name to show for it, absent when it has none.</summary>
	public string? Label { get; init; }

	/// <summary>Gets what it does, absent when nothing says.</summary>
	public string? Description { get; init; }

	/// <summary>Gets how many healthy workers run it.</summary>
	public required int WorkerCount { get; init; }
}
