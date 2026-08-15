// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown by a step client created with <see cref="StepCallOptions.TotalTimeout"/> when that call — every
/// attempt and retry combined — does not finish before the deadline.
/// </summary>
/// <remarks>
/// A <see cref="TimeoutException"/>, not a bespoke type, for the same reason as <see cref="StepTimeoutException"/>:
/// <see cref="FailureDetails.FromException(Exception)"/>'s own classification (<c>TimeoutException => FailureCategory.Transient</c>)
/// applies automatically, which is the right default for a call that merely ran long. The step itself is not
/// canceled — it already carries real work a worker may have started — so this only reports that the workflow
/// stopped waiting on it; the step's own eventual result, whenever it arrives, is simply discarded.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce a timeout with no context on which deadline was exceeded.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class StepDeadlineExceededException : TimeoutException
{
	/// <summary>Initializes a new instance of the <see cref="StepDeadlineExceededException"/> class.</summary>
	/// <param name="totalTimeout">The configured <see cref="StepCallOptions.TotalTimeout"/> that elapsed.</param>
	/// <param name="innerException">The call's own cancellation exception, carried as the inner failure.</param>
	public StepDeadlineExceededException(TimeSpan totalTimeout, Exception? innerException)
		: base($"The step call did not finish within its total timeout of {totalTimeout}.", innerException)
	{
	}
}
