// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// A queryable, persisted snapshot of one workflow execution's current state.
/// </summary>
/// <remarks>
/// What a storage provider's query/purge surface returns — the state half of <c>IWorkflowStore</c>. A property
/// whose C# name differs from the wire golden's field name carries an explicit <c>[JsonPropertyName]</c> pin
/// reproducing it (<c>test/workflow/Goldens/WorkflowSnapshot.json</c>);
/// every other property already camelCases to the golden's field name with no pin needed.
/// </remarks>
public sealed record WorkflowSnapshot
{
	/// <summary>Gets the workflow instance and execution this snapshot describes.</summary>
	[JsonPropertyName("orchestrationInstance")]
	public required WorkflowInstanceId Instance { get; init; }

	/// <summary>Gets the parent workflow that created this instance, if it is a sub-workflow.</summary>
	[JsonPropertyName("parentInstance")]
	public ParentWorkflowInfo? Parent { get; init; }

	/// <summary>Gets the workflow's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow's registered version.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the user-supplied, queryable key/value tags attached to this instance.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether the instance is hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent. The flag belongs to the instance, so every
	/// execution of it reports the same value. The wire form carries it only when it is <see langword="true"/>.
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the instance, or <see langword="null"/> when it has none or the store does not report it.</summary>
	/// <remarks>
	/// The tenant id the host set. It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>, which the wire form
	/// leaves out.
	/// </remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }

	/// <summary>Gets this execution's current lifecycle status.</summary>
	[JsonPropertyName("orchestrationStatus")]
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets the free-form, workflow-set custom status text, or <see langword="null"/> if none was set.</summary>
	/// <remarks>
	/// Distinct from <see cref="Status"/>'s lifecycle enum — it is named <see cref="CustomStatus"/> to avoid
	/// colliding with this type's own <see cref="Status"/>; the <c>[JsonPropertyName]</c> pin keeps its wire name
	/// <c>status</c>.
	/// </remarks>
	[JsonPropertyName("status")]
	public string? CustomStatus { get; init; }

	/// <summary>Gets the names of the events this execution is waiting to receive, or <see langword="null"/> when that is not known.</summary>
	/// <remarks>
	/// Empty is not the same as <see langword="null"/>: it says that no event is awaited. Each workflow turn publishes
	/// the names of its <c>ReceiveEvent</c> calls that are still unanswered, one entry per name whatever its casing, and
	/// none once the execution has finished. A wait made any other way, such as through <c>OnEvent</c>, is not seen, and a
	/// receive the workflow stopped awaiting without canceling it, such as the loser of a <c>Task.WhenAny</c>, stays
	/// listed, since it would still take the next event of that name.
	/// <para>
	/// <see langword="null"/> before an execution's first turn, after a rewind until the new execution's first turn, when
	/// the last turn ran on a worker that does not publish the names, for a durable entity, and in a query result. A
	/// store reports none for an execution another one has superseded.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string>? PendingEvents { get; init; }

	/// <summary>Gets the UTC instant this execution was created.</summary>
	public DateTime CreatedTime { get; init; }

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> to start immediately.</summary>
	/// <remarks>
	/// A start deferred into the future: the instance exists and is queryable, but no work is dispatched until
	/// this passes. <see langword="null"/> — the ordinary case — means it started as soon as it was claimed.
	/// </remarks>
	public DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets how many executions this instance has had before this one, or <see langword="null"/> if the store does not track it.</summary>
	/// <remarks>
	/// Increments on every transition that mints a new execution — continue-as-new and rewind — so it is the
	/// cheap way to see how far a long-running instance has chained without reading every execution's state.
	/// </remarks>
	public int? Generation { get; init; }

	/// <summary>Gets the UTC instant this execution's state was last updated.</summary>
	public DateTime LastUpdatedTime { get; init; }

	/// <summary>Gets the UTC instant this execution finished, or <see langword="null"/> while still running.</summary>
	public DateTime? CompletedTime { get; init; }

	/// <summary>Gets the serialized input this execution started with.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the serialized output this execution produced, once completed.</summary>
	public string? Output { get; init; }

	/// <summary>Gets the details of the failure that ended this execution, if it ended in failure.</summary>
	public FailureDetails? FailureDetails { get; init; }

	/// <summary>Gets the compressed size, in bytes, of this execution's persisted history, when compression is in use.</summary>
	public long CompressedSize { get; init; }

	/// <summary>Gets the size, in bytes, of this execution's persisted history.</summary>
	public long Size { get; init; }
}
