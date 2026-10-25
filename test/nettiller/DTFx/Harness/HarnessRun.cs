// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// The outcome of one orchestration run on the harness.
/// </summary>
/// <typeparam name="TOutput">The orchestration's result type.</typeparam>
/// <param name="State">The final state of the last execution.</param>
/// <param name="Output">The deserialized result, or <see langword="null"/> when the orchestration did not complete.</param>
internal sealed record HarnessRun<TOutput>(OrchestrationState State, TOutput? Output)
	where TOutput : class
{
	/// <summary>Gets the instance (with the execution id of the last execution).</summary>
	public OrchestrationInstance Instance => State.OrchestrationInstance;

	/// <summary>Gets the result, failing with a clear message when the orchestration did not complete.</summary>
	public TOutput Result => Output ?? throw new InvalidOperationException($"The orchestration ended as {State.OrchestrationStatus}: {State.Output}");
}
