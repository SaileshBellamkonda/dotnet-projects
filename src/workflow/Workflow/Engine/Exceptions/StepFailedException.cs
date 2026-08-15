// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown into a workflow's execution when a scheduled step task it awaited failed.
/// </summary>
/// <remarks>
/// Already carries its own <see cref="FailureDetails"/>,
/// so a workflow-level failure caused by an unhandled instance of this exception reuses that structured
/// detail directly rather than re-wrapping it via <see cref="FailureDetails.FromException(Exception)"/> —
/// re-wrapping would flatten the original step failure's type/stack trace into this exception's own message,
/// losing the <see cref="FailureDetails.InnerFailure"/> chain.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "This exception is only ever constructed internally, from a failed step's schedule id/name/version/failure details — the standard parameterless/message-only constructors would have nothing meaningful to populate those from.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class StepFailedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="StepFailedException"/> class.</summary>
	/// <param name="scheduleId">The <see cref="WorkflowEvent.EventId"/> of the <see cref="StepScheduledRecord"/> this failure corresponds to.</param>
	/// <param name="name">The failed step's registered name.</param>
	/// <param name="version">The failed step's registered version.</param>
	/// <param name="reason">A short, human-readable failure reason.</param>
	/// <param name="failureDetails">The structured details of the failure, if available.</param>
	public StepFailedException(int scheduleId, string name, string? version, string reason, FailureDetails? failureDetails)
		: base(reason)
	{
		ScheduleId = scheduleId;
		Name = name;
		Version = version;
		FailureDetails = failureDetails;
	}

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="StepScheduledRecord"/> this failure corresponds to.</summary>
	public int ScheduleId { get; }

	/// <summary>Gets the failed step's registered name.</summary>
	public string Name { get; }

	/// <summary>Gets the failed step's registered version.</summary>
	public string? Version { get; }

	/// <summary>Gets the structured details of the failure, if available.</summary>
	public FailureDetails? FailureDetails { get; }
}
