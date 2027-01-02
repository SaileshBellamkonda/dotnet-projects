// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The input of the test workflows, which read none.</summary>
internal sealed record EmptyInput : BaseInput;

/// <summary>What <see cref="OrdersWorkflow"/> returns.</summary>
internal sealed record OrdersResult : BaseResult
{
	/// <summary>Gets the payload of the event the workflow received.</summary>
	public JsonNode? Event { get; init; }
}

/// <summary>The target of the raise event tests: it waits for one <c>paid</c> event and returns its payload.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "Orders", Version = "V1")]
internal sealed class OrdersWorkflow : WorkflowBase<EmptyInput, OrdersResult>
{
	/// <inheritdoc/>
	protected override async Task<OrdersResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		return new() { Event = await context.ReceiveEvent<JsonNode>("paid").ConfigureAwait(true) };
	}
}

/// <summary>Takes a <c>paid</c> event and then stays open until a <c>closed</c> one, so that a second event would be seen.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "Ledger", Version = "V1")]
internal sealed class LedgerWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		_ = await context.ReceiveEvent<JsonNode>("paid").ConfigureAwait(true);
		_ = await context.ReceiveEvent<JsonNode>("closed").ConfigureAwait(true);
		return new();
	}
}

/// <summary>Always fails, to leave a failed instance under an id a test chooses.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "Failing", Version = "V1")]
internal sealed class FailingWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
		=> throw new InvalidOperationException("Deliberate failure.");
}
