// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// A request to start a new workflow instance: the instance to create and the message that starts it.
/// </summary>
/// <remarks>
/// Instance creation and the start message are one atomic act, for the same reason
/// <see cref="WorkflowInstanceBootstrap"/> exists: a start message queued against an instance row that was never
/// written is unclaimable forever.
/// </remarks>
public sealed record CreateWorkflowRequest
{
	/// <summary>Gets the instance id to create.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution id of its first execution.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the creation timestamp to stamp on that execution.</summary>
	public required DateTime ExecutionCreatedAt { get; init; }

	/// <summary>Gets the registered name to run.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the registered version to run.</summary>
	public required string Version { get; init; }

	/// <summary>Gets the serialized start message, opaque to the store.</summary>
	public required string StartMessagePayload { get; init; }

	/// <summary>Gets the user-supplied, queryable key/value tags to attach to the instance, or <see langword="null"/> for none.</summary>
	/// <remarks>
	/// Named here as well as inside <see cref="StartMessagePayload"/>'s <see cref="History.ExecutionStartedRecord"/>
	/// -- deliberately duplicated, because the store indexes tags for querying without deserializing the opaque
	/// payload.
	/// </remarks>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets the UTC instant to defer the instance's first dispatch until, or <see langword="null"/> to make it claimable immediately.</summary>
	public DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets the statuses an existing instance with this id may be in for the request to proceed.</summary>
	/// <remarks>
	/// A permit list, not a reject list. If an instance with this id already exists and its status <em>is</em>
	/// listed, the store replaces it — discarding its history and queued messages — and starts the new run. If it
	/// exists in any status <em>not</em> listed, the store rejects the request with
	/// <see cref="Exceptions.WorkflowInstanceAlreadyExistsException"/>.
	/// <para>
	/// It follows that <strong>empty means "never replace an existing instance"</strong>: no status is permitted,
	/// so any existing instance blocks. That is the non-overwriting default, and it is what makes a retried start
	/// idempotent rather than spawning a second run.
	/// </para>
	/// </remarks>
	public required IReadOnlyList<WorkflowStatus> DedupeStatuses { get; init; }

	/// <summary>Gets a value indicating whether the instance is created hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances
	/// (<see cref="WorkflowQuery.IncludeHidden"/>), and is always returned by its id and among the children of its parent.
	/// A request that replaces an existing instance sets the flag to this value, whatever the replaced instance had.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key the instance is created with, or <see langword="null"/> when it has none.</summary>
	/// <remarks>A store keeps it with the instance and returns it on <see cref="WorkflowSnapshot.FairnessKey"/>. A request that replaces an existing instance sets it to this value. It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>.</remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
