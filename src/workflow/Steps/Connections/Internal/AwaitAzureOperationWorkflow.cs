// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Waits on durable timers until a long running Azure operation has ended.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[Workflow(Name = "Connections/AwaitAzureOperation", Version = "V1", Label = "Wait for an Azure operation",
	Description = "Waits until a long running Azure Resource Manager operation has ended.", ConnectionsMarked = true)]
internal sealed class AwaitAzureOperationWorkflow : WorkflowBase<AwaitAzureOperationInput, AwaitAzureOperationResult>
{
	private static readonly TimeSpan _interval = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan _maxInterval = TimeSpan.FromMinutes(1);

	/// <inheritdoc />
	protected override async Task<AwaitAzureOperationResult> ExecuteAsync(WorkflowRunContext context, AwaitAzureOperationInput input)
	{
		bool fromLocation = string.IsNullOrEmpty(input.AzureAsyncOperation);
		string? address = fromLocation ? input.Location : input.AzureAsyncOperation;
		if (string.IsNullOrEmpty(address))
		{
			throw new ArgumentException("Give AzureAsyncOperation or Location, the header of the answer that started the operation.", nameof(input));
		}

		GetAzureOperationRequest request = new() { ConnectionName = input.ConnectionName, OperationUrl = address, FromLocation = fromLocation };
		IAzureOperationSteps steps = context.CreateClient<IAzureOperationSteps>(new StepCallOptions
		{
			Retry = new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 4) { BackoffCoefficient = 2 },
		});

		TimeSpan interval = input.Interval ?? _interval;
		TimeSpan cap = input.MaxInterval ?? _maxInterval;
		PollOptions options = new()
		{
			Interval = interval,
			MaxInterval = cap < interval ? interval : cap,
			Backoff = 1.5,
			Timeout = input.Timeout ?? TimeSpan.FromHours(1),
			MaxAttempts = input.MaxAttempts ?? new PollOptions().MaxAttempts,
		};

		if (input.RetryAfterSeconds is > 0 and int seconds)
		{
			_ = await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(seconds), true).ConfigureAwait(true);
		}

		// The query of an operation address can carry a signature, so the failure of a wait names the path only
		string operation = Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed) ? $"the Azure operation {parsed.AbsolutePath}" : "the Azure operation";
		AzureOperationState state = await context.PollUntilAsync(
			operation,
			() => steps.GetAzureOperationV1Async(request),
			static read => read.Status != AzureOperationSteps.IN_PROGRESS,
			options,
			static read => read.RetryAfter).ConfigureAwait(true);

		return new AwaitAzureOperationResult { Status = state.Status, Error = state.Error, Body = state.Body, Truncated = state.Truncated };
	}
}
