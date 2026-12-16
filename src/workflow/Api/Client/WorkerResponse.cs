// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One worker serving a task hub.</summary>
public sealed record WorkerResponse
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
}
