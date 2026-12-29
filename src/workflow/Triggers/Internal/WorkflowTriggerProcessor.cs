// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Repeats the dispatch of a message until it is settled, and holds its subscription meanwhile.</summary>
/// <remarks>
/// The tries of a message are counted by the call that handles it: a redelivery after a cancelled call counts from the
/// start again.
/// </remarks>
/// <param name="dispatcher">Dispatches a message once.</param>
/// <param name="options">The options of the subscriptions, by name.</param>
/// <param name="metrics">The counters.</param>
/// <param name="services">Where the clock is looked up.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class WorkflowTriggerProcessor(
	IWorkflowTriggerDispatcher dispatcher,
	IOptionsMonitor<WorkflowTriggerOptions> options,
	WorkflowTriggerMetrics metrics,
	IServiceProvider services,
	ILogger<WorkflowTriggerProcessor> logger) : IWorkflowTriggerProcessor
{
	private readonly ConcurrentDictionary<string, WorkflowTriggerHold> _holds = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public async Task<WorkflowTriggerResult> ProcessAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subscription);
		ArgumentNullException.ThrowIfNull(message);

		WorkflowTriggerOptions settings = options.Get(subscription);
		TimeProvider time = services.GetService<TimeProvider>() ?? TimeProvider.System;
		TimeSpan delay = settings.Backoff.InitialDelay;
		int tries = 0;
		WorkflowTriggerHold? hold = null;
		try
		{
			while (true)
			{
				WorkflowTriggerResult result = await dispatcher.DispatchAsync(subscription, message, cancellationToken).ConfigureAwait(false);

				// An unavailable store is no try, so that an outage rejects nothing.
				if (result.Outcome == WorkflowTriggerOutcome.Failed && ++tries >= settings.MaxDispatchAttempts)
				{
					result = new WorkflowTriggerResult(WorkflowTriggerOutcome.Rejected, WorkflowTriggerReasons.DISPATCH_FAILED);
				}

				if (result.Outcome is not (WorkflowTriggerOutcome.Unavailable or WorkflowTriggerOutcome.Failed))
				{
					metrics.Settled(subscription, result.Outcome);
					if (result.Outcome == WorkflowTriggerOutcome.Rejected)
					{
						LogRejected(logger, subscription, OneLine(message.MessageId), result.Reason);
					}

					return result;
				}

				if (hold is null)
				{
					hold = _holds.GetOrAdd(subscription, static _ => new WorkflowTriggerHold());
					hold.Enter();
					LogHeld(logger, subscription, OneLine(message.MessageId), result.Outcome);
				}

				await Task.Delay(delay, time, cancellationToken).ConfigureAwait(false);
				delay = settings.Backoff.After(delay);
				metrics.Repeated(subscription, result.Outcome);
			}
		}
		finally
		{
			hold?.Leave();
		}
	}

	/// <inheritdoc/>
	public async Task WaitWhileHoldingAsync(string subscription, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subscription);
		cancellationToken.ThrowIfCancellationRequested();

		if (!_holds.TryGetValue(subscription, out WorkflowTriggerHold? hold))
		{
			return;
		}

		// Looked at again after each release: another message may be held by the time this continues.
		Task released;
		while (!(released = hold.Released).IsCompleted)
		{
			await released.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// A message id comes from the publisher, so it must not be able to begin a line of its own.
	private static string? OneLine(string? messageId) => messageId?.ReplaceLineEndings(" ");

	[LoggerMessage(Level = LogLevel.Warning, Message = "Workflow trigger '{Subscription}' rejected message '{MessageId}': {Reason}.")]
	private static partial void LogRejected(ILogger logger, string subscription, string? messageId, string? reason);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Workflow trigger '{Subscription}' holds message '{MessageId}' and repeats it: {Cause}.")]
	private static partial void LogHeld(ILogger logger, string subscription, string? messageId, WorkflowTriggerOutcome cause);
}
