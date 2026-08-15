// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Exceptions;

/// <summary>
/// Thrown <em>by</em> step code to declare exactly how its failure should be reported to the workflow.
/// </summary>
/// <remarks>
/// <para>
/// Easily confused with <see cref="StepFailedException"/>, so the distinction is worth stating: this one is
/// thrown <em>by</em> a step, outward, to control its own <see cref="FailureDetails"/>;
/// <see cref="StepFailedException"/> is thrown <em>into</em> a workflow, later, when it awaits a step that
/// already failed. Present tense versus past tense.
/// </para>
/// <para>
/// It is also the one step exception that travels <em>through</em> the dispatch middleware chain. Every other
/// exception a step throws is captured inside the pipeline's terminal stage, so middleware sees a normal return.
/// That asymmetry is deliberate and observable — middleware written to inspect step failures must handle both.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The failure-details-carrying constructor is the point of this type; a parameterless or details-free overload would produce an instance that cannot do the one job it exists for.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "See CA1032 suppression above — same reasoning.")]
public sealed class StepFailureException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="StepFailureException"/> class.</summary>
	/// <param name="message">A short, human-readable failure reason.</param>
	/// <param name="failureDetails">The structured failure detail the workflow should observe, if any.</param>
	public StepFailureException(string message, FailureDetails? failureDetails)
		: base(message) => FailureDetails = failureDetails;

	/// <summary>Initializes a new instance of the <see cref="StepFailureException"/> class.</summary>
	/// <param name="message">A short, human-readable failure reason.</param>
	/// <param name="innerException">The underlying exception that caused this failure.</param>
	public StepFailureException(string message, Exception innerException)
		: base(message, innerException) => FailureDetails = FailureDetails.FromException(innerException);

	/// <summary>Gets the structured failure detail declared by the step, if any.</summary>
	/// <remarks>
	/// When present the dispatcher reports it verbatim rather than deriving details from this exception —
	/// re-deriving would flatten whatever the step deliberately described into this exception's own type and
	/// message.
	/// </remarks>
	public FailureDetails? FailureDetails { get; }
}
