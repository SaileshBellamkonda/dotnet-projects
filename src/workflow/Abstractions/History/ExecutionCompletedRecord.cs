// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance's execution finished, successfully or otherwise.
/// </summary>
/// <remarks>
/// <see cref="ContinueAsNewRecord"/> inherits from this class rather than <see cref="WorkflowEvent"/> directly,
/// because a continue-as-new transition carries the same result/status/failure-detail surface as an ordinary
/// completion.
/// </remarks>
public class ExecutionCompletedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionCompleted;

	/// <summary>Gets the serialized output this execution produced, or <see langword="null"/> if none was produced.</summary>
	public string? Result { get; init; }

	/// <summary>Gets this execution's final lifecycle status.</summary>
	/// <remarks>
	/// The <c>[JsonPropertyName]</c> pin keeps the wire field name <c>orchestrationStatus</c>, which the wire
	/// goldens fix.
	/// </remarks>
	[JsonPropertyName("orchestrationStatus")]
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets the details of the failure that ended this execution, if it ended in failure.</summary>
	public FailureDetails? FailureDetails { get; init; }
}
