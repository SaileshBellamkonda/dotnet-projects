// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// A finished workflow execution: its final snapshot, its deserialized result, and the parsed history of the execution.
/// </summary>
/// <typeparam name="TResult">The result type of the workflow.</typeparam>
/// <param name="Snapshot">The final snapshot.</param>
/// <param name="Result">The result, or <see langword="default"/> when the workflow did not complete.</param>
/// <param name="History">The parsed history of the execution.</param>
internal sealed record WorkflowRun<TResult>(WorkflowSnapshot Snapshot, TResult? Result, WorkflowHistory History)
{
	/// <summary>Gets the instance id.</summary>
	public string InstanceId => Snapshot.Instance.InstanceId;

	/// <summary>Gets the result, failing the test with the workflow's failure output when it did not complete with one.</summary>
	public TResult Completed => Snapshot.Status == WorkflowStatus.Completed && Result is not null
		? Result
		: throw new Xunit.Sdk.XunitException($"Workflow {InstanceId} ended {Snapshot.Status}, not Completed. Output: {Snapshot.Output}");
}
