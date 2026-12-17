// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>
/// A workflow instance as this API reports it.
/// </summary>
/// <remarks>
/// <strong>Mapped from <see cref="WorkflowSnapshot"/> rather than reusing it, deliberately.</strong> The engine
/// model carries <c>[JsonPropertyName]</c> pins that fix its persisted wire names — <c>Instance</c>
/// serializes as <c>orchestrationInstance</c>, <c>Parent</c> as <c>parentInstance</c>, <c>Status</c> as
/// <c>orchestrationStatus</c>, and — worst of the four — <c>CustomStatus</c> as plain <c>status</c>, so the two
/// status fields read as each other's. Reusing the type would publish all of that into the public contract and
/// into three generated clients, permanently and un-renameably. The mapping cost is one method; the alternative
/// is a wire format nobody chose.
/// </remarks>
internal sealed record WorkflowInstanceResponse
{
	/// <summary>Gets the instance identifier.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier of the execution generation this describes.</summary>
	public string? ExecutionId { get; init; }

	/// <summary>Gets the registered workflow name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the instance's runtime status.</summary>
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets the workflow-published custom status, already serialized.</summary>
	public string? CustomStatus { get; init; }

	/// <summary>Gets the instance's tags.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets when this instance was created.</summary>
	public required DateTime CreatedTime { get; init; }

	/// <summary>Gets when this instance last changed.</summary>
	public required DateTime LastUpdatedTime { get; init; }

	/// <summary>Gets when this instance completed, when it has.</summary>
	public DateTime? CompletedTime { get; init; }

	/// <summary>Gets the instance's input, already serialized.</summary>
	/// <remarks>
	/// Surfaced as a string and never re-parsed. The engine does not guarantee this is JSON — it is whatever the
	/// configured payload serializer wrote — so parsing it here would corrupt a payload this API only forwards.
	/// </remarks>
	public string? Input { get; init; }

	/// <summary>Gets the instance's output, already serialized.</summary>
	/// <remarks>See <see cref="Input"/>: forwarded verbatim, never re-parsed.</remarks>
	public string? Output { get; init; }

	/// <summary>Gets the instance id of the parent workflow, when this is a sub-workflow.</summary>
	public string? ParentInstanceId { get; init; }

	/// <summary>Gets the execution id of the parent workflow that created this one, when this is a sub-workflow.</summary>
	public string? ParentExecutionId { get; init; }

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> if it started as soon as claimed.</summary>
	public DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets a value indicating whether this instance is hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets why this execution failed, when it did.</summary>
	/// <remarks>Reported by the single-instance and execution reads only, never by the list. See <see cref="ListRow"/>.</remarks>
	public WorkflowFailureResponse? FailureDetails { get; init; }

	/// <summary>Maps an engine snapshot onto a list row, which never says why an instance failed.</summary>
	/// <param name="snapshot">The snapshot to map.</param>
	/// <returns>The mapped row.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The list has its own policy. Failure messages and stack traces are for callers who may read an instance, whatever
	/// a store's query happens to return.
	/// </remarks>
	public static WorkflowInstanceResponse ListRow(WorkflowSnapshot snapshot) => From(snapshot) with { FailureDetails = null };

	/// <summary>Maps an engine snapshot onto this API's shape.</summary>
	/// <param name="snapshot">The snapshot to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public static WorkflowInstanceResponse From(WorkflowSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		return new WorkflowInstanceResponse
		{
			InstanceId = snapshot.Instance.InstanceId,
			ExecutionId = snapshot.Instance.ExecutionId,
			Name = snapshot.Name,
			Version = snapshot.Version,
			Status = snapshot.Status,
			CustomStatus = snapshot.CustomStatus,
			Tags = snapshot.Tags,
			CreatedTime = snapshot.CreatedTime,
			LastUpdatedTime = snapshot.LastUpdatedTime,
			CompletedTime = snapshot.CompletedTime,
			Input = snapshot.Input,
			Output = snapshot.Output,
			ParentInstanceId = snapshot.Parent?.Instance?.InstanceId,
			ParentExecutionId = snapshot.Parent?.Instance?.ExecutionId,
			ScheduledStartTime = snapshot.ScheduledStartTime,
			IsHidden = snapshot.IsHidden,
			FailureDetails = WorkflowFailureResponse.From(snapshot.FailureDetails),
		};
	}
}
