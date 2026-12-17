// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>The data of one <c>change</c> event of the events streams: an instance changed.</summary>
/// <remarks>
/// Names the instance and execution and says nothing of the change itself: the reader reads what it shows afterwards.
/// The <c>resync</c> event carries no instance and so no such record.
/// </remarks>
internal sealed record WorkflowChangeResponse
{
	/// <summary>Gets the instance that changed.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution of the instance the change belongs to.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets what happened, as the name of a <see cref="WorkflowChangeKind"/>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>: a kind added later must not break a reader.</remarks>
	public required string Kind { get; init; }

	/// <summary>Maps a signal of the change feed onto this API's shape.</summary>
	/// <param name="change">The signal to map, which is not <see cref="WorkflowChangeKind.ResyncRequired"/>.</param>
	/// <returns>The signal as this API reports it.</returns>
	public static WorkflowChangeResponse From(WorkflowChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		return new WorkflowChangeResponse
		{
			InstanceId = change.InstanceId,
			ExecutionId = change.ExecutionId,
			Kind = change.Kind.ToString(),
		};
	}
}
