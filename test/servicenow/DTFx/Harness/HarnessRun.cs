// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;

namespace GoldBull.ServiceNow.DTFx.Harness;

/// <summary>
/// The outcome of one orchestration run in the harness.
/// </summary>
/// <typeparam name="TOutput">The result type of the orchestration.</typeparam>
/// <param name="State">The final state of the instance.</param>
/// <param name="Output">The deserialized result, or <see langword="null"/> when the instance did not complete.</param>
internal sealed record HarnessRun<TOutput>(OrchestrationState State, TOutput? Output)
	where TOutput : class
{
	/// <summary>
	/// Gets the instance that ran.
	/// </summary>
	/// <value>The orchestration instance, including its execution id.</value>
	public OrchestrationInstance Instance => State.OrchestrationInstance;

	/// <summary>
	/// Gets the result of a completed run.
	/// </summary>
	/// <value>The result.</value>
	/// <exception cref="InvalidOperationException">The instance ended in a state other than completed; the message carries the state and its output.</exception>
	public TOutput Result => Output ?? throw new InvalidOperationException($"The orchestration ended as {State.OrchestrationStatus}: {State.Output}");
}
