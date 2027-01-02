// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;
using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Checks a message, runs the action of its subscription and classifies an error of the action.</summary>
/// <param name="options">The options of the subscriptions, by name.</param>
/// <param name="parser">Turns a message into what an action works with.</param>
/// <param name="start">The action that starts workflows.</param>
/// <param name="raise">The action that raises events.</param>
/// <param name="services">Where the client of a subscription is looked up, under its service key.</param>
/// <param name="logger">The logger, which gets the type of an error and never its text.</param>
internal sealed partial class WorkflowTriggerDispatcher(
	IOptionsMonitor<WorkflowTriggerOptions> options,
	WorkflowTriggerMessageParser parser,
	WorkflowTriggerStartAction start,
	WorkflowTriggerRaiseAction raise,
	IServiceProvider services,
	ILogger<WorkflowTriggerDispatcher> logger) : IWorkflowTriggerDispatcher
{
	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every error of an action becomes an outcome, or the message would be lost or retried blindly.")]
	public async Task<WorkflowTriggerResult> DispatchAsync(string subscription, WorkflowTriggerMessage message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(subscription);
		ArgumentNullException.ThrowIfNull(message);
		cancellationToken.ThrowIfCancellationRequested();

		WorkflowTriggerOptions settings = options.Get(subscription);
		if (!parser.TryParse(subscription, settings, message, out WorkflowTriggerParsedMessage? parsed, out WorkflowTriggerResult? result))
		{
			return result;
		}

		// Outside the try: a host that registered no client is not an error of the message.
		string? serviceKey = string.IsNullOrWhiteSpace(settings.ClientServiceKey) ? null : settings.ClientServiceKey;
		IWorkflowClient client = services.GetRequiredKeyedService<IWorkflowClient>(serviceKey);

		try
		{
			Task<WorkflowTriggerResult> action = settings.Action == WorkflowTriggerAction.RaiseEvent
				? raise.RunAsync(client, subscription, settings, parsed, cancellationToken)
				: start.RunAsync(client, subscription, settings, parsed, cancellationToken);
			return await action.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			WorkflowTriggerResult classified = await ClassifyAsync(exception, client, subscription, cancellationToken).ConfigureAwait(false);

			// The text of an error may repeat a value of the message, so only its type is logged.
			LogDispatchError(logger, subscription, message.MessageId?.ReplaceLineEndings(" "), classified.Outcome, exception.GetType().Name);
			return classified;
		}
	}

	// The store being away or wrongly set up. A cancellation that is not the caller's is a timeout.
	private static bool IsStoreAway(Exception exception)
		=> exception is TransientWorkflowStoreException
			or WorkflowStoreConfigurationException
			or HubNotFoundException
			or DbException { IsTransient: true }
			or TimeoutException
			or IOException
			or HttpRequestException
			or SocketException
			or OperationCanceledException;

	/// <summary>Says whether an error is the store's or this message's.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the probe read means the store does not answer.")]
	private static async Task<WorkflowTriggerResult> ClassifyAsync(
		Exception exception,
		IWorkflowClient client,
		string subscription,
		CancellationToken cancellationToken)
	{
		if (IsStoreAway(exception))
		{
			return new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable);
		}

		try
		{
			// An id of its own, not the message's: a read that fails for the message would hold it for ever.
			_ = await client.GetStateAsync(
				WorkflowTriggerInstanceIds.Prefix(subscription) + "probe",
				executionId: null,
				cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception)
		{
			return new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable);
		}

		return new WorkflowTriggerResult(WorkflowTriggerOutcome.Failed);
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Workflow trigger '{Subscription}' could not dispatch message '{MessageId}': {Outcome} after {ExceptionType}.")]
	private static partial void LogDispatchError(ILogger logger, string subscription, string? messageId, WorkflowTriggerOutcome outcome, string exceptionType);
}
