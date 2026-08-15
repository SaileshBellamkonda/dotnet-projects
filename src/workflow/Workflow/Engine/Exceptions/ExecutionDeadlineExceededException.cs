// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown when a workflow execution — set via <see cref="WorkflowRunContext.SetDeadline"/> or
/// <see cref="StartWorkflowOptions.Deadline"/> — does not finish before its deadline.
/// </summary>
/// <remarks>
/// A <see cref="TimeoutException"/>, not a bespoke type, for the same reason as <see cref="StepDeadlineExceededException"/>:
/// <see cref="FailureDetails.FromException(Exception)"/>'s own classification (<c>TimeoutException => FailureCategory.Transient</c>)
/// applies automatically, which is the right default for an execution that merely ran long — an ordinary,
/// rewindable <see cref="WorkflowStatus.Failed"/> completion, not a special status. Unlike a step's own deadline,
/// there is no in-flight call to carry as an inner exception: the deadline fires independently of whatever the
/// body is doing, or blocked on, when it does.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce a timeout with no context on which deadline was exceeded.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class ExecutionDeadlineExceededException : TimeoutException
{
	/// <summary>Initializes a new instance of the <see cref="ExecutionDeadlineExceededException"/> class.</summary>
	/// <param name="deadline">The UTC instant the execution was required to finish by.</param>
	public ExecutionDeadlineExceededException(DateTime deadline)
		: base($"The workflow execution did not finish before its deadline of {deadline:O}.")
	{
	}
}
