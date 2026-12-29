// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Raises one event of a message on a running instance, through the event relay workflow.</summary>
/// <remarks>
/// A relay id is the derived id of the message and an attempt number. An attempt that did not fail means the message was
/// delivered; a failed one is followed by the next number, so no instance is ever replaced.
/// </remarks>
/// <param name="engine">The engine that parses the target expression.</param>
/// <param name="services">Where the store of a subscription and the clock are looked up.</param>
internal sealed class WorkflowTriggerRaiseAction(IJmesPathEngine engine, IServiceProvider services)
{
	private const int MAX_ATTEMPTS = 3;

	/// <summary>Raises the event of a message.</summary>
	/// <param name="client">The client of the subscription.</param>
	/// <param name="subscription">The name of the subscription.</param>
	/// <param name="options">The options of the subscription.</param>
	/// <param name="message">The parsed message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outcome. An error that is no answer about the message is thrown.</returns>
	public async Task<WorkflowTriggerResult> RunAsync(
		IWorkflowClient client,
		string subscription,
		WorkflowTriggerOptions options,
		WorkflowTriggerParsedMessage message,
		CancellationToken cancellationToken)
	{
		if (!WorkflowTriggerInstanceIds.TryHash(message.Key, out string? hash))
		{
			return Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID);
		}

		// The subscription name is validated, so every relay id under this prefix is a valid instance id.
		string prefix = $"{WorkflowTriggerInstanceIds.Prefix(subscription)}{hash}:";

		// A round is repeated only when another consumer took the relay id in between.
		for (int round = 0; round <= MAX_ATTEMPTS; round++)
		{
			(bool delivered, int next) = await FindAttemptAsync(client, prefix, cancellationToken).ConfigureAwait(false);
			if (delivered)
			{
				return new WorkflowTriggerResult(WorkflowTriggerOutcome.Duplicate);
			}

			if (next > MAX_ATTEMPTS)
			{
				return Rejected(WorkflowTriggerReasons.DISPATCH_FAILED);
			}

			if (!TryReadTarget(options, message, out string? target, out WorkflowTriggerResult? refusal))
			{
				return refusal;
			}

			if (await FindTargetAsync(client, target, options, cancellationToken).ConfigureAwait(false) is not { } snapshot)
			{
				return Rejected(WorkflowTriggerReasons.TARGET_NOT_FOUND);
			}

			if (!string.Equals(snapshot.Name, options.WorkflowName, StringComparison.Ordinal))
			{
				return Rejected(WorkflowTriggerReasons.OTHER_WORKFLOW);
			}

			if (snapshot.Status.IsTerminal())
			{
				return Rejected(WorkflowTriggerReasons.TARGET_FINISHED);
			}

			// A relay nobody runs would stay pending and count as delivered ever after.
			if (!await IsRelayServedAsync(options, cancellationToken).ConfigureAwait(false))
			{
				return new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable);
			}

			try
			{
				// The options validator requires an event name for this action, and a target expression.
				await StartRelayAsync(client, Relay(prefix, next), target, options.EventName!, message.Input, cancellationToken).ConfigureAwait(false);
				return new WorkflowTriggerResult(WorkflowTriggerOutcome.Accepted);
			}
			catch (WorkflowInstanceAlreadyExistsException)
			{
				// The next round reads what took the id.
			}
			catch (Exception exception) when (exception is ArgumentException or ValidationException)
			{
				return Rejected(WorkflowTriggerReasons.START_REFUSED);
			}
		}

		// Every id was taken and none could be read, which proves no delivery: the message is kept.
		return new WorkflowTriggerResult(WorkflowTriggerOutcome.Unavailable);
	}

	private static string Relay(string prefix, int attempt) => prefix + attempt.ToString(CultureInfo.InvariantCulture);

	/// <summary>Reads every attempt, so that a purged early one cannot hide a later one.</summary>
	/// <returns>A task completing with whether an attempt that did not fail exists, and the number of the next attempt.</returns>
	private static async Task<(bool Delivered, int Next)> FindAttemptAsync(IWorkflowClient client, string prefix, CancellationToken cancellationToken)
	{
		bool delivered = false;
		int highest = 0;
		for (int attempt = 1; attempt <= MAX_ATTEMPTS; attempt++)
		{
			if (await client.GetStateAsync(Relay(prefix, attempt), executionId: null, cancellationToken).ConfigureAwait(false) is { } relay)
			{
				highest = attempt;
				delivered |= relay.Status != WorkflowStatus.Failed;
			}
		}

		return (delivered, highest + 1);
	}

	private static Task<WorkflowInstanceId> StartRelayAsync(
		IWorkflowClient client,
		string relayId,
		string target,
		string eventName,
		string? data,
		CancellationToken cancellationToken)
		=> client.StartWorkflowAsync(
			relayId,
			WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME,
			WorkflowConstants.WORKFLOW_EVENT_RELAY_VERSION,
			new PreSerializedPayload(JsonPayloadSerializer.Default.Serialize(new EventRelayWorkflowInput
			{
				InstanceId = target,
				EventName = eventName,
				Data = data is null ? null : JsonElement.Parse(data),
			})),
			new StartWorkflowOptions { IsHidden = true },
			cancellationToken);

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);

	// The id of the instance to raise the event on, which the message has to give.
	private bool TryReadTarget(
		WorkflowTriggerOptions options,
		WorkflowTriggerParsedMessage message,
		[NotNullWhen(true)] out string? target,
		[NotNullWhen(false)] out WorkflowTriggerResult? refusal)
	{
		target = null;
		refusal = null;
		try
		{
			target = WorkflowTriggerMessageParser.ReadText(engine.Parse(options.InstanceIdExpression!).Evaluate(message.Document));
		}
		catch (JmesPathException)
		{
			refusal = Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED);
			return false;
		}

		if (string.IsNullOrWhiteSpace(target) || EntityInstanceId.IsEntity(target) || !InstanceIdRule.TryValidate(target, "instanceId", out _))
		{
			target = null;
			refusal = Rejected(WorkflowTriggerReasons.INVALID_INSTANCE_ID);
			return false;
		}

		return true;
	}

	/// <summary>Looks for the target until it is there or the retry time of the subscription has passed.</summary>
	/// <returns>A task completing with the target, or <see langword="null"/> when it did not appear.</returns>
	private async Task<WorkflowSnapshot?> FindTargetAsync(
		IWorkflowClient client,
		string instanceId,
		WorkflowTriggerOptions options,
		CancellationToken cancellationToken)
	{
		TimeProvider time = services.GetService<TimeProvider>() ?? TimeProvider.System;
		long since = time.GetTimestamp();
		TimeSpan delay = options.Backoff.InitialDelay;
		while (true)
		{
			if (await client.GetStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return found;
			}

			TimeSpan left = options.MissingTargetRetry - time.GetElapsedTime(since);
			if (left <= TimeSpan.Zero)
			{
				return null;
			}

			await Task.Delay(delay < left ? delay : left, time, cancellationToken).ConfigureAwait(false);

			// Compared by half, so that doubling a long delay cannot overflow.
			delay = delay < options.Backoff.MaxDelay / 2 ? delay * 2 : options.Backoff.MaxDelay;
		}
	}

	private Task<bool> IsRelayServedAsync(WorkflowTriggerOptions options, CancellationToken cancellationToken)
	{
		string? serviceKey = string.IsNullOrWhiteSpace(options.ClientServiceKey) ? null : options.ClientServiceKey;
		return EventRelay.IsServedAsync(services.GetKeyedService<IWorkflowStore>(serviceKey) as IWorkflowWorkerRegistry, cancellationToken);
	}
}
