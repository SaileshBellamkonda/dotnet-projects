// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>An empty workflow input - <see cref="HttpRoundTripWorkflow"/> needs none.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record HttpRoundTripInput : BaseInput;

/// <summary>
/// Sits on a durable timer long enough for <c>HttpStoreRoundTripTests</c> to observe it <c>Running</c>, raise an
/// event into it, and terminate it - mirrors <c>Workflow.Api.Tests</c>' own <c>LongRunningWorkflow</c>, duplicated
/// rather than shared since it is <c>internal</c> there and this project has no other reason to reference it.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(HttpRoundTripWorkflow), Version = "V1")]
internal sealed class HttpRoundTripWorkflow : WorkflowBase<HttpRoundTripInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, HttpRoundTripInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(60), true).ConfigureAwait(true);
		return new();
	}
}
