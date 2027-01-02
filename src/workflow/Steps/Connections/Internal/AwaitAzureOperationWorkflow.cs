// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Waits on durable timers until a long running Azure operation has ended.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
[Workflow(Name = "Connections/AwaitAzureOperation", Version = "V1", Label = "Wait for an Azure operation",
	Description = "Waits until a long running Azure Resource Manager operation has ended.", ConnectionsMarked = true)]
internal sealed class AwaitAzureOperationWorkflow : WorkflowBase<AwaitAzureOperationInput, AwaitAzureOperationResult>
{
	private static readonly TimeSpan _interval = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan _maxInterval = TimeSpan.FromMinutes(1);

	// Bounds on what a caller may ask for: each read is a call to the service and an entry in the history
	private static readonly TimeSpan _shortestInterval = TimeSpan.FromSeconds(1);
	private const int MOST_ATTEMPTS = 1000;

	/// <inheritdoc />
	protected override async Task<AwaitAzureOperationResult> ExecuteAsync(WorkflowRunContext context, AwaitAzureOperationInput input)
	{
		bool fromLocation = string.IsNullOrEmpty(input.AzureAsyncOperation);
		string? address = fromLocation ? input.Location : input.AzureAsyncOperation;
		if (string.IsNullOrEmpty(address))
		{
			throw new ArgumentException("Give AzureAsyncOperation or Location, the header of the answer that started the operation.", nameof(input));
		}

		GetAzureOperationRequest request = new() { ConnectionName = input.ConnectionName, OperationUrl = address, FromLocation = fromLocation, IncludeBody = input.IncludeBody };
		IAzureOperationSteps steps = context.CreateClient<IAzureOperationSteps>(new StepCallOptions
		{
			Retry = new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 4) { BackoffCoefficient = 2 },
		});

		(TimeSpan firstWait, PollOptions options) = Plan(input);
		if (firstWait > TimeSpan.Zero)
		{
			_ = await context.CreateTimer(context.CurrentUtcDateTime + firstWait, true).ConfigureAwait(true);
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

	/// <summary>Turns the input into the wait before the first read and the options of the reads that follow, within their bounds.</summary>
	/// <param name="input">The input of the workflow.</param>
	/// <returns>The first wait, at least a second short of the timeout, and the options with what is left of it.</returns>
	internal static (TimeSpan FirstWait, PollOptions Options) Plan(AwaitAzureOperationInput input)
	{
		TimeSpan interval = input.Interval ?? _interval;
		interval = interval < _shortestInterval ? _shortestInterval : interval;
		TimeSpan cap = input.MaxInterval ?? _maxInterval;
		TimeSpan timeout = input.Timeout ?? TimeSpan.FromHours(1);

		TimeSpan asked = TimeSpan.FromSeconds(Math.Max(input.RetryAfterSeconds ?? 0, 0));
		TimeSpan room = timeout > _shortestInterval ? timeout - _shortestInterval : TimeSpan.Zero;
		TimeSpan firstWait = asked < room ? asked : room;

		PollOptions options = new()
		{
			Interval = interval,
			MaxInterval = cap < interval ? interval : cap,
			Backoff = 1.5,
			Timeout = timeout - firstWait,
			MaxAttempts = Math.Min(input.MaxAttempts ?? new PollOptions().MaxAttempts, MOST_ATTEMPTS),
		};
		return (firstWait, options);
	}
}
