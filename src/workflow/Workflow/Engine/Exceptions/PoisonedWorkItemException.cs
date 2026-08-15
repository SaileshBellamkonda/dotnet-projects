// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// The well-known failure recorded against a workflow, step, or entity that was failed outright after exceeding
/// its configured maximum delivery attempts, rather than being retried again.
/// </summary>
/// <remarks>
/// Never thrown and caught the way <see cref="WorkAbortedException"/> or <see cref="StepFailureException"/> are —
/// it exists so every poison completion's recorded error type carries the same, greppable identity regardless of
/// which dispatcher or binding produced it, the same way an ordinary failure's error type names whatever exception
/// actually escaped user code. Construct one, read its <see cref="Exception.Message"/> and
/// <see cref="object.GetType"/>, and discard it.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce a poison marker carrying no explanation of why the work item was failed, which is the only diagnostic this type offers.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class PoisonedWorkItemException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="PoisonedWorkItemException"/> class.</summary>
	/// <param name="message">Why the work item was failed outright.</param>
	public PoisonedWorkItemException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PoisonedWorkItemException"/> class.</summary>
	/// <param name="message">Why the work item was failed outright.</param>
	/// <param name="innerException">The failure that kept recurring across every delivery attempt.</param>
	public PoisonedWorkItemException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
