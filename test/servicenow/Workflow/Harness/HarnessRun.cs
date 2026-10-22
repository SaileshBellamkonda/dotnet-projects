// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Harness;

/// <summary>
/// The outcome of one workflow run in the harness.
/// </summary>
/// <typeparam name="TOutput">The result type of the workflow.</typeparam>
/// <param name="Instance">The identity of the last execution generation the instance ran as.</param>
/// <param name="Status">The final lifecycle status of the last execution generation.</param>
/// <param name="RawOutput">The serialized output, or <see langword="null"/> when the workflow did not complete successfully.</param>
/// <param name="Output">The deserialized result, or <see langword="null"/> when the workflow did not complete successfully.</param>
/// <param name="FailureDetails">The details of the failure that ended the run, if it ended in failure.</param>
internal sealed record HarnessRun<TOutput>(WorkflowInstanceId Instance, WorkflowStatus Status, string? RawOutput, TOutput? Output, FailureDetails? FailureDetails)
	where TOutput : class
{
	/// <summary>
	/// Gets the result of a completed run.
	/// </summary>
	/// <value>The result.</value>
	/// <exception cref="InvalidOperationException">The instance ended in a status other than completed; the message carries the status and the failure message.</exception>
	public TOutput Result => Output ?? throw new InvalidOperationException($"The workflow ended as {Status}: {FailureDetails?.ErrorMessage ?? RawOutput}");
}
