// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown to abandon the work item currently being dispatched without recording a failure against it.
/// </summary>
/// <remarks>
/// Used for any "stop processing and let the lease lapse" signal.
/// <para>
/// Distinct from every other failure path on purpose: a step that fails produces a failure record the workflow
/// observes and can handle, whereas an abort produces <em>no</em> record at all. The work item is simply released
/// back for another attempt, so this must only be thrown when the work genuinely was not performed — throwing it
/// after a side effect has already happened would silently duplicate that side effect on retry.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A parameterless overload would produce an abort signal carrying no explanation of why the work item was abandoned, which is the only diagnostic this type offers.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class WorkAbortedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="WorkAbortedException"/> class.</summary>
	/// <param name="message">Why the work item is being abandoned.</param>
	public WorkAbortedException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkAbortedException"/> class.</summary>
	/// <param name="message">Why the work item is being abandoned.</param>
	/// <param name="innerException">The underlying exception that caused the abort.</param>
	public WorkAbortedException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
