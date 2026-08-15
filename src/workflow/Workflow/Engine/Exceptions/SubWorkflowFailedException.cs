// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown into a workflow's execution when a sub-workflow instance it awaited failed.
/// </summary>
/// <remarks>
/// Carries the same structured-failure-reuse
/// behavior as <see cref="StepFailedException"/> — see its remarks.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "This exception is only ever constructed internally, from a failed sub-workflow's schedule id/name/version/failure details — the standard parameterless/message-only constructors would have nothing meaningful to populate those from.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class SubWorkflowFailedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="SubWorkflowFailedException"/> class.</summary>
	/// <param name="scheduleId">The <see cref="WorkflowEvent.EventId"/> of the <see cref="SubWorkflowCreatedRecord"/> this failure corresponds to.</param>
	/// <param name="name">The failed sub-workflow's registered name.</param>
	/// <param name="version">The failed sub-workflow's registered version.</param>
	/// <param name="reason">A short, human-readable failure reason.</param>
	/// <param name="failureDetails">The structured details of the failure, if available.</param>
	public SubWorkflowFailedException(int scheduleId, string name, string? version, string reason, FailureDetails? failureDetails)
		: base(reason)
	{
		ScheduleId = scheduleId;
		Name = name;
		Version = version;
		FailureDetails = failureDetails;
	}

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="SubWorkflowCreatedRecord"/> this failure corresponds to.</summary>
	public int ScheduleId { get; }

	/// <summary>Gets the failed sub-workflow's registered name.</summary>
	public string Name { get; }

	/// <summary>Gets the failed sub-workflow's registered version.</summary>
	public string? Version { get; }

	/// <summary>Gets the structured details of the failure, if available.</summary>
	public FailureDetails? FailureDetails { get; }
}
