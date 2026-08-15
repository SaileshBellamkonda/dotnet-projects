// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown by <see cref="StepDispatcher"/> when a step attempt does not finish within its
/// <see cref="Command.ScheduleStepAction.AttemptTimeout"/>.
/// </summary>
/// <remarks>
/// A <see cref="TimeoutException"/>, not a bespoke type, specifically so <see cref="FailureDetails.FromException(Exception)"/>'s
/// own classification (<c>TimeoutException => FailureCategory.Transient</c>) applies automatically — a step that
/// merely ran long is exactly the kind of failure a workflow's ordinary retry composition should treat as
/// transient, the same as a dependency timeout the step itself might have thrown. The step's own cancellation
/// exception, if it threw one in response to <see cref="StepRunContext.CancellationToken"/> firing, travels as the
/// inner exception, so <see cref="FailureDetails.InnerFailure"/> preserves it.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce a timeout with no context on which step or attempt timeout was exceeded.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class StepTimeoutException : TimeoutException
{
	/// <summary>Initializes a new instance of the <see cref="StepTimeoutException"/> class.</summary>
	/// <param name="message">Describes which step and attempt timeout were exceeded.</param>
	/// <param name="innerException">The step's own exception in response to the timeout firing, if it threw one.</param>
	public StepTimeoutException(string message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
