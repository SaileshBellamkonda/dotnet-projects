// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>Provides <see cref="Exception"/> extensions for reaching a failure's structured detail uniformly.</summary>
public static class ExceptionExtensions
{
	/// <summary>
	/// Gets the <see cref="FailureDetails"/> describing <paramref name="exception"/>, however it arrived.
	/// </summary>
	/// <param name="exception">The exception to describe.</param>
	/// <returns>
	/// <see cref="StepFailedException.FailureDetails"/> or <see cref="SubWorkflowFailedException.FailureDetails"/>
	/// when <paramref name="exception"/> is one of those and already carries one; otherwise
	/// <see cref="FailureDetails.FromException(Exception)"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Lets a <see cref="StepRetryPolicy.ShouldRetry"/> predicate call <c>exception.GetFailureDetails().IsCausedBy&lt;T&gt;()</c>
	/// against any caught exception uniformly, rather than special-casing <see cref="StepFailedException"/> and
	/// <see cref="SubWorkflowFailedException"/> itself. Reusing an already-attached <see cref="FailureDetails"/>
	/// instead of re-wrapping preserves its original <see cref="FailureDetails.InnerFailure"/> chain — see those
	/// two exception types' own remarks for why re-wrapping would lose it.
	/// </remarks>
	public static FailureDetails GetFailureDetails(this Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception switch
		{
			StepFailedException stepFailed => stepFailed.FailureDetails ?? FailureDetails.FromException(exception),
			SubWorkflowFailedException subWorkflowFailed => subWorkflowFailed.FailureDetails ?? FailureDetails.FromException(exception),
			_ => FailureDetails.FromException(exception),
		};
	}
}
